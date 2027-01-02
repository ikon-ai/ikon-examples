using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

public class PeopleRulesTest
{
    [Theory]
    [InlineData("sam", "SAM")]
    [InlineData("  Kim Lee  ", "KIMLEE")]
    [InlineData("a|b;c", "ABC")]
    [InlineData("<b>x</b>", "BXB")]
    [InlineData("abcdefghijkl", "ABCDEFGH")]
    [InlineData("Zoë", "ZO")]
    [InlineData("!!!", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ANameIsOnlyTheLettersAndDigitsTheTubeCanShow(string? typed, string shown)
    {
        Assert.Equal(shown, PlayerNames.Clean(typed));
    }

    [Theory]
    [InlineData("p1")]
    [InlineData("P4")]
    [InlineData(" p 2 ")]
    public void NobodyCanTakeTheNameOfASeat(string typed)
    {
        // Otherwise the player on pad 2 could stand on the board as P1
        Assert.Equal("", PlayerNames.Clean(typed));
    }

    [Fact]
    public void ABoardKeepsTheBestScoresAndTheEarlierOfTwoEqualOnes()
    {
        IReadOnlyList<Score> board = [];

        foreach (var (user, points) in new[] { ("a", 10), ("b", 50), ("c", 30), ("d", 30), ("e", 20), ("f", 5), ("g", 40) })
        {
            board = ScoreBoard.With(board, new Score(user, user.ToUpperInvariant(), points));
        }

        Assert.Equal(["B", "G", "C", "D", "E"], board.Select(s => s.Name));
        Assert.Equal(new Score("b", "B", 50), ScoreBoard.Best(board));
    }

    [Theory]
    [InlineData("a", 0)]
    [InlineData("a", -5)]
    [InlineData("", 100)]
    public void AScoreOfNothingOrOfNobodyIsNotKept(string user, int points)
    {
        // A score without an owner could never be deleted by the person it belongs to
        Assert.Empty(ScoreBoard.With([], new Score(user, "P1", points)));
    }

    [Fact]
    public void DeletingOnePersonsScoresLeavesEverybodyElses()
    {
        IReadOnlyList<Score> board = [new("a", "A", 50), new("b", "B", 40), new("a", "A", 30), new("c", "C", 20)];

        Assert.Equal([new Score("b", "B", 40), new Score("c", "C", 20)], ScoreBoard.Without(board, "a"));
        Assert.Null(ScoreBoard.Best(ScoreBoard.Without([new("a", "A", 50)], "a")));
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(Limits.AsksAPersonADay, Limits.AsksARoomADay, true)]
    [InlineData(Limits.AsksAPersonADay + 1, 1, false)]
    [InlineData(1, Limits.AsksARoomADay + 1, false)]
    public void AGameGetsAnAnswerUntilThePersonOrTheRoomHasHadTheDaysShare(int byPerson, int inRoom, bool answered)
    {
        // The counts already hold the question that is being asked
        Assert.Equal(answered, Limits.MayAsk(byPerson, inRoom));
    }

    [Theory]
    [InlineData("harassment", 0.34, true)]
    [InlineData("harassment", 0.35, false)]
    [InlineData("sexual", 0.5, false)]
    [InlineData("hate/threatening", 0.4, false)]
    [InlineData("violence", 0.79, true)]
    [InlineData("violence", 0.8, false)]
    [InlineData("violence/graphic", 0.5, false)]
    [InlineData("self-harm", 0.49, true)]
    [InlineData("a-kind-added-later", 0.4, false)]
    public void WhatAModerationModelScoresDecidesWhetherEverybodyMayReadIt(string category, double score, bool fine)
    {
        Assert.Equal(fine, Checks.IsForAllAges([("harassment", 0.01), (category, score)]));
    }

    [Fact]
    public void AModerationAnswerWithoutScoresPassesNothing()
    {
        // No score means the model said nothing about the text, which must not read as "nothing wrong with it"
        Assert.False(Checks.IsForAllAges([]));
    }

    [Fact]
    public void ReadingTheScoresAgainKeepsAScoreThatIsNotSavedYet()
    {
        (string, Score)[] saved = [("blast", new("a", "A", 50)), ("blast", new("b", "B", 40)), ("rising", new("a", "A", 7))];
        (string, Score)[] unsaved = [("blast", new("c", "C", 45)), ("trails", new("c", "C", 3))];

        var boards = ScoreBoard.Boards(saved, unsaved);

        Assert.Equal(["A", "C", "B"], boards["blast"].Select(s => s.Name));
        Assert.Equal([new Score("a", "A", 7)], boards["rising"]);
        Assert.Equal([new Score("c", "C", 3)], boards["trails"]);
    }

    [Fact]
    public void ABoardReadFromItsRowsHoldsNoMoreThanItKeeps()
    {
        var saved = Enumerable.Range(1, ScoreBoard.Kept + 2).Select(n => ("blast", new Score($"u{n}", $"N{n}", 100 - n)));

        var board = ScoreBoard.Boards(saved, [("blast", new Score("late", "LATE", 1))])["blast"];

        Assert.Equal(ScoreBoard.Kept, board.Count);
        Assert.DoesNotContain(board, s => s.UserId == "late");
    }

    [Fact]
    public void AGameThatReadSomebodysSaveStartsAgainWhenTheyDeleteTheirData()
    {
        var saves = new SavesInPlay();
        saves.Read("a");

        // The player has left their pad, and the game still holds the count it read
        Assert.True(saves.Forget("a", isPlaying: false));
        Assert.False(saves.Write("a"));
        Assert.True(saves.Write("b"));

        saves.Started();
        Assert.True(saves.Write("a"));
    }

    [Fact]
    public void AGameThatWroteSomebodysSaveStartsAgainWhenTheyDeleteTheirData()
    {
        var saves = new SavesInPlay();
        Assert.True(saves.Write("a"));

        Assert.True(saves.Forget("a", isPlaying: false));
        Assert.False(saves.Write("a"));
    }

    [Fact]
    public void AGameStartsAgainForAPlayerWhoseSaveItHasNotTouchedYet()
    {
        var saves = new SavesInPlay();

        // What the game holds of them is the progress it has not written yet
        Assert.True(saves.Forget("a", isPlaying: true));
        Assert.False(saves.Write("a"));
    }

    [Fact]
    public void AGameGoesOnWhenSomebodyItNeverMetDeletesTheirData()
    {
        var saves = new SavesInPlay();
        saves.Read("b");

        Assert.False(saves.Forget("a", isPlaying: false));

        // And when they sit down later, the same game keeps their saves
        Assert.True(saves.Write("a"));
    }

    [Fact]
    public void TheLogGetsTheKindOfAnErrorAndNeverItsWords()
    {
        var typed = "words somebody typed";

        Assert.Equal("InvalidOperationException", Faults.Kind(new InvalidOperationException(typed)));
        Assert.Equal("ArgumentException", Faults.Kind(new AggregateException(typed, new ArgumentException(typed))));
    }

    [Fact]
    public void ARoomIsNamedInTheLogByAShortHashThatDoesNotOpenIt()
    {
        var room = "k3m9pq7xw2ab";
        var shown = Faults.Short(room);

        Assert.Equal(8, shown.Length);
        Assert.DoesNotContain(room[..4], shown, StringComparison.Ordinal);
        Assert.Equal(shown, Faults.Short(room));
        Assert.NotEqual(shown, Faults.Short("k3m9pq7xw2ac"));
    }
}
