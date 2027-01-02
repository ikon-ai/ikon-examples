using Planet.Gibs;

public partial class PlanetApp
{
    // The page for a phone in the room. Every control here does the same as saying it aloud.
    private void RenderRemote(IView view)
    {
        view.Column(["h-dvh w-full bg-background"], content: view =>
        {
            view.Column(["px-5 pt-6 pb-3 gap-0.5"], content: view =>
            {
                view.Text(["text-lg font-medium text-foreground"], "Planet");
                view.Text(["text-sm text-tertiary"], ActiveFrame.Label);
                RenderFollowing(view);
            });

            view.Tabs(
                rootStyle: ["flex-1 min-h-0 flex flex-col"],
                listContainerStyle: ["px-5"],
                listStyle: [Tabs.NavList],
                triggerStyle: [Tabs.NavTriggerMd],
                contentContainerStyle: ["flex-1 min-h-0"],
                contentStyle: ["h-full"],
                defaultValue: "stories",
                tabs:
                [
                    new TabItem("stories", "Stories", view => RemotePage(view, RenderRemoteStories)),
                    new TabItem("view", "View", view => RemotePage(view, RenderRemoteView)),
                ]);

            view.Column(["px-5 pt-3 pb-5 gap-3 border-t border-border"], content: RenderAskBar);
        });
    }

    private static void RemotePage(UIView view, Action<UIView> content)
    {
        view.ScrollArea(["h-full"], content: view => view.Column(["px-5 py-4 gap-6"], content: content));
    }

    private void RenderRemoteStories(UIView view)
    {
        if (_briefings.Count == 0)
        {
            view.Text(["text-tertiary"], _sweptNews.Value ? "Nothing right now" : "Reading the news");
            return;
        }

        foreach (var briefing in _briefings)
        {
            var isShown = briefing.Id == _shown.Value?.Id;

            view.Box(["cursor-pointer"],
                key: briefing.Id,
                onClick: () => OpenStoryAsync(briefing),
                content: view => view.Column(["gap-1"], content: view =>
                {
                    view.Text(["text-sm text-tertiary"], $"{KindLabel(briefing.Kind)} · {briefing.Where}");
                    view.Text(["text-lg leading-snug text-foreground", isShown ? "font-medium" : "font-light"], briefing.Headline);

                    if (isShown)
                    {
                        view.Text(["text-[15px] leading-relaxed text-secondary"], briefing.Synthesis);
                        view.Text(["text-sm text-tertiary"], SourcesOf(briefing));
                    }
                }));
        }
    }

    private void RenderRemoteView(UIView view)
    {
        var viewport = _viewport.Value;

        if (ActiveLayer.Cadence != GibsCadence.Static)
        {
            view.Row(["items-center justify-between gap-3"], content: view =>
            {
                view.Button([Button.OutlineMd], text: "Earlier", onClick: () => StepDaysAsync(1));
                view.Text(["text-[15px] text-foreground"], ActiveFrame.SpokenAge);
                view.Button([Button.OutlineMd], text: "Later", disabled: _daysBack.Value == 0,
                    disabledReason: _daysBack.Value == 0 ? "This is the newest imagery" : null,
                    onClick: () => StepDaysAsync(-1));
            });
        }

        view.RadioGroup(
            value: _baseLayerId.Value,
            onValueChange: async id =>
            {
                if (GibsCatalog.ById(id) is { } layer)
                {
                    LastInteractionUtc = DateTimeOffset.UtcNow;
                    ApplyBaseLayer(layer);
                }

                await Task.CompletedTask;
            },
            content: view =>
            {
                foreach (var layer in GibsCatalog.BaseLayers.Where(l => l.Covers(viewport.Latitude, viewport.Longitude) || l.Id == _baseLayerId.Value))
                {
                    view.RadioGroupItem(value: layer.Id, label: layer.Title);
                }
            });

        view.Column(["gap-4"], content: view =>
        {
            foreach (var layer in GibsCatalog.Overlays)
            {
                RemoteSwitch(view, layer.Title, _overlayIds.Contains(layer.Id), on =>
                {
                    if (on && !_overlayIds.Contains(layer.Id))
                    {
                        _overlayIds.Add(layer.Id);
                    }
                    else if (!on)
                    {
                        _overlayIds.Remove(layer.Id);
                    }
                });
            }

            RemoteSwitch(view, "Move between stories", _ambient.Value, on => _ambient.Value = on);
            RemoteSwitch(view, "Read aloud", _narration.Value, on => _narration.Value = on);
        });

        RenderAbout(view);
    }

    private async Task StepDaysAsync(int delta)
    {
        // Counted from the newest day there is, so the first step back is to the day before it.
        var newest = (int)(DateTimeOffset.UtcNow - GibsTime.NewestWholeDay(DateTimeOffset.UtcNow)).TotalDays;
        var next = Math.Max(_daysBack.Value, newest) + delta;
        _daysBack.Value = next <= newest ? 0 : Math.Min(next, 3650);
        LastInteractionUtc = DateTimeOffset.UtcNow;
        await Task.CompletedTask;
    }

    private static void RemoteSwitch(UIView view, string label, bool isOn, Action<bool> set)
    {
        view.Row(["items-center justify-between gap-4"], content: view =>
        {
            view.Text(["text-[15px] text-foreground"], label);
            view.Switch(value: isOn, ariaLabel: label, onValueChange: async on =>
            {
                set(on);
                await Task.CompletedTask;
            });
        });
    }
}
