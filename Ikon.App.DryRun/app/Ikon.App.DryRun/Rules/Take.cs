public enum Who
{
    You,
    Them,
}

/// <summary>One line of the timed transcript.</summary>
/// <param name="StartMs">When it began, in milliseconds of the rehearsal's own clock.</param>
/// <param name="EndMs">When it ended. For a typed line, the same as its start: nobody spoke.</param>
/// <param name="IsTyped">All of it was typed.</param>
/// <param name="IsCutShort">The other party began to speak before this line was over.</param>
/// <param name="Move">For the other side's line: the move it made.</param>
/// <param name="IsOwn">For the other side's line: one of the app's own lines, said because the model's words were refused or did not come.</param>
/// <param name="CutThemOff">For the person's line: it began while the other side was speaking.</param>
/// <param name="TypedWords">For the person's line: how many of its words were typed. They count as words and not for pace.</param>
/// <param name="SpokenMs">For the person's line: how long they spoke in it, with the pauses between its spoken parts. 0 in a line from before this was kept, which is then timed from its start to its end.</param>
/// <param name="HeardWords">For a line that was cut short: how many of its words had been said by then. Null when all of it was said.</param>
/// <param name="From">For a concession: where the number stood before it, so that it can be undone when its number was never heard.</param>
/// <param name="BrokeIn">For the other side's line: it broke into a long speech.</param>
public sealed record Said(
    Who Who, int StartMs, int EndMs, string Text, bool IsTyped = false, bool IsCutShort = false, MoveKind? Move = null, decimal? Amount = null, string? Secret = null, bool IsOwn = false,
    bool CutThemOff = false, int TypedWords = 0, int SpokenMs = 0, int? HeardWords = null, decimal? From = null, bool BrokeIn = false)
{
    /// <summary>How long somebody spoke in this line, in milliseconds. Nothing for a typed line.</summary>
    public int SpokenTime => SpokenMs > 0 ? SpokenMs : IsTyped ? 0 : EndMs - StartMs;

    public double Seconds => SpokenTime / 1000.0;

    /// <summary>The part of the line that was said before it was cut short, or all of it.</summary>
    public string Heard => HeardWords is { } heard ? string.Join(' ', Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(heard)) : Text;

    /// <summary>The part that was never said because the line was cut short.</summary>
    public string Unheard => HeardWords is { } heard ? string.Join(' ', Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(heard)) : "";
}

/// <summary>The other side's mind as it was just before the person said the line at <paramref name="Line"/>. Going back to that line puts exactly this mind back.</summary>
/// <param name="Ms">Where the rehearsal's clock stood.</param>
public sealed record Moment(int Line, int Ms, Mind Mind);

/// <summary>
/// One rehearsal: its timed transcript, the other side's mind now, and that mind before each thing the person said. It never changes: every step gives a new one,
/// so a moment that was passed can be had again exactly.
/// </summary>
public sealed record Take(string Scene, IReadOnlyList<Said> Lines, IReadOnlyList<Moment> Moments, Mind Mind)
{
    /// <summary>A rehearsal may have this many lines. It is far more than its longest time allows for, and a saved one with more is not read.</summary>
    public const int MostLines = 160;

    public static Take Begin(Scene scene, int roll) => new(scene.Key, [], [], Counterpart.Begin(scene, roll));

    /// <summary>How often the other side has broken into a long speech. It is counted from the lines, so a breaking in counts even when the speech it broke into had no words.</summary>
    public int BreakIns => Lines.Count(l => l.BrokeIn);

    /// <summary>What the other side said last, or nothing.</summary>
    public string TheirLast => Lines.LastOrDefault(l => l.Who == Who.Them)?.Text ?? "";

    /// <summary>The other side says a line and makes its move. A move that the state refuses changes nothing but is said: callers check first.</summary>
    public Take TheySay(Scene scene, Said said, Move? move = null) =>
        this with
        {
            Lines = [.. Lines, move == null ? said : said with { Move = move.Kind, Amount = move.Amount, Secret = move.Secret, From = move.Kind == MoveKind.Concede ? Mind.Position : null }],
            Mind = move == null ? Mind : Counterpart.Make(scene, Mind, move),
        };

    /// <summary>The person says something. The mind before it is kept, so the moment can be tried again.</summary>
    /// <param name="cutThemOff">They began while the other side was speaking.</param>
    /// <param name="wasCutIn">The other side broke into it.</param>
    public Take YouSay(Scene scene, Said said, bool cutThemOff = false, bool wasCutIn = false)
    {
        // What the other side had not yet said when it was cut off was never given
        var settled = cutThemOff ? Settled(scene) : this;
        var heard = Counterpart.Read(scene, settled.Mind, said.Text, said.Seconds, settled.TheirLast, cutThemOff, wasCutIn);
        var line = said with { IsCutShort = wasCutIn, CutThemOff = cutThemOff, TypedWords = said.IsTyped ? Words.Count(said.Text) : said.TypedWords };
        return settled with { Lines = [.. settled.Lines, line], Moments = [.. settled.Moments, new Moment(settled.Lines.Count, said.StartMs, settled.Mind)], Mind = Counterpart.Hear(scene, settled.Mind, heard) };
    }

