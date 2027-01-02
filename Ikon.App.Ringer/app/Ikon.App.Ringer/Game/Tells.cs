/// <summary>What gave a person away: the habit in which they differ most from the rest of the table, with its count.</summary>
public static class Tells
{
    /// <summary>With fewer lines than this a habit could be chance.</summary>
    public const int FewestLines = 3;

    /// <param name="Text">Reads on after the person's name.</param>
    /// <param name="Strength">How far from the others, from 0 to 1 and a little more for rare things.</param>
    private sealed record Tell(string Text, double Strength);

    /// <returns>Such as "shouts in capitals: 3 of 4 lines, the others 0 of 9". Null when there is too little to go by, or nothing sets them apart.</returns>
    public static string? Of(Player player, IReadOnlyList<Player> table)
    {
        var mine = LinesOf(player);

        if (mine.Count < FewestLines)
        {
            return null;
        }

        var me = Habits.Of(mine);
        var others = Habits.Of([.. table.Where(p => p.Id != player.Id).SelectMany(LinesOf)]);

        if (others.Lines == 0)
        {
            return null;
        }

        return Candidates(me, others).Where(t => t.Strength >= 0.4).MaxBy(t => t.Strength)?.Text;
    }

    /// <summary>What a person wrote with their own fingers. Speech is written down by a machine, so its marks say nothing about them.</summary>
    public static IReadOnlyList<string> LinesOf(Player player) => [.. player.Samples.Where(s => s.Kind is Kind.Write or Kind.Table && s.Answer.Text.Length > 0).Select(s => s.Answer.Text)];

    private static IEnumerable<Tell> Candidates(Habits me, Habits others)
    {
        yield return Much("starts with a small letter", me.SmallStarts, others.SmallStarts, "starts every line with a small letter");
        yield return Much("shouts in capitals", me.Shouts, others.Shouts);
        yield return Much("uses emoji", me.Emoji, others.Emoji, bonus: 0.05);
        yield return Much("laughs at the end", me.Laughs, others.Laughs, bonus: 0.1, text: $"writes \"{me.Laugh}\"");
        yield return Much("trails off with dots", me.Dots, others.Dots, bonus: 0.1);
        yield return Much("puts things in brackets", me.Brackets, others.Brackets, bonus: 0.1);
        yield return Much("uses exclamation marks", me.Exclamations, others.Exclamations);
        yield return Much("answers with a question", me.Questions, others.Questions, bonus: 0.05);
        yield return Much("ends with a proper full stop", me.FullStops, others.FullStops);
        yield return Much("ends lines without a full stop or any other mark", me.OpenEnds, others.OpenEnds);
        yield return Much("uses commas", me.Commas, others.Commas);

        var (longer, shorter) = (me.Words / Math.Max(1, others.Words), others.Words / Math.Max(1, me.Words));

        if (longer >= 1.4 || shorter >= 1.4)
        {
            var how = longer > shorter ? "keeps talking" : "keeps it short";
            yield return new Tell($"{how}: {Round(me.Words)} words a line, the others {Round(others.Words)}", Math.Min(0.95, 1 - (1 / Math.Max(longer, shorter)) + 0.1));
        }
    }

    private static Tell Much(string habit, Habits.Count me, Habits.Count others, string? always = null, double bonus = 0, string? text = null)
    {
        var what = me.Share == 1 && always != null ? always : text ?? habit;
        return new Tell($"{what}: {me.Times} of {me.Of} lines, the others {others.Times} of {others.Of}", me.Of == 0 || others.Of == 0 ? 0 : me.Share - others.Share + (me.Times > 0 ? bonus : 0));
    }

    private static string Round(double words) => Math.Round(words).ToString(CultureInfo.InvariantCulture);
}
