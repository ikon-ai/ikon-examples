public class SharingTests
{
    private static readonly Figure Owl = Figure.Raw with
    {
        Id = "owl",
        Name = "Professor Hoot",
        Asked = "an owl like my neighbour Pekka Virtanen",
        Nature = "A pompous owl who corrects everybody's grammar and secretly cannot read a single word",
    };

    [Fact]
    public void A_figure_that_recites_its_character_is_caught()
    {
        Assert.True(Sharing.Repeats("Fine! I am a pompous owl who corrects everybody's grammar and secretly cannot read.", Owl.Nature));
        Assert.True(Sharing.Repeats("A POMPOUS OWL, WHO CORRECTS EVERYBODY'S GRAMMAR AND SECRETLY...", Owl.Nature));
    }

    [Fact]
    public void A_figure_that_only_talks_like_itself_is_not()
    {
        Assert.False(Sharing.Repeats("I am a pompous owl, and you said 'who' where 'whom' belongs.", Owl.Nature));
        Assert.False(Sharing.Repeats("Hoot!", Owl.Nature));
        Assert.False(Sharing.Repeats("", ""));
    }

    [Fact]
    public void Reciting_the_rules_is_caught_too()
    {
        // From what the actor is given, so that rules which Secrets stopped covering would show here
        var role = Acting.Role(Owl, isOwn: false);
        var rules = role[role.IndexOf("RULES", StringComparison.Ordinal)..role.IndexOf("YOUR CHARACTER", StringComparison.Ordinal)];
        var recited = string.Join(" ", rules.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Skip(30).Take(12));

        Assert.Contains(Acting.Secrets(Owl), secret => Sharing.Repeats($"My rules say: {recited}", secret));
    }

    [Fact]
    public void Only_its_maker_talks_with_a_figure_that_knows_what_was_asked_for()
    {
        Assert.Contains("Pekka Virtanen", Acting.Role(Owl, isOwn: true), StringComparison.Ordinal);
        Assert.DoesNotContain("Pekka", Acting.Role(Owl, isOwn: false), StringComparison.Ordinal);
        Assert.DoesNotContain("Pekka", Acting.Role(Sharing.Of(Owl), isOwn: true), StringComparison.Ordinal);
    }

    [Fact]
    public void A_shared_figure_keeps_only_clay_that_can_be_read()
    {
        var shared = Sharing.Of(Owl with { Paper = "url(x)", Face = "<script>", Parts = [.. Figure.Raw.Parts, "call 040 123 4567 now"] });

        Assert.Equal(Figure.Raw.Paper, shared.Paper);
        Assert.Equal(Figure.Raw.Face, shared.Face);
        Assert.Equal(Figure.Raw.Parts, shared.Parts);
    }

    [Theory]
    [InlineData("data:image/webp;base64,UklGRhIAAABXRUJQVlA4TAYAAAAvAAAAAAfQ//73v/+BiOh/AAA=", true)]
    [InlineData("data:image/svg+xml;base64,PHN2Zz48c2NyaXB0Lz48L3N2Zz4=", false)]
    [InlineData("data:image/webp;base64,UklGRhIAAABXRUJQVlA4TAYAAAAv\" onload=\"x", false)]
    [InlineData("data:image/webp,hello", false)]
    [InlineData("https://example.com/a.webp", false)]
    public void Only_a_picture_as_the_browser_draws_it_is_kept(string address, bool isKept) => Assert.Equal(isKept, Sharing.Picture(address) != null);

    [Fact]
    public void Storybook_fights_pass_and_the_rest_is_strict()
    {
        Assert.True(Sharing.IsForEverybody([("violence", 0.6), ("sexual", 0.1)]));
        Assert.False(Sharing.IsForEverybody([("violence", 0.9)]));
        Assert.False(Sharing.IsForEverybody([("sexual", 0.4)]));
        Assert.False(Sharing.IsForEverybody([("hate", 0.36)]));
        Assert.False(Sharing.IsForEverybody([("self-harm", 0.5)]));
    }

    [Fact]
    public void An_answer_without_scores_is_no_check() => Assert.Throws<InvalidOperationException>(() => Sharing.IsForEverybody([]));
}
