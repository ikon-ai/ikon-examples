/// <summary>What lies on the table: the texts and tables in the middle, and beside them what was decided, who does what and what is open.</summary>
public partial class MinutesApp
{
    private const string Paper = "relative w-full rounded-lg bg-card ring-1 ring-border shadow-sm shadow-foreground/5";
    private const string Arrives = "motion-[0:opacity-0_translate-y-3_scale-98,100:opacity-100_translate-y-0_scale-100] motion-duration-350ms motion-ease-out";
    private const string SmallButton = "size-9 shrink-0 rounded-full p-0 text-muted-foreground";

    private void Tabletop(UIView view, Scene scene)
    {
        var call = scene.Call;
        var sheets = call.Pieces.Where(p => p.IsSheet).ToList();
        var notes = call.Pieces.Where(p => !p.IsSheet).ToList();
        var open = Rules.Open(call);

        if (call.Pieces.Count == 0)
        {
            view.Column(["mx-auto my-auto max-w-md items-center gap-2 px-6 pb-32 text-center"], key: "empty", content: view =>
            {
                view.Text(["text-xl font-semibold text-balance md:text-2xl"], scene.IsExample ? "Three colleagues have a late delivery" : call.HasBeenHeld && !IsIn ? "Nothing came to the table in this call" : "Talk as you always do");

                if (IsIn)
                {
                    view.Text(["text-muted-foreground text-pretty"], "What you decide, promise or want written comes to the table by itself.");
                }

                LeftOut(view, call);
            });
            return;
        }

        view.ScrollArea(["default", "min-h-0 w-full flex-1"], key: "pieces", content: view =>
            view.Box(["grid w-full items-start gap-4 px-4 pb-44 pt-8 md:px-8 md:pt-10 lg:grid-cols-[minmax(0,1fr)_21rem] xl:gap-6"], content: view =>
            {
                // Two fixed columns, so that a sheet never jumps when another one grows
                view.Box(["grid min-w-0 items-start gap-4 xl:gap-6", sheets.Count > 1 ? "xl:grid-cols-2" : ""], key: "sheets", content: view =>
                {
                    for (var column = 0; column < Math.Min(2, sheets.Count); column++)
                    {
                        var mine = sheets.Where((_, i) => i % 2 == column).ToList();
                        view.Column(["min-w-0 gap-4 xl:gap-6"], key: $"column-{column}", content: view =>
                        {
                            foreach (var sheet in mine)
                            {
                                Sheet(view, scene, sheet);
                            }
                        });
                    }
                });

                view.Column(["min-w-0 gap-5"], key: "notes", content: view =>
                {
                    Notes(view, scene, "Decided", notes.Where(p => p.Kind == Kind.Decision));
                    Notes(view, scene, "To do", notes.Where(p => p.Kind == Kind.Task));
                    OpenQuestions(view, scene, open);
                    Notes(view, scene, "Answered", notes.Where(p => p.Kind == Kind.Question && p.Body.Length > 0));

                    LeftOut(view, call);

                    if (scene.IsExample)
                    {
                        view.Text(["px-1 text-xs text-muted-foreground"], "The colleagues are made up. Their voices: ElevenLabs. Letters: Onest, SIL Open Font License.", key: "credits");
                    }
                });
            }));
    }

    private static void LeftOut(UIView view, Call call)
    {
        if (call.HasLeftOut)
        {
            view.Text(["px-1 text-xs text-muted-foreground"], "The safety check left something out.", key: "left-out");
        }
    }

