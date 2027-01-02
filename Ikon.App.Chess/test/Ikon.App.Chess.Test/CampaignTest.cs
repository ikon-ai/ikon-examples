namespace Chess.Test;

public class CampaignTest
{
    public static TheoryData<string, int> Puzzles => Steps("puzzle");

    public static TheoryData<string, int> Lines => Steps("line");

    [Theory]
    [MemberData(nameof(Puzzles))]
    public void EveryPuzzleHasAMoveThatSolvesIt(string chapterId, int step)
    {
        var chapter = Campaign.Get(chapterId)!;

        Assert.Contains(Coach.Analyse(chapter.Steps[step].Fen).Moves, move => Campaign.Solves(chapter, move));
    }

    [Theory]
    [MemberData(nameof(Lines))]
    public void EveryBookLineIsLegal(string chapterId, int step)
    {
        var lesson = Campaign.Get(chapterId)!.Steps[step];

        Assert.Equal(lesson.Line!.Count, Campaign.LineSteps(lesson.Fen, lesson.Line).Count);
    }

    private static TheoryData<string, int> Steps(string goal)
    {
        var data = new TheoryData<string, int>();

        foreach (var chapter in Campaign.Chapters)
        {
            for (var step = 0; step < chapter.Steps.Count; step++)
            {
                if (chapter.Steps[step].Goal == goal)
                {
                    data.Add(chapter.Id, step);
                }
            }
        }

        return data;
    }
}
