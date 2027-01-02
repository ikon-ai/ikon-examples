/// <summary>Changing a piece by hand, filling a gap, and going back to an earlier version.</summary>
public partial class MinutesApp
{
    private void BeginEdit(Piece piece)
    {
        lock (_gate)
        {
            if (_editing.TryGetValue(piece.Id, out var client) && client != ReactiveScope.ClientId)
            {
                throw new UserException("Somebody else is editing this now.");
            }

            StopEditing();
            _editing[piece.Id] = ReactiveScope.ClientId;
        }

        _edit.Value = _call.Value.Find(piece.Id) is { } now ? Rules.ForEditing(now) : null;
    }

    private void StopEditing()
    {
        if (_edit.Value is { } edit)
        {
            _editing.Remove(edit.Id);
            _edit.Value = null;
        }
    }

    private void SaveEdit()
    {
        if (_edit.Value is not { } edit)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(edit.Title))
        {
            throw new UserException("Give it a title first.");
        }

        // When somebody removed the piece meanwhile, it comes back with these words
        ChangeByMe((call, me) => Rules.Write(call, edit.Id, me, Now, Rules.Trim(edit)));
        StopEditing();
    }

    private void Editor(UIView view, Piece edit) =>
        view.Column(["w-full gap-3 pb-2"], key: "editor", content: view =>
        {
            view.TextField(["default", "w-full bg-card font-medium"], ariaLabel: "Title", value: edit.Title, maxLength: Rules.LongestTitle, onValueChange: async v => Set(e => e with { Title = v }));

            switch (edit.Kind)
            {
                case Kind.Text:
                    view.TextArea(["default", "w-full bg-card leading-relaxed"], ariaLabel: "Text", value: edit.Body, autoResize: true, rows: 6, maxRows: 22, maxLength: Rules.LongestText, onValueChange: async v => Set(e => e with { Body = v }));
                    break;

                case Kind.Table:
                    Cells(view, edit);
                    break;

                case Kind.Task:
                    view.Row(["gap-2"], content: view =>
                    {
                        view.TextField(["default", "min-w-0 flex-1 bg-card"], ariaLabel: "Who", placeholder: "Who", value: edit.Who, onValueChange: async v => Set(e => e with { Who = v }));
                        view.TextField(["default", "min-w-0 flex-1 bg-card"], ariaLabel: "When", placeholder: "When", value: edit.When, onValueChange: async v => Set(e => e with { When = v }));
                    });
                    break;

                case Kind.Question:
                    view.TextField(["default", "w-full bg-card"], ariaLabel: "Answer", placeholder: "Answer", value: edit.Body, onValueChange: async v => Set(e => e with { Body = v }));
                    break;
            }

            view.Row(["items-center justify-end gap-2"], content: view =>
            {
                if (edit.Kind == Kind.Table)
                {
                    var columns = edit.Rows.Select(r => r.Count).DefaultIfEmpty(0).Max();
                    view.Row(["mr-auto flex-wrap items-center gap-1"], content: view =>
                    {
                        view.Button([Button.GhostMd, "rounded-full"], "Add a row", icon: "plus", disabled: edit.Rows.Count >= Rules.MostRows, disabledReason: $"A table has at most {Rules.MostRows} rows", onClick: async () => Set(e => e with { Rows = e.Rows.Add([.. Enumerable.Repeat("", Math.Max(1, columns))]) }));
                        view.Button([Button.GhostMd, "rounded-full"], "Add a column", icon: "plus", disabled: columns >= Rules.MostColumns, disabledReason: $"A table has at most {Rules.MostColumns} columns", onClick: async () => Set(e => e with { Rows = [.. e.Rows.Select(r => r.Add(""))] }));
                    });
                }

                view.Button([Button.GhostMd, "rounded-full"], "Cancel", onClick: async () => StopEditing());
                view.Button([Button.PrimaryMd, "rounded-full"], "Save", onClick: async () => SaveEdit());
            });
        });

    private void Cells(UIView view, Piece edit) =>
        view.Column(["w-full gap-1.5"], key: "cells", content: view =>
        {
            for (var r = 0; r < edit.Rows.Count; r++)
            {
                var row = r;
                view.Row(["w-full gap-1.5"], key: $"row-{row}", content: view =>
                {
                    for (var c = 0; c < edit.Rows[row].Count; c++)
                    {
                        var cell = c;
                        view.TextField(["default", "min-w-0 flex-1 bg-card px-2 text-sm", row == 0 ? "font-medium" : ""], key: $"cell-{row}-{cell}", ariaLabel: $"Row {row + 1}, column {cell + 1}", value: edit.Rows[row][cell], maxLength: Rules.LongestCell,
                            onValueChange: async v => Set(e => e with { Rows = e.Rows.SetItem(row, e.Rows[row].SetItem(cell, v)) }));
                    }
                });
            }
        });

    private void Set(Func<Piece, Piece> change)
    {
        if (_edit.Value is { } edit)
        {
            _edit.Value = change(edit);
        }
    }

    private void Ask(Gap? gap)
    {
        if (gap != null && Rules.WhyNotAnswer(gap, Held) is { } why)
        {
            throw new UserException(why);
        }

        _gapDraft.Value = "";
        _gap.Value = gap;
    }

    private void GapDialog(UIView view, Scene scene)
    {
        var gap = _gap.Value;
        view.Dialog(["default", "w-[min(26rem,94vw)]"], key: "gap", open: gap != null, onOpenChange: async isOpen => _gap.Value = isOpen ? gap : null, title: gap?.Question ?? "", description: IsIn ? "Say it aloud, or write it here." : null, content: view =>
        {
            view.Row([Layout.Row.Form, "w-full pt-1"], content: view =>
            {
                view.TextField(["default", "min-w-0 flex-1 bg-card"], ariaLabel: gap?.Question ?? "Answer", autoFocus: true, value: _gapDraft.Value, maxLength: Rules.LongestTitle, onValueChange: async v => _gapDraft.Value = v, onSubmit: async v => FillGap(v));
                view.Button([Button.PrimaryMd], "Save", disabled: _gapDraft.Value.Trim().Length == 0, disabledReason: "Write the answer first", onClick: async () => FillGap(_gapDraft.Value));
            });
        });
    }

    private void FillGap(string answer)
    {
        if (_gap.Value is { } gap && answer.Trim().Length > 0)
        {
            ChangeByMe((call, me) => Rules.WhyNotAnswer(gap, Held) is { } why ? throw new UserException(why) : Rules.Answer(call, gap, answer, me, Now));
            _gap.Value = null;
        }
    }

    private void Versions(UIView view, Scene scene)
    {
        var id = _versionsOf.Value;
        var changes = id == null ? [] : scene.Call.HistoryOf(id).Where(c => c.After != null).ToList();
        view.Sheet(["default", "w-[min(28rem,100vw)] bg-card"], key: "versions", open: id != null, onOpenChange: async isOpen => _versionsOf.Value = isOpen ? id : null, title: "Earlier versions", content: view =>
            view.ScrollArea(["default", "min-h-0 flex-1"], content: view => view.Column(["w-full gap-5 pb-8 pt-2"], content: view =>
            {
                for (var i = 0; i < changes.Count; i++)
                {
                    var (change, version, isNow) = (changes[i], changes[i].After!, i == 0);
                    view.Column(["w-full gap-2 border-t border-border pt-4"], key: $"{change.Number}", content: view =>
                    {
                        view.Row(["w-full items-center gap-2"], content: view =>
                        {
                            view.Text(["text-sm text-muted-foreground"], $"{(change.By.Length == 0 ? "AI" : scene.Call.PersonOf(change.By)?.Name)}, {TimeOf(change.At)}");
                            view.Box(["flex-1"]);

                            if (isNow)
                            {
                                view.Text(["text-sm font-medium"], "Now");
                            }
                            else
                            {
                                view.Button([Button.OutlineSm, "rounded-full"], "Put back", onClick: async () =>
                                {
                                    ChangeByMe((call, me) => Rules.Restore(call, change.Number, me, Now));
                                    _versionsOf.Value = null;
                                });
                            }
                        });
                        view.Text(["font-medium"], string.Join(", ", new[] { version.Title, version.Who, version.When }.Where(w => w.Length > 0)));

                        if (version.Kind == Kind.Table)
                        {
                            view.Rows(version.Rows, false, ["text-sm"]);
                        }
                        else if (version.Body.Length > 0)
                        {
                            view.Words(version.Body, false, ["text-sm leading-relaxed"]);
                        }
                    });
                }
            })));
    }
}
