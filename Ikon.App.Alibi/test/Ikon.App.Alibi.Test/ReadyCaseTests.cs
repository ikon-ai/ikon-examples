using System.Text.Json;
using System.Text.Json.Serialization;

/// <summary>The cases that ship with the app are written by hand and translated, so nothing else checks them before somebody plays them.</summary>
public class ReadyCaseTests
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private static readonly IReadOnlyList<Case> All =
        [.. typeof(ReadyCaseTests).Assembly.GetManifestResourceNames().Select(n => JsonSerializer.Deserialize<Case>(typeof(ReadyCaseTests).Assembly.GetManifestResourceStream(n)!, Json)!)];

    [Fact]
    public void Each_can_be_solved_in_one_way()
    {
        Assert.All(All, c => Assert.Null(Logic.WhyNotFair(c.Plot)));
    }

    [Fact]
    public void The_words_say_what_the_plot_says_in_every_language()
    {
        Assert.All(All, c => Assert.Null(Wording.WhyNot(c)));
    }

    [Fact]
    public void Each_is_there_in_every_language_and_is_the_same_case_in_all()
    {
        var byName = All.GroupBy(c => c.Id[3..]).ToList();
        Assert.Equal(["cake", "llamas"], byName.Select(g => g.Key).Order());
        Assert.All(byName, g =>
        {
            Assert.Equal(Languages.All.Select(l => $"{l.Code}-{g.Key}").Order(), g.Select(c => c.Id).Order());
            Assert.Single(g.Select(c => JsonSerializer.Serialize(new { c.Plot, c.Times, c.Picture, Looks = c.Suspects.Select(s => s.Look) }, Json)).Distinct());
        });
    }
}
