public class DraftTests
{
    private const string Whole = """{"Name": "Mr \"Bo\"", "Paper": "#223344", "Face": "eyes=2 y=1", "Parts": ["a body ball", "b head \"x\" ball"], "Nature": "kind", "VoiceHow": "low"}""";

    [Fact]
    public void Reads_what_is_there_wherever_the_answer_is_cut()
    {
        var most = 0;

        for (var i = 0; i <= Whole.Length; i++)
        {
            var draft = Draft.Of(Whole[..i]);
            Assert.True(draft.Lines.Count >= most, $"A lump was lost at {i}");
            Assert.All(draft.Lines, line => Assert.Contains(line, (string[])["a body ball", "b head \"x\" ball"]));
            Assert.Contains(draft.Name, (string[])["", "Mr \"Bo\""]);
            most = draft.Lines.Count;
        }

        Assert.Equal(2, most);
    }

    [Fact]
    public void An_empty_list_has_no_lumps() => Assert.Empty(Draft.Of("""{"Parts": [], "Nature": "kind", "Voice": "Puck"}""").Lines);
}