    private void Sheet(UIView view, Scene scene, Piece piece)
    {
        var marks = Amounts.In(scene.Call, piece);
        var growth = scene.Growing.GetValueOrDefault(piece.Id);
        var hasFailed = growth?.HasFailed == true;
        var isGrowing = growth != null && !hasFailed && piece.IsEmpty;

        view.Column([Paper, Arrives, "overflow-hidden"], key: piece.Id, props: AsPiece(piece), content: view =>
        {
            Thread(view, scene, piece);
            view.Column(["w-full gap-3 px-5 pb-3 pt-4 md:px-6 md:pt-5"], content: view =>
            {
                if (_edit.Value is { } edit && edit.Id == piece.Id)
                {
                    Editor(view, edit);
                    return;
                }

                view.Words(piece.Title, false, ["text-lg font-semibold leading-snug tracking-tight"], onGap: FillerOf(scene, piece), marks: marks, field: 0, onMark: ShowerOf(marks), level: 2, key: "title");

                // The gaps are numbered through the whole piece, so the text and the table count on from the ones before them.
                // What is there stays in sight when a change to it failed
                if (hasFailed && piece.IsEmpty)
                {
                    // Nothing to show but the row below
                }
                else if (piece.Kind == Kind.Text)
                {
                    view.Words(isGrowing ? growth!.Body : piece.Body, isGrowing, ["min-h-6 leading-relaxed"], firstGap: Gaps.Before(piece, Piece.BodyField), onGap: FillerOf(scene, piece), marks: marks, field: Piece.BodyField, onMark: ShowerOf(marks), isVeiled: isGrowing && growth!.IsVeiled, key: "words");
                }
                else
                {
                    view.Rows(isGrowing ? growth!.Rows : piece.Rows, isGrowing, ["min-h-6 text-[0.95rem]"], firstGap: Gaps.Before(piece, Piece.BodyField + 1), onGap: FillerOf(scene, piece), marks: marks, onMark: ShowerOf(marks), isVeiled: isGrowing && growth!.IsVeiled, key: "rows");
                }

                if (hasFailed)
                {
                    view.Row(["flex-wrap items-center gap-3 pb-2"], key: "failed", content: view =>
                    {
                        view.Text(["text-muted-foreground"], piece.IsEmpty ? "The AI couldn't write this." : "The AI couldn't make the last change.");

                        if (scene.CanChange)
                        {
                            view.Button([Button.OutlineMd], "Try again", onClick: async () => WriteAgain(piece));
                        }
                    });
                }

                Foot(view, scene, piece, isGrowing);
            });
        });
    }

    private Func<int, Task>? FillerOf(Scene scene, Piece piece) =>
        !scene.CanChange ? null : async index => Ask(Gaps.Of(piece).FirstOrDefault(g => g.Index == index));

    /// <summary>The pieces that somebody is editing. Asked for inside a change, so that an edit can't begin between the question and the change.</summary>
    private HashSet<string> Held => [.. _editing.Keys];

    private Func<int, Task> ShowerOf(IReadOnlyList<Mark> marks) => async index => _mark.Value = marks.ElementAtOrDefault(index);

    /// <summary>What was said for an amount, a date or a time. When it can be read in two ways, somebody says which it is.</summary>
    private void MarkDialog(UIView view, Scene scene)
    {
        var mark = _mark.Value;
        var line = mark == null ? null : scene.Call.LineOf(mark.Line.Number);
        view.Dialog(["default", "w-[min(26rem,94vw)]"], key: "mark", open: line != null, onOpenChange: async _ => _mark.Value = null, title: mark?.Doubt == null ? "What was said" : $"{mark.Doubt.Shown} or {mark.Doubt.Other}?", content: view =>
        {
            if (line == null)
            {
                return;
            }

            view.Column(["w-full gap-4 pt-1"], content: view =>
            {
                Moment(view, scene, line);

                if (mark!.Doubt is { } doubt && line.Doubts.Contains(doubt) && scene.CanChange)
                {
                    view.Row(["w-full gap-2"], content: view =>
                    {
                        Reading(view, doubt.Shown, line, doubt, false);
                        Reading(view, doubt.Other, line, doubt, true);
                    });
                }
            });
        });
    }

    private void Reading(UIView view, string words, Line line, Doubt doubt, bool isOther) =>
        view.Button([Button.OutlineMd, "h-11 flex-1 justify-center rounded-full text-base font-semibold"], words, key: words, onClick: async () =>
        {
            ChangeByMe((call, me) => Rules.WhyNotSettle(call, line.Number, doubt, isOther, Held) is { } why ? throw new UserException(why) : Rules.Settle(call, line.Number, doubt, isOther, me, Now));
            _mark.Value = null;
        });

