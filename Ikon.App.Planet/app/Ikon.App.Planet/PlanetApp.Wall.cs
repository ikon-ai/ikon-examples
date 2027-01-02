using Planet.Feeds;
using Planet.Fusion;
using Planet.Gibs;
using Planet.MapNode;
using Planet.Rooms;
using Planet.Voice;

public partial class PlanetApp
{
    private void RenderWall(IView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background"], content: view =>
        {
            view.PlanetMap(
                backdrop: TileLayerFor(GibsCatalog.Backdrop),
                baseLayer: TileLayerFor(ActiveLayer),
                overlays: BuildOverlays(),
                markers: BuildMarkers(),
                initialLatitude: Viewport.World.Latitude,
                initialLongitude: Viewport.World.Longitude,
                camera: _cameraJson.Value,
                onViewport: OnViewportReported,
                onMarkerClick: OnMarkerClicked,
                style: ["absolute inset-0"]);

            // Cloud is nearly white, so the text needs a dark background: from the left where there is room
            // beside the globe, from below on a phone.
            view.Box([
                "absolute inset-0 pointer-events-none",
                "bg-[linear-gradient(to_top,rgba(10,9,8,0.96)_0%,rgba(10,9,8,0.86)_42%,rgba(10,9,8,0)_62%)]",
                "lg:bg-[linear-gradient(to_right,rgba(10,9,8,0.94)_0%,rgba(10,9,8,0.84)_30%,rgba(10,9,8,0)_52%)]",
            ]);

            view.Box(["lg:hidden absolute inset-x-0 top-0 h-32 pointer-events-none bg-[linear-gradient(to_bottom,rgba(10,9,8,0.85)_0%,rgba(10,9,8,0)_100%)]"]);

            view.Column(["absolute inset-0 lg:right-auto lg:w-[34rem] justify-between gap-6 p-5 lg:p-10 pointer-events-none"], content: view =>
            {
                RenderWallHeader(view);

                view.Column(["gap-6 lg:gap-8"], content: view =>
                {
                    RenderCaption(view);
                    RenderWallStories(view);
                    view.Column(["gap-3 pointer-events-auto"], content: RenderAskBar);
                    view.Row(["-mt-3 lg:-mt-5 items-center gap-2 pointer-events-auto"], content: view =>
                    {
                        view.Text(["text-[11px] text-tertiary"], GibsCatalog.Attribution);
                        RenderAbout(view);
                    });
                });
            });
        });
    }

    private void RenderWallHeader(IView view)
    {
        view.Row(["items-start justify-between gap-4"], content: view =>
        {
            view.Column(["gap-0.5"], content: view =>
            {
                view.Text(["text-lg font-medium text-foreground"], "Planet");
                view.Text(["text-sm text-secondary lg:text-tertiary"], ActiveFrame.Label);
                RenderFollowing(view);
            });

            view.Box(["lg:hidden -mt-1 -mr-3 pointer-events-auto"], content: view =>
            {
                view.Button([Button.GhostSm, "font-normal text-secondary"], text: "Next story", disabled: _briefings.Count == 0,
                    disabledReason: _briefings.Count == 0 ? "No stories yet" : null,
                    onClick: () => StepBriefingAsync(ReactiveScope.UserId, 1));
            });

            view.Box(["hidden lg:block -mt-1 pointer-events-auto"], content: view =>
            {
                view.Dialog(
                    title: "Control the globe from your phone",
                    contentStyle: ["default", "max-w-sm"],
                    trigger: view => view.Button([Button.GhostSm, "font-normal text-secondary"], text: "Use your phone"),
                    content: view => view.Column(["gap-4"], content: view =>
                    {
                        view.QR(
                            ["w-56 h-56 mx-auto rounded-lg bg-white p-3"],
                            value: app.JoinUrl(new { room = Room, face = "remote" }),
                            alt: "Opens the remote for this room on your phone");

                        view.Text(["text-sm text-secondary"], "This room is yours. Whoever has its link sees and hears what is asked here.");

                        view.ActionButton([Button.OutlineMd], text: "Copy room link", action: ActionKind.CopyToClipboard, options: new CopyToClipboardActionOptions { Text = app.JoinUrl(new { room = Room }) });
                    }));
            });
        });
    }

    private void RenderFollowing(IView view)
    {
        var topic = _focusTopic.Value;

        if (_people.Value > 1)
        {
            view.Text(["text-sm text-secondary"], $"{_people.Value} here");
        }

        if (_focus.Value == WatchFocus.Everything && topic.Length == 0)
        {
            return;
        }

        view.Row(["items-center gap-1 pointer-events-auto"], content: view =>
        {
            view.Text(["text-sm text-secondary"], topic.Length > 0 ? $"Following {topic}" : $"Only {WatchFocusRules.Label(_focus.Value).ToLowerInvariant()}");
            view.Button([Button.GhostSm], text: "Show all", onClick: async () =>
            {
                ApplyFocus(WatchFocus.Everything, "");
                await Task.CompletedTask;
            });
        });
    }

    // The sentence about what is on screen: the story shown, or the answer to what was asked.
    private void RenderCaption(IView view)
    {
        if (_askedHeadline.Value.Length > 0)
        {
            Caption(view, _askedWhere.Value, _askedHeadline.Value, _askedBody.Value, string.Join(", ", _lookupSources));
        }
        else if (_shown.Value is { } shown)
        {
            Caption(view, $"{KindLabel(shown.Kind)} · {shown.Where}", shown.Headline, shown.Synthesis, SourcesOf(shown));
        }
        else
        {
            view.Box();
        }
    }

    private static void Caption(IView view, string where, string headline, string body, string sources)
    {
        view.Column([
            "gap-2 lg:gap-3 min-w-0",
            "motion-[0:opacity-0,100:opacity-100] motion-duration-700ms",
        ], key: headline, content: view =>
        {
            if (where.Length > 0)
            {
                view.Text(["text-sm text-secondary"], where);
            }

            view.Text(["text-[26px] lg:text-[40px] leading-[1.14] font-normal tracking-[-0.02em] text-foreground line-clamp-3"], headline);
            if (body.Length > 0)
            {
                view.Text(["text-[15px] lg:text-[17px] leading-relaxed text-secondary line-clamp-5"], body);
            }

            if (sources.Length > 0)
            {
                view.Text(["text-sm text-tertiary"], sources);
            }
        });
    }

    private static string SourcesOf(Briefing briefing)
    {
        var seen = briefing.SatelliteSignalCount > 0 ? new[] { "NASA" } : [];

        return string.Join(", ", seen.Concat(briefing.Publishers.Take(3)));
    }

    private void RenderWallStories(IView view)
    {
        view.Column(["hidden lg:flex gap-0.5 pointer-events-auto"], content: view =>
        {
            if (_briefings.Count == 0)
            {
                view.Text(["text-sm text-tertiary"], _sweptNews.Value ? "Nothing right now" : "Reading the news");
                return;
            }

            foreach (var briefing in _briefings.Take(5))
            {
                var isShown = briefing.Id == _shown.Value?.Id;

                view.Box(["py-1 cursor-pointer"],
                    key: briefing.Id,
                    props: new Dictionary<string, object> { ["aria-label"] = briefing.Headline },
                    onClick: () => OpenStoryAsync(briefing),
                    content: view => view.Text([
                        "text-[15px] leading-snug line-clamp-1 transition-colors hover:text-foreground",
                        isShown ? "text-foreground" : "text-tertiary",
                    ], briefing.Headline));
            }
        });
    }

    // What was heard and answered, then one field that takes a sentence either way: typed or spoken.
    private void RenderAskBar(IView view)
    {
        // A person's own words show on their pages at once. The others in the room see words only
        // once they passed the check, which is when they are in _lastUtterance.
        var own = _ownWords.Value;
        var words = own.Length > 0 ? own : _lastUtterance.Value;
        var reply = _ownNote.Value.Length > 0 ? _ownNote.Value : own.Length > 0 ? "" : _lastReply.Value;

        if (words.Length > 0 || reply.Length > 0)
        {
            view.Column(["gap-1"], content: view =>
            {
                if (words.Length > 0)
                {
                    view.Text(["text-[15px] text-foreground"], $"“{words}”");
                }

                if (reply.Length > 0)
                {
                    view.Text(["text-sm text-secondary line-clamp-2"], reply);
                }
            });
        }
        else
        {
            view.Row(["-ml-3 hidden sm:flex"], content: view =>
            {
                foreach (var suggestion in Exchange.Suggestions)
                {
                    view.Button([Button.GhostSm, "font-normal text-secondary"], text: suggestion, onClick: () => AskAsync(suggestion));
                }
            });
        }

        view.Row(["w-full items-center gap-2"], content: view =>
        {
            view.TextField(["default", "h-12 bg-card/80 backdrop-blur-md"],
                bind: _question,
                placeholder: _voiceState.Value switch
                {
                    "thinking" => "One moment",
                    _ when _micOn.Value => "Listening",
                    _ => "Ask the planet",
                },
                ariaLabel: "Ask the planet",
                clearOnSubmit: true,
                maxLength: 300,
                onSubmit: AskAsync);

            view.CaptureButton([
                _micOn.Value ? Button.PrimaryMd : Button.SecondaryMd,
                "h-12 w-12 shrink-0 p-0",
                _voiceState.Value == "listening" ? "motion-[0:scale-100,50:scale-105,100:scale-100] motion-duration-1200ms motion-loop" : "",
            ],
            kind: MediaCaptureKind.Audio,
            captureMode: MediaCaptureButtonMode.Toggle,
            ariaLabel: _micOn.Value ? "Stop listening" : "Talk",
            permissionDeniedText: "No mic",
            audioOptions: new ClientAudioCaptureOptions
            {
                // The app talks while the microphone is open, and must not hear itself.
                EchoCancellation = true,
                NoiseSuppression = true,
                AutoGainControl = true,
            },
            onCaptureStart: OnMicOpened,
            onCaptureStop: OnMicClosed,
            content: view => view.Icon([Icon.Default], name: "mic"));
        });

        if (_micOn.Value)
        {
            view.Text(["text-xs text-tertiary"], "The microphone is on. What it hears is written down to find instructions, and not kept.");

            // Opening the microphone is what silences playback on an iPhone, so the fix sits beside it.
            view.PlanetSoundButton(
                style: ["lg:hidden self-start text-sm text-tertiary"],
                label: "Tap for sound",
                restoredLabel: "Sound on",
                utterance: reply);
        }
    }

    private Task OnViewportReported(ViewportReport report)
    {
        _viewport.Value = new Viewport(
            report.Latitude,
            report.Longitude,
            report.Zoom,
            report.SouthLatitude,
            report.WestLongitude,
            report.NorthLatitude,
            report.EastLongitude);

        return Task.CompletedTask;
    }

    private async Task OnMarkerClicked(MarkerClick click)
    {
        if (_briefings.FirstOrDefault(b => b.Id == click.Id) is { } briefing)
        {
            await OpenStoryAsync(briefing);
        }
    }
}