    /// <summary>
    /// The person went on before the other side had answered: the new words join their last line, and the whole line is heard as one,
    /// from the mind as it was before the line began. A condition that follows "okay, deal" after a pause undoes the deal this way.
    /// </summary>
    /// <param name="startMs">When the new words began.</param>
    /// <param name="isTyped">The new words were typed.</param>
    public Take YouGoOn(Scene scene, string more, int startMs, int endMs, bool wasCutIn = false, bool isTyped = false)
    {
        if (Lines.Count == 0 || Lines[^1].Who != Who.You || Moments.Count == 0 || Moments[^1].Line != Lines.Count - 1)
        {
            return this;
        }

        var last = Lines[^1];
        var spoken = last.SpokenTime;

        // Typed words add no time of speaking, and spoken words that follow typed ones are timed by themselves
        var whole = last with
        {
            Text = $"{last.Text} {more}".Trim(),
            EndMs = isTyped ? last.EndMs : Math.Max(last.EndMs, endMs),
            IsTyped = last.IsTyped && isTyped,
            TypedWords = last.TypedWords + (isTyped ? Words.Count(more) : 0),
            SpokenMs = isTyped ? spoken : spoken > 0 ? spoken + Math.Max(0, endMs - last.EndMs) : Math.Max(0, endMs - startMs),
        };

        var before = this with { Lines = [.. Lines.Take(Lines.Count - 1)], Moments = [.. Moments.Take(Moments.Count - 1)], Mind = Moments[^1].Mind };

        // Whether the line cut the other side off is a matter of how it began, and the line itself says so
        return before.YouSay(scene, whole, last.CutThemOff, wasCutIn || last.IsCutShort);
    }

    /// <summary>
    /// The other side broke into a long speech, and its line is already on the record because it was said at once. What the person had been saying is written down only now:
    /// it goes before that line, where it was said, and is heard as a speech that was broken into.
    /// </summary>
    public Take BrokenInto(Scene scene, Said said, bool cutThemOff = false)
    {
        if (Lines.Count == 0 || Lines[^1].Who != Who.Them)
        {
            return YouSay(scene, said, cutThemOff, wasCutIn: true);
        }

        var breaking = Lines[^1];
        var before = this with { Lines = [.. Lines.Take(Lines.Count - 1)] };
        var isGoingOn = before.Lines.Count > 0 && before.Lines[^1] is { Who: Who.You, IsCutShort: false } && before.Moments.Count > 0 && before.Moments[^1].Line == before.Lines.Count - 1;
        var heard = isGoingOn ? before.YouGoOn(scene, said.Text, said.StartMs, said.EndMs, wasCutIn: true) : before.YouSay(scene, said, cutThemOff, wasCutIn: true);
        return heard with { Lines = [.. heard.Lines, breaking] };
    }

    /// <summary>Marks the other side's last line as cut short by the person, and keeps how many of its words had been said by then, in proportion to the time it had played.</summary>
    public Take CutThemShort(int atMs)
    {
        if (Lines.Count == 0 || Lines[^1] is not { Who: Who.Them } last)
        {
            return this;
        }

        var at = Math.Clamp(atMs, last.StartMs, last.EndMs);
        var words = last.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        var heard = last.EndMs == last.StartMs ? words : (int)Math.Round((double)words * (at - last.StartMs) / (last.EndMs - last.StartMs), MidpointRounding.AwayFromZero);
        return this with { Lines = [.. Lines.Take(Lines.Count - 1), last with { IsCutShort = true, EndMs = at, HeardWords = Math.Clamp(heard, 0, words) }] };
    }

    /// <summary>What stopped the other side had no words in it, such as a cough: the mark is taken off its line again, and nothing counts as an interruption.</summary>
    public Take Uncut() =>
        Lines.Count > 0 && Lines[^1] is { Who: Who.Them, IsCutShort: true } last ? this with { Lines = [.. Lines.Take(Lines.Count - 1), last with { IsCutShort = false, HeardWords = null }] } : this;

