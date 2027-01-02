/// <summary>
/// What may happen in a call, and the limits. Each rule takes a <see cref="Call"/> and gives the next one, and none knows
/// about pages or AI. A <c>WhyNot</c> method says why something can't be done, or null when it can.
/// </summary>
public static class Rules
{
    public const int MostPeople = 6;
    public const int MostPieces = 40;
    public const int MostLines = 2000;
    public const int MostChanges = 400;
    public const int LongestLine = 600;
    public const int LongestTitle = 180;
    public const int LongestText = 4000;
    public const int LongestCell = 160;
    public const int MostRows = 14;
    public const int MostColumns = 6;
    public const int DaysKept = 30;
    public const int Colors = 6;

    private const string Nobody = "Someone";
    private const string Gone = "gone";
    private const string BeingEdited = "This is being edited now. Try again when the edit is saved.";

    public static string? WhyNotEnter(Call call, string personId, IReadOnlyCollection<string> present) =>
        !present.Contains(personId) && present.Count >= MostPeople ? $"This call is full. It has room for {MostPeople} people." : null;

    /// <summary>Only the people who were in the call change its page. Others read it.</summary>
    public static string? WhyNotChange(Call call, string personId) =>
        call.PersonOf(personId) == null ? "Only people who were in the call can change this." : null;

    /// <summary>A call that has no room for more words. People go on talking, and the AI stops listening.</summary>
    public static bool IsFull(Call call) => call.Lines.Count >= MostLines;

    /// <summary>A call that people come into while nobody is in it. The days that its page is kept count from now, so a link that a team uses again keeps what the door promises.</summary>
    public static Call Begin(Call call, DateTimeOffset now) => call with { StartedAt = now };

    public static DateTimeOffset KeptUntil(Call call) => call.StartedAt.AddDays(DaysKept);

    /// <summary>Whether this is what is left of somebody who deleted their data.</summary>
    public static bool IsGone(Person person) => person.Id.StartsWith(Gone, StringComparison.Ordinal);

    public static Call Enter(Call call, string personId, string name)
    {
        name = OneLine(name, 40);
        var isNamed = name.Length > 0;
        name = isNamed ? name : "Guest";

        if (call.PersonOf(personId) is { } known)
        {
            return call with { People = call.People.Replace(known, known with { Name = isNamed ? name : known.Name }) };
        }

        var used = call.People.Select(p => p.Color).ToHashSet();
        var color = Enumerable.Range(0, Colors).Where(c => !used.Contains(c)).Append(call.People.Count % Colors).First();
        return call with { People = call.People.Add(new Person(personId, name, color)) };
    }

    /// <returns>The call, and the line or null when there was nothing to write down.</returns>
    public static (Call Call, Line? Line) Say(Call call, string personId, string text, double from, double to, ImmutableList<Doubt>? doubts = null)
    {
        text = OneLine(WithPlainMarks(text), LongestLine);

        if (call.PersonOf(personId) is not { } person || !text.Any(char.IsLetterOrDigit) || IsFull(call))
        {
            return (call, null);
        }

        var line = new Line(call.LastNumber + 1, personId, person.Name, text, from, Math.Max(from, to), doubts);
        return (call with { Lines = call.Lines.Add(line), LastNumber = line.Number, Currencies = string.Concat((call.Currencies + Amounts.NamedIn(text)).Distinct()) }, line);
    }

    /// <summary>Writes down what the AI said. Its line belongs to nobody, and nothing on the table can come from it.</summary>
    public static Call SayAloud(Call call, string text, double at) =>
        call with { Lines = call.Lines.Add(new Line(call.LastNumber + 1, "", "Minutes", text, at, at)), LastNumber = call.LastNumber + 1 };

    /// <summary>The one place where a piece is written. It keeps how the piece was, and nothing else than that is needed to undo.</summary>
    /// <param name="by">The person, or empty for the AI.</param>
    /// <param name="after">Null takes the piece away.</param>
    public static Call Write(Call call, string pieceId, string by, double at, Piece? after)
    {
        var before = call.Find(pieceId);

        if (before == null && after == null)
        {
            return call;
        }

        if (before != null && after != null)
        {
            if (after.SaysTheSameAs(before))
            {
                return call;
            }

            // Nobody has agreed to the new words
            after = after with { Agreed = [] };
        }

        var number = call.LastNumber + 1;
        // An empty sheet that is written now came to the table for this, so the two are one change
        var changes = before is { IsEmpty: true } && call.HistoryOf(pieceId).FirstOrDefault() is { Before: null } empty && empty.By == by
            ? call.Changes.Replace(empty, new Change(number, pieceId, by, at, null, after))
            : call.Changes.Add(new Change(number, pieceId, by, at, before, after));
        return call with
        {
            Pieces = after == null ? call.Pieces.Remove(before!) : before == null ? call.Pieces.Add(after) : call.Pieces.Replace(before, after),
            Changes = changes.Count > MostChanges ? changes.RemoveRange(0, changes.Count - MostChanges) : changes,
            LastNumber = number,
        };
    }