    private static Dictionary<string, object> AsPiece(Piece piece) => new() { ["data-piece"] = piece.Id };

    /// <summary>A thin line in the colours of the people whose words made the piece.</summary>
    private static void Thread(UIView view, Scene scene, Piece piece)
    {
        var colors = piece.Lines.Select(scene.Call.LineOf).OfType<Line>().Select(l => scene.Call.PersonOf(l.PersonId)?.Color).OfType<int>().Distinct().Take(4).ToList();
        view.Column(["absolute inset-y-0 left-0 w-1 overflow-hidden rounded-l-lg"], key: "thread", content: view =>
        {
            foreach (var color in colors)
            {
                view.Box([$"w-full flex-1 bg-[{Colors[color]}]"], key: $"{color}");
            }
        });
    }

    /// <summary>Under a piece: where it came from, who agreed, and what can be done with it.</summary>
    private void Foot(UIView view, Scene scene, Piece piece, bool isGrowing)
    {
        view.Row(["min-h-9 w-full flex-wrap items-center gap-1"], key: "foot", content: view =>
        {
            if (piece.Kind == Kind.Task)
            {
                Doer(view, scene, piece);
            }

            Sources(view, scene, piece);

            if (isGrowing)
            {
                view.Text(["ml-auto py-2 text-sm text-muted-foreground"], "Writing");
                return;
            }

            if (_editing.TryGetValue(piece.Id, out var client) && !scene.IsExample && _present.TryGetValue(client, out var editor))
            {
                view.Text(["ml-auto py-2 text-sm text-muted-foreground"], $"{scene.Call.PersonOf(editor)?.Name} is editing");
                return;
            }

            // Together, so that a narrow card moves all of them to the next line
            view.Row(["ml-auto items-center gap-1"], key: "actions", content: view =>
            {
                Agreement(view, scene, piece);

                if (piece.IsSheet && !piece.IsEmpty)
                {
                    view.ActionButton([Button.GhostMd, SmallButton], action: ActionKind.CopyToClipboard, options: new CopyToClipboardActionOptions { Text = Export.ToCopy(piece) }, ariaLabel: $"Copy {piece.Title}", content: view => view.Icon("copy", ["size-4"]));
                }

                if (scene.CanChange)
                {
                    PieceMenu(view, scene, piece);
                }
            });
        });
    }

    private void Doer(UIView view, Scene scene, Piece piece) =>
        view.Row(["flex-wrap items-baseline gap-x-1.5 pr-2"], key: "doer", content: view =>
        {
            var marks = Amounts.In(scene.Call, piece);
            var who = scene.Call.People.Find(p => p.Name == piece.Who);
            view.Text([who == null ? "font-medium" : $"font-semibold text-[{Colors[who.Color]}]"], piece.Who.Length > 0 ? piece.Who : "Nobody yet");

            if (piece.When.Length > 0)
            {
                // The new day lights up when it changes
                view.Words(piece.When, false, ["text-muted-foreground"], marks: marks, field: Piece.WhenField, onMark: ShowerOf(marks), key: "when");
            }
        });

    /// <summary>Whose words a piece came from. Pressing one shows the moment.</summary>
    private void Sources(UIView view, Scene scene, Piece piece)
    {
        var lines = piece.Lines.Select(scene.Call.LineOf).OfType<Line>().ToList();

        // The first line is where it began and the last one is what it says now
        foreach (var line in lines.Count > 2 ? [lines[0], lines[^1]] : lines)
        {
            var color = scene.Call.PersonOf(line.PersonId)?.Color ?? 0;
            view.Popover(contentStyle: [Popover.Content, "w-[min(24rem,92vw)] p-4"], align: Align.Start, key: $"source-{line.Number}",
                trigger: view => view.Button(["-ml-2 inline-flex h-9 flex-row items-center gap-1.5 rounded-full px-2 text-sm text-muted-foreground hover:bg-muted"], ariaLabel: $"{line.Name} at {TimeOf(line.From)}: show the moment", content: view =>
                {
                    view.Box([$"size-2 shrink-0 rounded-full bg-[{Colors[color]}]"]);
                    view.Text([], piece.IsSheet ? $"{line.Name} {TimeOf(line.From)}" : TimeOf(line.From));
                }),
                contentSlot: view => Moment(view, scene, line));
        }
    }

