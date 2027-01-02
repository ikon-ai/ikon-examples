public partial class RoundTableApp
{
    private const string Label = "text-[11px] font-semibold uppercase tracking-[0.18em] text-muted-foreground";
    private const string TextButton = "h-auto rounded-none px-0 py-1 text-sm font-medium text-muted-foreground hover:bg-transparent hover:text-foreground";
    private const string Pill = "h-11 rounded-full px-5 text-sm font-semibold";

    private static readonly ClientAudioCaptureOptions Microphone = new() { AutoGainControl = true, EchoCancellation = true, NoiseSuppression = true };

    private readonly ClientReactive<bool> _isAbout = new(false);
    private readonly ClientReactive<bool> _isMemos = new(false);

    private static string ClothOf(string key) => Table.OfKey(key) is { } adviser ? TableNodes.Cloth[(int)adviser.Seat] : "#F3E9D6";

    private void Render(UIView view)
    {
        if (app.Clients[ReactiveScope.ClientId] is not { } client)
        {
            return;
        }

        var table = _table.Value;
        var page = _memoPage.Value;
        var isLink = client.Parameters.Memo is { Length: > 0 };

        view.Box(["relative flex h-dvh w-full flex-col overflow-hidden bg-background text-foreground lg:flex-row"], content: view =>
        {
            view.Box(["relative h-[38dvh] w-full shrink-0 lg:h-full lg:flex-1"], key: "table", content: view =>
            {
                if (page?.Memo is { } read)
                {
                    view.RoundTable("memo", -1, read.Proposal, "", "", false, false, [.. read.Stands.Select(s => s.Stance)], true, 0, "");
                }
                else if (isLink || page != null)
                {
                    view.RoundTable("idle", -1, "", "", "", false, false, Empty.Stances, false, 0, "");
                }
                else
                {
                    view.RoundTable(table.Stage.ToString().ToLowerInvariant(), table.Number, table.Stage == Stage.Idle ? "" : table.Proposal is { Length: > 0 } proposal ? proposal : table.Decision,
                        table.Speaker, table.To, table.IsSpeaking, table.IsListening, table.Stances, table.Stage is Stage.Debate or Stage.Memo, table.MoveBeat, table.Mover);
                }
            });

            view.Column(["min-h-0 w-full flex-1 gap-0 border-t border-border lg:w-[460px] lg:flex-none lg:border-l lg:border-t-0"], key: "panel", content: view =>
            {
                Header(view, isLink);

                if (_problem.Value is { } problem)
                {
                    view.Box(["px-5 pb-2 lg:px-8"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Warning, onDismiss: async () => _problem.Value = null));
                }

                if (page != null)
                {
                    MemoPageBody(view, page, isLink);
                    return;
                }

                if (isLink)
                {
                    Quiet(view, "Opening the memo");
                    return;
                }

                switch (table.Stage)
                {
                    case Stage.Idle:
                        Idle(view, table);
                        break;
                    case Stage.Reading:
                        Reading(view, table);
                        break;
                    case Stage.Debate:
                        Arguing(view, table);
                        break;
                    default:
                        Scroll(view, view => MemoBody(view, table.Memo!, table.MemoId, table.IsShared, isMine: true, table.IsMemoLost, table.Notice, onClose: null));
                        break;
                }

                // The bar stays through every stage, so a button that is held is never taken away from under the thumb
                Composer(view, table);
            });

            MemosDialog(view);
            AboutDialog(view);
        });
    }

    private void Header(UIView view, bool isLink) =>
        view.Row(["shrink-0 items-center justify-between gap-3 px-5 pb-2 pt-3 lg:px-8 lg:pt-6"], key: "header", content: view =>
        {
            view.Text(["font-heading text-sm font-semibold uppercase tracking-[0.3em] text-brand-secondary"], "Round Table");
            view.Row([Layout.Row.Actions, "items-center gap-4"], content: view =>
            {
                if (!isLink && _memos.Value.Count > 0)
                {
                    view.Button([Button.GhostSm, TextButton], "Memos", key: "memos", onClick: async () => _isMemos.Value = true);
                }

                if (!isLink)
                {
                    view.Button([Button.GhostSm, TextButton], _isMuted.Value ? "Sound off" : "Sound on", key: "sound", ariaLabel: _isMuted.Value ? "Turn the voices on" : "Turn the voices off", onClick: () => MuteAsync(!_isMuted.Value));
                }

                view.Button([Button.GhostSm, TextButton], "About", key: "about", onClick: async () => _isAbout.Value = true);
            });
        });

    private static void Scroll(UIView view, Action<UIView> content) =>
        view.Box(["min-h-0 flex-1"], content: view => view.ScrollArea(rootStyle: ["h-full w-full"], content: view => view.Column(["gap-5 px-5 pb-6 pt-2 lg:px-8"], content: content)));

    private static void Quiet(UIView view, string words) => view.Box(["flex-1 px-5 pt-6 lg:px-8"], content: view => view.Text(["text-base text-muted-foreground"], words));

    private void Idle(UIView view, TableView table) =>
        Scroll(view, view =>
        {
            view.Column(["gap-2 pt-1 lg:pt-6"], content: view =>
            {
                view.Text(["font-heading text-3xl font-light leading-[1.1] tracking-tight lg:text-5xl"], "What are you deciding?");
                view.Text(["text-base text-muted-foreground"], "Five advisers argue it aloud. Cut in whenever you like.");
            });

            if (table.Notice is { } notice)
            {
                view.Box(["border-l-2 border-brand py-1 pl-4"], key: "notice", content: view => view.Text(["text-base leading-snug"], notice));
            }

            view.Column(["gap-0"], key: "samples", content: view =>
            {
                view.Text([Label, "pb-2"], "Or take one of these");

                foreach (var sample in Samples.All)
                {
                    view.Button([Button.GhostMd, "h-auto w-full justify-start whitespace-normal rounded-none border-t border-border px-0 py-3 text-left text-base font-normal leading-snug hover:bg-transparent hover:text-brand-secondary"],
                        sample.Decision, key: sample.Id, onClick: async () => Begin(ReactiveScope.UserId, null, sample.Id));
                }
            });

            view.Text(["text-xs leading-relaxed text-muted-foreground"], "The advisers are AI. The table gives no legal, medical or investment advice.");
        });

    private static void Reading(UIView view, TableView table) =>
        Scroll(view, view =>
        {
            view.Text([Label, "pt-2"], "On the table");
            view.Text(["font-heading text-2xl font-light leading-tight lg:text-3xl"], table.Decision);
            Caption(view, table);
        });

    private void Arguing(UIView view, TableView table)
    {
        view.Column(["shrink-0 gap-3 px-5 pb-3 pt-1 lg:px-8"], key: "top", content: view =>
        {
            view.Text(["font-heading text-xl font-light leading-tight lg:text-2xl"], table.Proposal);
            Rail(view, table.Stances, table.Mover, table.MoveBeat);
        });

        Scroll(view, view =>
        {
            Caption(view, table);
            var spoken = table.Record.Where(l => !(table.IsSpeaking && l.Number == table.Record[^1].Number && l.Words == table.Words)).Reverse().ToList();

            if (spoken.Count > 0)
            {
                view.Column(["gap-0"], key: "record", content: view =>
                {
                    foreach (var line in spoken)
                    {
                        view.Column(["gap-0.5 border-t border-border py-2.5"], key: $"l{line.Number}", content: view =>
                        {
                            view.Row(["flex-wrap items-baseline gap-x-2"], content: view =>
                            {
                                view.Text([$"text-sm font-semibold text-[{ClothOf(line.Who)}]"], line.Who == Table.You ? "You" : Table.OfKey(line.Who)!.Name);

                                if (line.Moved is { } moved)
                                {
                                    view.Text(["text-xs font-semibold text-brand-secondary"], $"moved to {moved.ToLowerInvariant()}");
                                }

                                if (line.IsCut)
                                {
                                    view.Text(["text-xs text-muted-foreground"], "cut short");
                                }
                            });
                            view.Text(["text-sm leading-snug text-muted-foreground"], line.Words);
                        });
                    }
                });
            }
        });

        view.Row(["shrink-0 items-center gap-5 px-5 pt-2 lg:px-8"], key: "actions", content: view =>
        {
            view.Button([Button.GhostSm, TextButton, "text-foreground"], "Wrap up", key: "wrap", disabled: table.WhyNotWrapUp != null, disabledReason: table.WhyNotWrapUp, onClick: WrapUpAsync);
            view.Button([Button.GhostSm, TextButton], "Stop", key: "stop", onClick: StopAsync);
        });
    }

    /// <summary>Who has the floor and what they are saying.</summary>
    private static void Caption(UIView view, TableView table) =>
        view.Column(["min-h-[6.5rem] gap-1.5 lg:min-h-[9rem]"], key: "caption", content: view =>
        {
            if (table.IsListening)
            {
                view.Text([Label, "text-brand-secondary"], "The table is listening");
                return;
            }

            if (Table.OfKey(table.Speaker) is not { } adviser)
            {
                view.Text([Label], table.Stage == Stage.Reading ? "Reading it" : "Thinking");
                return;
            }

            view.Row(["flex-wrap items-baseline gap-x-2"], content: view =>
            {
                view.Text([$"font-heading text-base font-semibold text-[{ClothOf(adviser.Key)}]"], adviser.Name);
                view.Text(["text-xs text-muted-foreground"], table.To == Table.You ? $"{adviser.Role} · to you" : Table.OfKey(table.To) is { } other ? $"{adviser.Role} · to {other.Name}" : adviser.Role);

                if (table.Record.LastOrDefault() is { Moved: { } moved } last && last.Words == table.Words)
                {
                    view.Text(["text-xs font-semibold text-brand-secondary"], $"moved to {moved.ToLowerInvariant()}");
                }
            });
            view.Text(["text-lg leading-snug lg:text-xl", "motion-[0:opacity-0,100:opacity-100] motion-duration-300ms motion-fill-both"], table.Words, key: $"w{table.Words.GetHashCode()}");
        });

    /// <summary>The tally: each adviser as a counter between against and for.</summary>
    private static void Rail(UIView view, IReadOnlyList<int> stances, string mover, int beat) =>
        view.Column(["gap-1.5"], key: "rail", content: view =>
        {
            view.Row(["h-9 items-end"], content: view =>
            {
                for (var stance = Stance.Least; stance <= Stance.Most; stance++)
                {
                    var at = stance;
                    view.Row(["h-9 flex-1 items-center justify-center gap-1"], key: $"s{stance}", content: view =>
                    {
                        foreach (var adviser in Table.All.Where(a => stances[(int)a.Seat] == at))
                        {
                            var moved = adviser.Key == mover ? "motion-[0:scale-[1.6],100:scale-100] motion-duration-700ms motion-fill-both" : "";
                            view.Box([$"flex size-7 items-center justify-center rounded-full bg-[{TableNodes.Cloth[(int)adviser.Seat]}] text-xs font-bold text-primary-foreground", moved], key: $"{adviser.Key}-{(adviser.Key == mover ? beat : 0)}",
                                content: view => view.Text(adviser.Name[..1]));
                        }
                    });
                }
            });
            view.Box(["h-px w-full bg-gradient-to-r from-[#343A46] via-[#A39C8D] to-[#F3E9D6]"]);
            view.Row(["justify-between"], content: view =>
            {
                view.Text([Label], "Against");
                view.Text([Label], "Undecided");
                view.Text([Label, "text-foreground"], "For");
            });
        });

    private void Composer(UIView view, TableView table) =>
        view.Row(["shrink-0 items-center gap-2 px-5 pb-4 pt-3 lg:px-8 lg:pb-7"], key: "composer", content: view =>
        {
            view.Box(["min-w-0 flex-1"], content: view =>
                view.TextField(["default", "h-12 w-full rounded-full border-border bg-muted px-5 text-base"], key: "say", placeholder: table.Stage == Stage.Debate ? "Add a fact or challenge someone" : table.Stage == Stage.Memo ? "Another decision" : "Should we", ariaLabel: table.Stage == Stage.Debate ? "Add a fact or challenge someone" : "Your decision",
                    maxLength: Topics.LongestDecision, bind: _say, clearOnSubmit: false, onSubmit: SubmitAsync));
            view.PushToTalkButton(["default", MicButton.States, "h-12 shrink-0 rounded-full bg-brand-solid px-5 text-sm font-semibold text-primary-foreground hover:bg-brand-solid"],
                key: "talk", text: "Hold to talk", permissionText: "Turn on the mic", permissionDeniedText: "Mic is blocked", holdReleaseDelayMs: 300, audioOptions: Microphone);
        });

    private async Task SubmitAsync(string text)
    {
        // What the table refuses stays in the field
        if (Hear(ReactiveScope.UserId, ReactiveScope.ClientId, text))
        {
            _say.Value = "";
        }
    }

    private void MemoPageBody(UIView view, MemoPage page, bool isLink)
    {
        if (!page.IsLoaded)
        {
            Quiet(view, "Opening the memo");
            return;
        }

        if (page.Memo is not { } memo)
        {
            Scroll(view, view =>
            {
                view.Text(["pt-4 font-heading text-2xl font-light"], page.IsFailed ? "The memo can't be read right now" : "This memo is private or gone");
                view.Text(["text-base text-muted-foreground"], page.IsFailed ? "Open the link again in a moment." : "Its owner has not shared it, or has deleted it, or nobody has opened it for 90 days.");
                view.Button([Button.PrimaryMd, Pill, "self-start"], isLink ? "Put a decision to the table" : "Back to the table", key: "home", onClick: () => LeaveMemoAsync(isLink));
            });
            return;
        }

        Scroll(view, view => MemoBody(view, memo, page.Id, page.IsShared, page.IsMine, false, null, onClose: () => LeaveMemoAsync(isLink)));
    }

    private async Task LeaveMemoAsync(bool isLink)
    {
        if (isLink)
        {
            await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
            return;
        }

        _memoPage.Value = null;
    }

    private async Task NewDecisionAsync()
    {
        lock (_gate)
        {
            if (Now == Stage.Memo)
            {
                Clear();
            }
        }
    }

    /// <param name="onClose">For a memo that was opened from a list or a link. Null for the memo of the debate that has just ended.</param>
    private void MemoBody(UIView view, Memo memo, string? id, bool isShared, bool isMine, bool isLost, string? notice, Func<Task>? onClose)
    {
        memo = memo.Whole();
        view.Column(["gap-2 pt-1"], key: "memo-head", content: view =>
        {
            view.Text([Label], $"Decision memo · {memo.At.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}");
            view.Text(["font-heading text-2xl font-light leading-tight lg:text-3xl"], memo.Proposal);

            if (!string.Equals(memo.Decision, memo.Proposal, StringComparison.Ordinal))
            {
                view.Text(["text-sm text-muted-foreground"], memo.Decision);
            }

            view.Text(["pt-1 font-heading text-lg font-semibold text-brand-secondary"], memo.Headline);
        });

        if (notice != null)
        {
            view.Text(["text-sm text-muted-foreground"], notice, key: "memo-notice");
        }

        view.Column(["gap-1 border-l-2 border-brand py-1 pl-4"], key: "first", content: view =>
        {
            view.Text([Label, "text-brand-secondary"], "Find out first");
            view.Text(["text-lg leading-snug"], memo.First);
        });

        view.Column(["gap-1.5"], key: "agree", content: view =>
        {
            view.Text([Label], "Where they agree");

            if (memo.Agree.Count == 0)
            {
                view.Text(["text-base text-muted-foreground"], "No point of agreement was written down.");
            }

            foreach (var (point, i) in memo.Agree.Select((p, i) => (p, i)))
            {
                view.Text(["text-base leading-snug"], point, key: $"a{i}");
            }
        });

        view.Column(["gap-2"], key: "split", content: view =>
        {
            view.Text([Label], "Where they split");

            if (!memo.IsSplit)
            {
                view.Text(["text-base text-muted-foreground"], "No two advisers ended on opposite sides.");
            }

            foreach (var side in memo.Sides)
            {
                view.Column(["gap-0.5"], key: side.Name, content: view =>
                {
                    view.Row(["flex-wrap items-baseline gap-x-2"], content: view =>
                    {
                        view.Text(["text-sm font-semibold"], side.Name);

                        foreach (var seat in side.Who)
                        {
                            view.Text([$"text-sm font-semibold text-[{TableNodes.Cloth[(int)seat]}]"], Table.Of(seat).Name, key: Table.Of(seat).Key);
                        }
                    });

                    if (side.Why.Length > 0)
                    {
                        view.Text(["text-base leading-snug"], side.Why);
                    }
                });
            }
        });

        view.Column(["gap-0"], key: "minds", content: view =>
        {
            view.Text([Label, "pb-1.5"], "What would change each mind");

            foreach (var stand in memo.Stands)
            {
                var adviser = Table.Of(stand.Seat);
                view.Column(["gap-0.5 border-t border-border py-2.5"], key: adviser.Key, content: view =>
                {
                    view.Row(["flex-wrap items-baseline gap-x-2"], content: view =>
                    {
                        view.Text([$"text-sm font-semibold text-[{TableNodes.Cloth[(int)stand.Seat]}]"], adviser.Name);
                        view.Text(["text-xs text-muted-foreground"], stand.Stance == stand.Opened ? Stance.Label(stand.Stance) : $"{Stance.Label(stand.Stance)}, from {Stance.Label(stand.Opened).ToLowerInvariant()}");
                    });
                    view.Text(["text-base leading-snug"], stand.Mind);
                });
            }
        });

        if (memo.Moved.Count > 0)
        {
            view.Column(["gap-1.5"], key: "moved", content: view =>
            {
                view.Text([Label], "Who moved");

                foreach (var (move, i) in memo.Moved.Select((m, i) => (m, i)))
                {
                    view.Text(["text-sm leading-snug text-muted-foreground"], MemoRules.ForReader(move, isMine), key: $"m{i}");
                }
            });
        }

        view.Text(["text-xs leading-relaxed text-muted-foreground"],
            $"{(memo.IsWritten ? "" : "Not all of the advisers' own sentences could be used. Those were left out or replaced by the table's standard ones. ")}{MemoRules.Source(isMine)}", key: "small-print");

        if (isLost)
        {
            view.Text(["text-sm text-muted-foreground"], "This memo couldn't be saved, so it is only on this page.", key: "lost");
        }

        if (isMine && id != null && isShared)
        {
            view.CopyField(app.JoinUrl(new { memo = id }), label: "Anybody with this link can read the memo", style: ["default", "w-full"]);
        }

        view.Row(["flex-wrap items-center gap-x-5 gap-y-2 pb-2"], key: "memo-actions", content: view =>
        {
            if (onClose == null)
            {
                view.Button([Button.PrimaryMd, Pill], "New decision", key: "new", onClick: NewDecisionAsync);
            }
            else
            {
                view.Button([Button.PrimaryMd, Pill], isMine ? "Back to the table" : "Put a decision to the table", key: "close", onClick: onClose);
            }

            if (isMine && id != null)
            {
                view.Button([Button.GhostSm, TextButton], isShared ? "Stop sharing" : "Share by link", key: "share", onClick: () => isShared ? UnshareAsync(id) : ShareAsync(id, memo));
                view.AlertDialog(title: "Delete this memo?", description: "It goes for good, and its link stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: () => DeleteOneAsync(id), key: "delete", trigger: view => view.Button([Button.OutlineErrorSm, "rounded-full"], "Delete"));
            }
        });
    }

    private void MemosDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto rounded-[24px]"], title: "Your memos", description: "", open: _isMemos.Value, onOpenChange: async open => _isMemos.Value = open, content: view =>
            view.Column(["gap-0"], content: view =>
            {
                foreach (var card in _memos.Value)
                {
                    view.Button([Button.GhostMd, "h-auto w-full flex-col items-start gap-0.5 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: card.Id, ariaLabel: $"Open the memo on {card.Proposal}",
                        onClick: async () =>
                        {
                            _isMemos.Value = false;
                            await OpenMemoAsync(card.Id);
                        }, content: view =>
                        {
                            view.Text(["text-base font-medium leading-snug"], card.Proposal);
                            view.Text(["text-sm text-muted-foreground"], $"{card.Headline} · {card.MadeAt.ToString("d MMM", CultureInfo.InvariantCulture)}{(card.IsShared ? " · shared" : "")}");
                        });
                }
            }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-[24px]"], title: "About the table", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2 text-sm text-muted-foreground"], content: view =>
                {
                    view.Text(["block"], "Five AI advisers argue your decision. The table decides who speaks, counts where each one stands and ends the debate. An AI only writes what each adviser says, and no adviser may use a figure you did not give. A number written in English words counts as a figure when it is an amount of money, a length of time, a percentage, or a hundred or more.");
                    view.Text(["block"], "The table gives no legal, medical or investment advice, and a memo is a way to think, not an instruction.");
                    view.Text(["block"], "What you type or say goes as text to an AI from Anthropic, which may keep it for 30 days, or for two years if it looks like abuse, and trains no AI on it. When you hold the button, Deepgram turns your voice into words and keeps neither.");
                    view.Text(["block"], "OpenAI checks your decision, what you add and every line that an AI writes before it is shown or said, and keeps nothing. The advisers speak with AI voices from Microsoft, which keeps none of their lines.");
                    view.Text(["block"], "Your decision is yours alone: nobody else sees it unless you share its memo by link. Your 40 newest memos are kept until you delete them or nobody opens them for 90 days. How much you used today and yesterday is kept as well, also when you delete your data.");
                    view.Text(["block"], "Fonts: Sora by Jonathan Barnbrook and Julián Moncada, Inter by Rasmus Andersson, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "Your memos and their links go for good, and the table is cleared.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start"], "Delete my data"));
            }));
}
