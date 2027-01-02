/// <summary>Naming the culprit, the end of a case, and the dialogs.</summary>
public partial class AlibiApp
{
    private const string Sheet = "max-w-lg bg-card";

    private void NamingDialog(UIView view, Screen screen)
    {
        var mine = screen.Votes.TryGetValue(ReactiveScope.UserId, out var vote) ? vote : (int?)null;
        var isAsked = screen.Phase == Phase.Voting && mine == null && !IsBigScreen;

        view.Dialog(open: screen.Culprit == null && (_isNaming.Value || isAsked), onOpenChange: async open => _isNaming.Value = open, title: "Who did it?", contentStyle: ["default", Sheet], content: view =>
        {
            if (screen.VoteEnds is { } ends)
            {
                var left = Math.Max(0, (int)(ends - DateTimeOffset.UtcNow).TotalMilliseconds);
                var part = Math.Clamp(left / (Rules.VoteSeconds * 1000.0), 0, 1).ToString("0.###", CultureInfo.InvariantCulture);
                view.Box(["mb-3 h-2 w-full overflow-hidden rounded-full bg-muted"], key: "clock", content: view =>
                    view.Box(["h-full origin-left bg-primary", $"motion-[0:scale-x-[{part}],100:scale-x-0] motion-duration-{left}ms motion-ease-linear motion-fill-forwards"]));
            }

            view.Box(["grid grid-cols-3 gap-2"], content: view =>
            {
                for (var i = 0; i < screen.Suspects.Count; i++)
                {
                    var (who, suspect) = (i, screen.Suspects[i]);
                    view.Button(["flex w-full flex-col items-center gap-1 whitespace-normal rounded-lg p-2 text-foreground disabled:opacity-50", mine == i ? "bg-[#F0BD4A]" : "bg-muted"], key: $"name-{i}", disabled: suspect.IsCleared, ariaLabel: $"{suspect.Name} did it", onClick: async () =>
                    {
                        _isNaming.Value = false;
                        _problem.Value = null;
                        Vote(who);
                    }, content: view =>
                    {
                        view.Face(["size-20"], suspect.Look);
                        view.Text(["font-bold leading-tight"], suspect.Name);
                        view.Text(["text-center text-xs leading-tight"], suspect.IsCleared ? "Didn't do it" : suspect.Role);
                    });
                }
            });
        });
    }

    private void Verdict(UIView view, Screen screen, int culprit)
    {
        var name = screen.Suspects[culprit].Name;
        var time = $"{(int)screen.Took.TotalMinutes}:{screen.Took.Seconds:00}";

        view.Column([$"shrink-0 gap-3 rounded-lg p-4 {Paper} {Appear}"], key: "verdict", content: view =>
        {
            view.Row(["items-center gap-4"], content: view =>
            {
                view.Face(["size-24 shrink-0 lg:size-32"], screen.Suspects[culprit].Look);
                view.Column(["min-w-0 gap-1"], content: view =>
                {
                    view.Heading([Heading, "text-3xl lg:text-4xl"], text: screen.Phase == Phase.Solved ? $"It was {name}!" : $"It was {name}", level: 2);
                    view.Text(["font-medium tabular-nums"], $"{(screen.Phase == Phase.Solved ? "Solved" : "Given up")} in {time} with {CountOf(screen.Questions)}");

                    if (screen.Phase == Phase.Solved && ToBeat(screen) is { } theirs)
                    {
                        view.Text([], $"To beat: {theirs.Seconds / 60}:{theirs.Seconds % 60:00} with {CountOf(theirs.Questions)}");
                    }
                });
            });
            view.Text(["leading-snug lg:text-lg"], screen.Ending);

            if (IsBigScreen)
            {
                return;
            }

            view.Row(["flex-wrap gap-2"], content: view =>
            {
                view.Button([Button.PrimaryLg], _isWaiting.Value ? "Writing the next case" : "Next case", disabled: _isWaiting.Value, onClick: NextAsync);

                if (screen.Phase == Phase.Solved)
                {
                    view.ActionButton([Button.SecondaryLg, "border-0 bg-muted"], text: "Share", options: new ShareActionOptions
                    {
                        Title = $"Alibi: {screen.Title}",
                        Text = $"{screen.Happened} I solved it in {time} with {CountOf(screen.Questions)}.",
                        Url = app.JoinUrl(new { @case = screen.CaseId, time = (int)screen.Took.TotalSeconds, questions = screen.Questions }),
                    });
                }
            });
        });
    }

    private void InviteDialog(UIView view) =>
        view.Dialog(open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, title: "Invite", contentStyle: ["default", "max-w-sm bg-card"], content: view =>
        {
            view.Column(["items-center gap-4"], content: view =>
            {
                view.QR(["size-56"], value: InviteLink, size: 224, alt: "Join with a phone");
                view.CopyField(InviteLink, clamp: true, style: ["default", "w-full min-w-0"]);
                view.Button([Button.SecondaryMd, "w-full border-0 bg-muted"], IsBigScreen ? "Play on this screen too" : "Use this as the big screen", onClick: async () =>
                {
                    if (!_bigScreens.Remove(ReactiveScope.ClientId))
                    {
                        _bigScreens.Add(ReactiveScope.ClientId);
                    }

                    _isInviting.Value = false;
                    CountIfEveryoneHasVoted();
                });
            });
        });

    private void MoreDialog(UIView view, Screen screen) =>
        view.Dialog(open: _isMore.Value, onOpenChange: async open => _isMore.Value = open, title: "Alibi", contentStyle: ["default", "max-w-sm bg-card"], content: view =>
        {
            view.Column(["gap-4"], content: view =>
            {
                if (IsHost)
                {
                    view.Select(label: "Language of the cases", value: _language.Value, options: [.. Languages.All.Select(l => new SelectOption(l.Code, l.Own))], onValueChange: SpeakAsync);
                }

                if (screen.Culprit == null)
                {
                    view.Button([Button.SecondaryMd, "border-0 bg-muted"], "Give up and see who it was", onClick: async () =>
                    {
                        _isMore.Value = false;
                        GiveUp();
                    });
                }

                view.Column(["gap-1 text-sm text-muted-foreground"], content: view =>
                {
                    view.AIDisclosure(AIDisclosureKind.GeneratedContent, text: "Written, drawn, spoken and composed by AI.");
                    view.Text(["block"], "The lettering is Jost, under the SIL Open Font License.");
                });

                if (!IsBigScreen)
                {
                    view.AlertDialog(title: "Delete your data?", description: "The cases you have played and what you asked here go for good.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: async () =>
                    {
                        DeleteMine();
                        _isMore.Value = false;
                    }, trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
                }
            });
        });
}