    private void Moment(UIView view, Scene scene, Line line) =>
        view.Column(["gap-2.5"], content: view =>
        {
            foreach (var near in scene.Call.Lines.Where(l => Math.Abs(l.Number - line.Number) <= 4 && Math.Abs(l.From - line.From) < 40).ToList() is var all && all.IndexOf(line) is var at ? all.Skip(Math.Max(0, at - 1)).Take(3) : [])
            {
                Said(view, scene.Call, near, near == line);
            }

            if (scene.IsExample)
            {
                view.Button([Button.OutlineMd, "self-start rounded-full"], "Play", icon: "play", onClick: () => PlayMomentAsync(line));
            }
        });

    private static void Said(UIView view, Call call, Line line, bool isMarked = true)
    {
        var color = call.PersonOf(line.PersonId) is { } person ? Colors[person.Color] : "#51626F";
        view.Column(["w-full gap-0.5", isMarked ? "" : "opacity-55"], key: $"line-{line.Number}", content: view =>
        {
            view.Row(["items-baseline gap-2 text-sm"], content: view =>
            {
                view.Text([$"font-semibold text-[{color}]"], line.Name);
                view.Text(["tabular-nums text-muted-foreground"], TimeOf(line.From));
            });
            view.Text(["leading-snug text-pretty"], line.Text);
        });
    }

