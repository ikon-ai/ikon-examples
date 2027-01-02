/// <summary>The room: people behind the table, the table, and the bar with the buttons.</summary>
public partial class MinutesApp
{
    private const string IconButton = "size-11 shrink-0 rounded-full p-0";
    private const string QuietButton = "inline-flex h-11 shrink-0 flex-row items-center gap-2 rounded-full bg-card px-4 font-medium text-foreground hover:bg-muted";
    private const string MainButton = "h-11 shrink-0 rounded-full px-5 font-medium";

    /// <summary>What is on the screen, whether it is the example, a call or the page of one.</summary>
    /// <param name="CanChange">Whether this person may change the pieces.</param>
    private sealed record Scene(Call Call, ImmutableDictionary<string, Growth> Growing, bool IsExample, bool CanChange);

    private void Render(UIView view)
    {
        var show = _show.Value;
        var isExample = show != null && !IsIn;
        var scene = isExample
            ? new Scene(show!.Call, show.Growing, true, false)
            : new Scene(_call.Value, _growing.Value, false, IsIn || (_present.Count == 0 && _call.Value.PersonOf(Me) != null));

        view.Column(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            Header(view, scene);

            if (isExample || _present.Count > 0)
            {
                People(view, show, isExample);
            }

            view.Column(["relative z-10 mx-auto min-h-0 w-full max-w-[100rem] flex-1 px-0 md:px-6"], key: "table", content: view =>
            {
                // The front edge of the table, which the people sit behind
                view.Column(["min-h-0 w-full flex-1 overflow-hidden rounded-t-[1.75rem] bg-muted border-t-[6px] border-white"], content: view =>
                {
                    if (!isExample && _present.Count > 0 && !IsIn)
                    {
                        Door(view);
                    }
                    else
                    {
                        Tabletop(view, scene);
                    }
                });
            });

            Bar(view, scene, show);
            Problem(view);
            view.Pointers(IsIn, scene.IsExample || IsIn ? scene.Call.Changes.LastOrDefault(c => c.By.Length == 0 && c.After != null) : null);
            JoinDialog(view);
            InviteDialog(view);
            ReadBack(view, scene);
            DeleteDialog(view, scene);
            MarkDialog(view, scene);
            Versions(view, scene);
            GapDialog(view, scene);
        });
    }

    private void Header(UIView view, Scene scene) =>
        view.Row(["mx-auto h-14 w-full max-w-[100rem] shrink-0 items-center gap-2 px-4 md:h-16 md:px-8"], key: "header", content: view =>
        {
            view.Heading(["text-lg font-semibold tracking-tight md:text-xl"], text: "Minutes", level: 1);

            var note = scene.IsExample ? "Example call" : IsIn ? "" : _present.Count > 0 ? "" : $"{scene.Call.StartedAt.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}, {string.Join(", ", scene.Call.People.Select(p => p.Name))}";

            if (note.Length > 0)
            {
                view.Text(["truncate text-muted-foreground"], note);
            }

            view.Box(["flex-1"]);

            if (scene.IsExample)
            {
                var hasSound = _show.Value?.HasSound == true;
                view.Button([QuietButton], hasSound ? "Play again" : "Play with sound", icon: hasSound ? "rotate-ccw" : "volume-2", key: "hear", onClick: async () => PlayExample(ReactiveScope.ClientId, hasSound: true));

                // Somebody who comes without their link finds their calls here, and can delete their data
                if (_calls.Value.Count > 0 || _name.Value != null)
                {
                    PageMenu(view, scene);
                }

                return;
            }

            if (IsIn)
            {
                Listening(view);
                view.Button([QuietButton], "Invite", icon: "user-plus", key: "invite", onClick: async () => _isInviting.Value = true);
                return;
            }

            if (_present.Count == 0)
            {
                view.Button([QuietButton], "Share", icon: "link", key: "share", onClick: async () => _isInviting.Value = true);
                PageMenu(view, scene);
            }
        });

    /// <summary>Everybody sees at all times whether the AI hears them, and everybody can stop it.</summary>
    private void Listening(UIView view)
    {
        var isPaused = _isPaused.Value;
        var isBehind = !isPaused && (_isBehind.Value || _waiting.Value > 0);
        view.Button([QuietButton, isPaused ? "bg-foreground text-card hover:bg-foreground" : ""], key: "listening", tooltip: isPaused ? "Let the AI listen again" : "Stop the AI from listening, for everybody", ariaLabel: isPaused ? "The AI is not listening. Let it listen" : "The AI is listening. Stop it", onClick: async () => Pause(), content: view =>
        {
            view.Icon(isPaused ? "ear-off" : "ear", ["size-5"]);
            view.Text([isBehind ? "" : "max-md:hidden"], isPaused ? "Not listening" : isBehind ? "AI is behind" : "AI listening");
        });
    }

    private void People(UIView view, Show? show, bool isExample)
    {
        var call = isExample ? show!.Call : _call.Value;
        var people = isExample ? call.People : call.People.Where(p => _present.Values.Contains(p.Id)).ToImmutableList();
        var size = people.Count > 4 ? "w-[4.6rem] md:w-44" : people.Count > 3 ? "w-24 md:w-48" : "w-28 md:w-52";

        view.Row(["mx-auto w-full max-w-[100rem] shrink-0 items-end justify-center gap-1 px-3 md:gap-6 md:px-6"], key: "people", content: view =>
        {
            foreach (var person in people)
            {
                var isTalking = isExample ? show!.Talking == person.Id : _talking.Contains(person.Id);
                view.Column([size, "min-w-0 items-center"], key: person.Id, content: view =>
                {
                    if (isExample)
                    {
                        view.Colleague(person.Id, person.Name, isTalking, ["h-24 w-full md:h-44"]);
                    }
                    else
                    {
                        Seat(view, person, isTalking);
                    }

                    // The name stands on the edge of the table like a place card
                    view.Row([$"relative z-20 -mb-3.5 max-w-full items-center gap-1.5 rounded-full bg-card px-3 py-1 text-sm font-medium transition-shadow duration-200", isTalking ? $"ring-2 ring-[{Colors[person.Color]}]" : "ring-1 ring-border"], content: view =>
                    {
                        view.Box([$"size-2 shrink-0 rounded-full bg-[{Colors[person.Color]}]"]);
                        view.Text(["truncate"], person.Name);
                    });
                });
            }
        });
    }

    /// <summary>A person in the call: their camera, or their letter when it is off.</summary>
    private void Seat(UIView view, Person person, bool isTalking)
    {
        var client = _present.Where(p => p.Value == person.Id).Select(p => p.Key).OrderByDescending(_cameras.ContainsKey).First();
        // Nobody sees a camera from outside the call
        var hasCamera = _cameras.TryGetValue(client, out var camera) && IsIn;
        view.Box([$"relative w-full overflow-hidden rounded-t-[1.5rem] h-24 md:h-40 bg-[{Colors[person.Color]}]"], content: view =>
        {
            if (hasCamera)
            {
                view.VideoSurface(["absolute inset-0 size-full object-cover"], surface: SurfaceOf(client), fit: VideoFit.Cover, localPreviewStreamId: camera, key: $"{client}-{camera}");
                return;
            }

            view.Row(["absolute inset-0 items-center justify-center pb-2"], content: view =>
                view.Text(["text-4xl font-semibold text-white md:text-6xl transition-transform duration-200", isTalking ? "scale-110" : ""], person.Name[..1].ToUpperInvariant()));
        });
    }

    /// <summary>What people see who opened the link of a call that is on, before they join.</summary>
    private void Door(UIView view) =>
        view.Column(["mx-auto my-auto max-w-md items-center gap-4 p-6 text-center"], content: view =>
        {
            var names = _call.Value.People.Where(p => _present.Values.Contains(p.Id)).Select(p => p.Name).ToList();
            view.Text(["text-2xl font-semibold text-balance"], $"{string.Join(", ", names)} {(names.Count == 1 ? "is" : "are")} in the call");
            view.Button([Button.PrimaryMd, MainButton], "Join", onClick: async () => _isJoining.Value = true);
        });

    private void Bar(UIView view, Scene scene, Show? show) =>
        view.Column(["pointer-events-none absolute inset-x-0 bottom-0 z-30 items-center gap-2 px-3 pb-4 pt-10 md:pb-5"], key: "bar", content: view =>
        {
            Captions(view, scene, show);

            if (!IsIn && !scene.IsExample && _present.Count > 0)
            {
                return;
            }

            view.Row(["pointer-events-auto max-w-full flex-wrap items-center justify-center gap-2 rounded-full bg-card p-1.5 shadow-lg shadow-foreground/10 ring-1 ring-border"], key: "buttons", content: view =>
            {
                if (IsIn)
                {
                    CallButtons(view);
                }
                else if (scene.IsExample)
                {
                    view.Text(["max-md:hidden pl-4 pr-1 text-muted-foreground"], show?.IsOver == true ? "The paperwork was done before the call ended." : "An AI listens and does the paperwork.");
                    view.Button([Button.PrimaryMd, MainButton], "Start a call", icon: "video", onClick: async () => _isJoining.Value = true);
                }
                else
                {
                    TranscriptButton(view);
                    view.Button([Button.PrimaryMd, MainButton], "Call again", icon: "video", onClick: async () => _isJoining.Value = true);
                }
            });
        });

    private void CallButtons(UIView view)
    {
        var hasMicrophone = _microphone.Value != null;
        var hasCamera = _camera.Value != null;
        view.Button([hasMicrophone ? Button.GhostMd : Button.PrimaryMd, IconButton], icon: hasMicrophone ? "mic" : "mic-off", key: "mic", tooltip: hasMicrophone ? "Mute" : "Unmute", ariaLabel: hasMicrophone ? "Mute" : "Unmute", onClick: () => hasMicrophone ? CloseMicrophoneAsync() : OpenMicrophoneAsync());
        view.Button([Button.GhostMd, IconButton], icon: hasCamera ? "video" : "video-off", key: "camera", tooltip: hasCamera ? "Turn the camera off" : "Turn the camera on", ariaLabel: hasCamera ? "Turn the camera off" : "Turn the camera on", onClick: () => hasCamera ? CloseCameraAsync() : OpenCameraAsync());
        TranscriptButton(view);
        view.Button(["inline-flex h-11 shrink-0 items-center rounded-full bg-destructive px-5 font-medium text-white hover:bg-destructive/90"], "Leave", key: "leave", onClick: HangUpAsync);
    }

    private void TranscriptButton(UIView view) =>
        view.Button([Button.GhostMd, IconButton], icon: "text", key: "transcript", tooltip: "What was said", ariaLabel: "What was said", onClick: async () => _isReadingBack.Value = true);

    /// <summary>What is being said now, and what the AI answered.</summary>
    private void Captions(UIView view, Scene scene, Show? show)
    {
        var said = scene.IsExample
            ? show!.Words.Length > 0 ? [(show.Talking, show.Words)] : new List<(string Person, string Words)>()
            : IsIn ? [.. _live.Value.Select(l => (l.Key, l.Value))] : [];
        var answer = scene.IsExample ? show!.Answer : IsIn ? _answer.Value : null;

        view.Column(["max-w-full items-center gap-1.5"], key: "captions", content: view =>
        {
            if (answer != null)
            {
                view.Row(["max-w-2xl items-center gap-2 rounded-2xl bg-foreground px-4 py-2 text-card motion-[0:opacity-0_translate-y-2,100:opacity-100_translate-y-0] motion-duration-300ms"], key: "answer", content: view =>
                {
                    view.Icon("volume-2", ["size-4 shrink-0"]);
                    view.Text(["text-pretty"], answer);
                });
            }

            foreach (var (id, words) in said.Take(3))
            {
                if (scene.Call.PersonOf(id) is { } person)
                {
                    view.Row(["max-w-2xl items-baseline gap-2 rounded-2xl bg-card px-4 py-1.5 ring-1 ring-border"], key: $"live-{id}", content: view =>
                    {
                        view.Text([$"shrink-0 text-sm font-semibold text-[{Colors[person.Color]}]"], person.Name);
                        // The end of a long sentence is the part that is new
                        view.Text(["min-w-0 text-pretty"], words.Length > 170 ? words[^170..] : words);
                    });
                }
            }
        });
    }

    private void Problem(UIView view)
    {
        // The door shows it itself, because it covers this place
        if (_problem.Value is { } problem && (!_isJoining.Value || IsIn))
        {
            view.Box(["absolute inset-x-0 top-16 z-50 mx-auto w-full max-w-xl px-4"], key: "problem", content: view =>
                view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }

        if (_removed.Value is { Before: { } gone } change && (IsIn || _present.Count == 0) && Rules.WhyNotUndo(_call.Value, change.Number) == null)
        {
            view.Row(["absolute inset-x-0 top-16 z-40 mx-auto w-fit max-w-[92vw] items-center gap-3 rounded-full bg-foreground py-1.5 pl-5 pr-2 text-card"], key: "removed", content: view =>
            {
                view.Text(["truncate"], $"Removed: {gone.Title}");
                view.Button(["inline-flex h-9 shrink-0 items-center rounded-full bg-card px-4 font-medium text-foreground"], "Undo", onClick: async () =>
                {
                    ChangeByMe((call, me) => Rules.Undo(call, change.Number, me, Now));
                    _removed.Value = null;
                });
                view.Button(["inline-flex size-9 shrink-0 items-center justify-center rounded-full p-0 text-card"], icon: "x", ariaLabel: "Close", onClick: async () => _removed.Value = null);
            });
        }
    }
}