    public static Call Agree(Call call, string pieceId, string personId)
    {
        if (call.Find(pieceId) is not { } piece || call.PersonOf(personId) == null)
        {
            return call;
        }

        var agreed = piece.Agreed.Contains(personId) ? piece.Agreed.Remove(personId) : piece.Agreed.Add(personId);
        return call with { Pieces = call.Pieces.Replace(piece, piece with { Agreed = agreed }) };
    }

    /// <summary>Only the newest change of a piece can be undone, because the ones before it are no longer on the table.</summary>
    public static string? WhyNotUndo(Call call, int number)
    {
        if (call.Changes.Find(c => c.Number == number) is not { } change)
        {
            return "That change is no longer kept.";
        }

        return call.HistoryOf(change.PieceId).First() != change ? "This has changed again since." : null;
    }

    /// <summary>Puts a piece back as it was before a change. This is a change too, so it can be undone.</summary>
    public static Call Undo(Call call, int number, string by, double at)
    {
        if (WhyNotUndo(call, number) != null)
        {
            return call;
        }

        var change = call.Changes.Find(c => c.Number == number)!;
        return Write(call, change.PieceId, by, at, change.Before);
    }

    /// <summary>Puts an earlier version of a piece on the table again.</summary>
    public static Call Restore(Call call, int number, string by, double at) =>
        call.Changes.Find(c => c.Number == number) is { After: { } version } change ? Write(call, change.PieceId, by, at, version) : call;

    /// <summary>Somebody says which reading of a number is right. Every piece that has it from the same line gets it.</summary>
    /// <param name="isOther">Whether it is the reading that is not shown.</param>
    public static Call Settle(Call call, int lineNumber, Doubt doubt, bool isOther, string by, double at)
    {
        if (call.LineOf(lineNumber) is not { } line || !line.Doubts.Contains(doubt))
        {
            return call;
        }

        if (isOther)
        {
            foreach (var piece in call.Pieces)
            {
                var marks = Amounts.In(call, piece).Where(m => m.Line.Number == lineNumber && m.Doubt == doubt).ToList();
                var next = piece.With((words, field) => marks.Where(m => m.Field == field).OrderByDescending(m => m.Start)
                    .Aggregate(words, (all, m) => all[..m.Start] + Amounts.WithOther(all.Substring(m.Start, m.Length), doubt) + all[(m.Start + m.Length)..]));
                call = Write(call, piece.Id, by, at, Trim(next));
            }
        }

        // The AI reads this line when it writes again, so the line gets the right reading too
        var text = isOther ? Regex.Replace(line.Text, $@"(?<!\p{{Nd}})(one )?{Regex.Escape(doubt.Shown)}(?!\p{{Nd}})", _ => doubt.Other) : line.Text;
        call = call with { Lines = call.Lines.Replace(line, line with { Text = text, Doubts = line.Doubts.Remove(doubt) }) };

        // A currency that somebody confirms was named, and then the other amounts with its sign were meant so too
        if (isOther && "$€£¥".Contains(doubt.Other[0], StringComparison.Ordinal))
        {
            call = call with { Currencies = string.Concat((call.Currencies + doubt.Other[0]).Distinct()) };

            if (call.Lines.SelectMany(l => l.Doubts.Select(d => (l.Number, Doubt: d))).FirstOrDefault(d => d.Doubt.Other[0] == doubt.Other[0]) is { Doubt: not null } same)
            {
                return Settle(call, same.Number, same.Doubt, true, by, at);
            }
        }

        return call;
    }

    /// <summary>Remembers that something of the AI was refused, and takes away the sheet that was waiting for it.</summary>
    public static Call LeaveOut(Call call, string pieceId, double at) =>
        (call.Find(pieceId) is { IsEmpty: true } ? Write(call, pieceId, "", at, null) : call) with { HasLeftOut = true };

    /// <summary>Deletes what people said. The pieces stay, without the words that they came from.</summary>
    public static Call Forget(Call call) => call with { Lines = [], IsForgotten = true };

    /// <summary>An empty call at the same link. The numbers go on, so nothing that was under way for the old call fits the new one.</summary>
    public static Call Empty(Call call, DateTimeOffset now) => new(call.Id, call.Language, now, LastNumber: call.LastNumber);