    private static string TimeOf(double seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    private void Agreement(UIView view, Scene scene, Piece piece)
    {
        var agreed = piece.Agreed.Select(scene.Call.PersonOf).OfType<Person>().ToList();
        var isMine = scene.CanChange && piece.Agreed.Contains(Me);

        if (agreed.Count > 0)
        {
            view.Row(["items-center -space-x-1.5 pr-1"], key: "agreed", ariaLabel: $"Agreed: {string.Join(", ", agreed.Select(p => p.Name))}", content: view =>
            {
                foreach (var person in agreed)
                {
                    view.Row([$"size-6 items-center justify-center rounded-full bg-[{Colors[person.Color]}] ring-2 ring-card motion-[0:scale-0,70:scale-120,100:scale-100] motion-duration-300ms"], key: person.Id, content: view =>
                        view.Icon("check", ["size-3.5 text-white"]));
                }
            });
        }

        if (scene.CanChange && piece.Kind != Kind.Question && !(piece.IsSheet && piece.IsEmpty) && !Gaps.Of(piece).Any())
        {
            view.Button(["inline-flex h-9 items-center rounded-full px-3 text-sm font-medium hover:bg-muted", isMine ? "text-muted-foreground" : "text-foreground"], isMine ? "Agreed" : "Agree", key: "agree", props: new Dictionary<string, object> { ["aria-pressed"] = isMine }, onClick: async () => ChangeByMe((call, me) => Rules.Agree(call, piece.Id, me)));
        }
    }

    private void PieceMenu(UIView view, Scene scene, Piece piece)
    {
        var last = scene.Call.HistoryOf(piece.Id).FirstOrDefault();
        view.DropdownMenu(contentStyle: [Menu.Content], align: Align.End, key: "menu", open: _menu.Value == piece.Id, onOpenChange: async isOpen => _menu.Value = isOpen ? piece.Id : null,
            trigger: view => view.Button([Button.GhostMd, SmallButton], icon: "ellipsis", ariaLabel: $"More for {piece.Title}"),
            content: view =>
            {
                MenuRow(view, "Edit", "pencil", async () => BeginEdit(piece));

                if (last?.Before != null)
                {
                    MenuRow(view, "Undo the last change", "undo-2", async () => ChangeByMe((call, me) => Rules.Undo(call, last.Number, me, Now)));
                    MenuRow(view, "Earlier versions", "history", async () => _versionsOf.Value = piece.Id);
                }

                if (piece.IsSheet && !piece.IsEmpty)
                {
                    var file = Export.ToFile(piece);
                    view.ActionButton([Menu.Item], action: ActionKind.DownloadFile, options: DownloadOf(file.Name, file.MimeType, file.Text), content: view => MenuLabel(view, "Download", "download"));
                }

                MenuRow(view, "Remove", "trash-2", async () =>
                {
                    ChangeByMe((call, me) => Rules.Write(call, piece.Id, me, Now, null));
                    _removed.Value = _call.Value.Changes[^1];
                });
            });
    }

    /// <summary>A row that closes the menu, which would otherwise stay open over the dialog that some rows open.</summary>
    private void MenuRow(UIView view, string text, string icon, Func<Task> onClick) =>
        view.Button([Menu.Item], key: text, ariaLabel: text, onClick: async () =>
        {
            _menu.Value = null;
            await onClick();
        }, content: view => MenuLabel(view, text, icon));

    private static void MenuLabel(UIView view, string text, string icon)
    {
        view.Icon(icon, ["size-4 shrink-0"]);
        view.Text(["truncate"], text);
    }

    private static DownloadFileActionOptions DownloadOf(string name, string mimeType, string text) =>
        // The mark at the start tells a spreadsheet that the letters are Unicode
        new() { FileName = name, MimeType = mimeType, Data = [.. mimeType == "text/csv" ? Encoding.UTF8.GetPreamble() : [], .. Encoding.UTF8.GetBytes(text)] };

    private void Notes(UIView view, Scene scene, string title, IEnumerable<Piece> pieces)
    {
        var all = pieces.ToList();

        if (all.Count == 0)
        {
            return;
        }

        view.Column(["w-full gap-2"], key: title, content: view =>
        {
            view.Heading(["px-1 text-sm font-semibold text-muted-foreground"], text: title, level: 2);

            foreach (var piece in all)
            {
                Note(view, scene, piece);
            }
        });
    }

    private void Note(UIView view, Scene scene, Piece piece) =>
        view.Column([Paper, Arrives, "gap-1 overflow-hidden px-4 pb-1.5 pt-3"], key: piece.Id, props: AsPiece(piece), content: view =>
        {
            Thread(view, scene, piece);

            if (_edit.Value is { } edit && edit.Id == piece.Id)
            {
                Editor(view, edit);
                return;
            }

            var marks = Amounts.In(scene.Call, piece);
            view.Words(piece.Title, false, ["font-medium leading-snug"], onGap: FillerOf(scene, piece), marks: marks, field: 0, onMark: ShowerOf(marks), key: "title");

            if (piece.Kind == Kind.Question)
            {
                view.Words(piece.Body, false, ["text-muted-foreground"], marks: marks, field: Piece.BodyField, onMark: ShowerOf(marks), key: "answer");
            }

            Foot(view, scene, piece, false);
        });

    /// <summary>What nobody has said yet. Somebody answers it aloud, or presses it and writes.</summary>
    private void OpenQuestions(UIView view, Scene scene, IReadOnlyList<Gap> open)
    {
        if (open.Count == 0)
        {
            return;
        }

        view.Column(["w-full gap-2"], key: "open", content: view =>
        {
            view.Heading(["px-1 text-sm font-semibold text-muted-foreground"], text: "Open", level: 2);

            foreach (var gap in open)
            {
                var piece = scene.Call.Find(gap.PieceId)!;
                view.Button([$"flex h-auto w-full flex-col items-start gap-0.5 rounded-lg bg-[#FFE1A3] px-4 py-3 text-left whitespace-normal font-normal text-foreground {Arrives}", scene.CanChange ? "hover:bg-[#FFD27A]" : "pointer-events-none"],
                    key: $"{gap.PieceId}-{gap.Question}", props: gap.Index < 0 ? AsPiece(piece) : null, onClick: async () => Ask(gap), content: view =>
                    {
                        view.Text(["font-medium leading-snug"], gap.Question);

                        if (gap.Index >= 0)
                        {
                            view.Text(["text-sm text-muted-foreground"], piece.Title);
                        }
                    });
            }
        });
    }
}