    /// <summary>
    /// The other side's last line was cut short and the person has spoken. A concession whose number had not been said yet, and a fact that had not been told yet, are taken back:
    /// nobody heard them, so nobody can take them.
    /// </summary>
    private Take Settled(Scene scene)
    {
        if (Lines.Count == 0 || Lines[^1] is not { Who: Who.Them, IsCutShort: true, HeardWords: not null } last)
        {
            return this;
        }

        if (last is { Move: MoveKind.Concede, Amount: { } amount, From: { } from } && Mind.Position == amount && !Figures.In(last.Heard).Any(f => f.Value == amount))
        {
            return this with { Lines = [.. Lines.Take(Lines.Count - 1), last with { Move = MoveKind.Hold, Amount = null, From = null }], Mind = Mind with { Position = from, Concessions = Math.Max(0, Mind.Concessions - 1), Earned = true } };
        }

        if (last.Move == MoveKind.Reveal && scene.Secret(last.Secret) is { } secret && Mind.Revealed.Contains(secret.Key) && !global::Lines.Tells(secret, last.Heard))
        {
            return this with { Lines = [.. Lines.Take(Lines.Count - 1), last with { Move = MoveKind.Hold, Secret = null }], Mind = Mind with { Revealed = [.. Mind.Revealed.Where(k => k != secret.Key)] } };
        }

        return this;
    }

    /// <summary>
    /// The person went on speaking over the other side's closing words ("Then we have a deal"), which had followed what seemed to end the conversation.
    /// Those words are taken off the record, so that what the person says now joins their line and the whole is heard again: "okay, deal" and then "if you pay the shipping" is no deal.
    /// </summary>
    public Take Reopened() =>
        Mind.IsOver && Lines.Count >= 2 && Lines[^1] is { Who: Who.Them, Move: null, IsCutShort: true } && Lines[^2].Who == Who.You && Moments.Count > 0 && Moments[^1].Line == Lines.Count - 2
            ? this with { Lines = [.. Lines.Take(Lines.Count - 1)] }
            : this;

    /// <summary>The other side's last line was said to its end at this time, which was only estimated when it began.</summary>
    public Take TheyEnded(int line, int atMs) =>
        line == Lines.Count - 1 && Lines[line] is { Who: Who.Them, IsCutShort: false } said ? this with { Lines = [.. Lines.Take(line), said with { EndMs = Math.Max(said.StartMs, atMs) }] } : this;

    /// <summary>The rehearsal ended while the other side's last line was being said: the line ends at the clock, with no mark, because nobody cut in.</summary>
    public Take TheyStopped(int atMs) =>
        Lines.Count > 0 && Lines[^1] is { Who: Who.Them, IsCutShort: false } said && said.EndMs > atMs ? this with { Lines = [.. Lines.Take(Lines.Count - 1), said with { EndMs = Math.Max(said.StartMs, atMs) }] } : this;

    /// <summary>The lines of the person that can be tried again.</summary>
    public IEnumerable<int> Turns => Moments.Select(m => m.Line);

    /// <summary>
    /// The rehearsal as it was just before the person said the line at <paramref name="line"/>, or null when that is no line of theirs. The line before it is whole again:
    /// that the person cut it off belongs to what is being taken back.
    /// </summary>
    public Take? BackTo(int line)
    {
        var at = Moments.ToList().FindIndex(m => m.Line == line);

        if (at < 0)
        {
            return null;
        }

        var back = this with { Lines = [.. Lines.Take(line)], Moments = [.. Moments.Take(at)], Mind = Moments[at].Mind };
        return back.Uncut();
    }

    /// <summary>Where the clock stood at the line at <paramref name="line"/>.</summary>
    public int MsAt(int line) => Moments.FirstOrDefault(m => m.Line == line)?.Ms ?? 0;

    /// <summary>
    /// The two lines that made the deal: the one that put the agreed number on the table, and the one that took it. Null without a deal, or when no line names the number.
    /// </summary>
    public (int Offer, int Accept)? Deal(Scene scene)
    {
        if (Mind is not { Outcome: Outcome.Deal, Terms: { } terms })
        {
            return null;
        }

        var all = Lines.ToList();
        var agreed = all.FindLastIndex(l => l is { Who: Who.Them, Move: MoveKind.Agree });
        var accept = agreed >= 0 ? agreed : all.FindLastIndex(l => l.Who == Who.You);

        if (accept < 0)
        {
            return null;
        }

        var offer = agreed >= 0
            ? all.FindLastIndex(accept, l => l.Who == Who.You && (Counterpart.OfferIn(scene, l.Text) == terms || Figures.In(l.Text).Any(f => f.Value == terms)))
            : all.FindLastIndex(accept, l => l.Who == Who.Them && (l is { Move: MoveKind.Concede } && l.Amount == terms || Figures.In(l.Text).Any(f => f.Value == terms)));
        return offer < 0 ? null : (offer, accept);
    }

    /// <summary>Whether what was read from the database can be a rehearsal at all.</summary>
    public bool IsSound(Scene scene) =>
        Scene == scene.Key && Lines.Count <= MostLines && Moments.Count <= MostLines && Moments.All(m => m.Line >= 0 && m.Line < Lines.Count && Lines[m.Line].Who == Who.You && m.Mind != null)
        && Lines.All(l => l.Text != null && l.EndMs >= l.StartMs && l.StartMs >= 0) && Mind is { Asked: not null, Revealed: not null };
}