    /// <summary>Takes everything out that a person said, and their name, when they delete their account.</summary>
    public static Call Without(Call call, string personId)
    {
        if (call.PersonOf(personId) is not { } person)
        {
            return call;
        }

        var name = new Regex($@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(person.Name)}(?![\p{{L}}\p{{N}}])");
        return call with
        {
            People = call.People.Replace(person, person with { Id = $"{Gone}{call.People.IndexOf(person)}", Name = Nobody }),
            Lines = call.Lines.RemoveAll(l => l.PersonId == personId),
            Pieces = [.. call.Pieces.Select(p => p.With((words, _) => name.Replace(words, Nobody)) with { Agreed = p.Agreed.Remove(personId) })],
            // The earlier versions may have the person's words in them
            Changes = [],
        };
    }

    /// <summary>Every question that is open: the ones that were asked, and the gaps in what is on the table.</summary>
    public static IReadOnlyList<Gap> Open(Call call) =>
        [.. call.Pieces.Where(p => p.Kind == Kind.Question && p.Body.Length == 0).Select(p => new Gap(p.Id, -1, p.Title)), .. call.Pieces.SelectMany(Gaps.Of)];

    /// <summary>Saving an edit writes the whole piece as its editor has it, so an answer given meanwhile would be lost.</summary>
    /// <param name="held">The pieces that somebody is editing.</param>
    public static string? WhyNotAnswer(Gap gap, IReadOnlySet<string> held) => held.Contains(gap.PieceId) ? BeingEdited : null;

    /// <summary>The other reading goes into every piece that has the number, so none of them may be in somebody's editor.</summary>
    /// <param name="held">The pieces that somebody is editing.</param>
    public static string? WhyNotSettle(Call call, int lineNumber, Doubt doubt, bool isOther, IReadOnlySet<string> held) =>
        isOther && call.Pieces.Any(p => held.Contains(p.Id) && Amounts.In(call, p).Any(m => m.Line.Number == lineNumber && m.Doubt == doubt)) ? BeingEdited : null;

    /// <summary>A piece as its editor gets it. A table that has nothing yet begins with two empty headings, because there is no row to write in otherwise.</summary>
    public static Piece ForEditing(Piece piece) => piece is { Kind: Kind.Table, Rows.Count: 0 } ? piece with { Rows = [["", ""]] } : piece;

    /// <summary>Writes a person's answer into the place that was open.</summary>
    public static Call Answer(Call call, Gap gap, string answer, string by, double at)
    {
        answer = OneLine(answer.Replace('[', '(').Replace(']', ')'), LongestTitle);

        if (answer.Length == 0 || call.Find(gap.PieceId) is not { } piece)
        {
            return call;
        }

        // Somebody may have filled it in the meantime, and then the places have moved
        if (gap.Index >= 0 && !Gaps.Of(piece).Contains(gap))
        {
            return call;
        }

        return Write(call, piece.Id, by, at, gap.Index < 0 ? piece with { Body = answer } : Gaps.Fill(piece, gap.Index, answer));
    }

    /// <summary>A piece within the limits, whoever wrote it.</summary>
    public static Piece Trim(Piece piece)
    {
        // Rows that somebody added and left empty are no table
        var isBlank = piece.Rows.All(r => r.All(string.IsNullOrWhiteSpace));
        var columns = isBlank ? 0 : Math.Min(MostColumns, piece.Rows.Select(r => r.Count).Max());
        return piece with
        {
            Title = OneLine(piece.Title, LongestTitle),
            Who = OneLine(piece.Who, 40),
            When = OneLine(piece.When, 60),
            Body = piece.Kind == Kind.Text ? Cut(piece.Body.Replace("\r", "").Trim(), LongestText) : OneLine(piece.Body, LongestTitle),
            Rows = [.. piece.Rows.Take(isBlank ? 0 : MostRows).Select(r => Enumerable.Range(0, columns).Select(i => i < r.Count ? OneLine(r[i], LongestCell) : "").ToImmutableList())],
        };
    }

    public static string OneLine(string text, int longest) => Cut(Regex.Replace(text, @"[\s\p{C}]+", " ").Trim(), longest);

    /// <summary>The recognizer now and then ends an English sentence with the marks of Chinese.</summary>
    private static string WithPlainMarks(string text) =>
        Regex.IsMatch(text, @"[\u3040-\u30ff\u3400-\u9fff]") ? text : Regex.Replace(text, "[，。？！：；]", m => $"{",.?!:;"["，。？！：；".IndexOf(m.Value[0])]} ");

    private static string Cut(string text, int longest) => text.Length <= longest ? text : text[..longest].TrimEnd();
}
