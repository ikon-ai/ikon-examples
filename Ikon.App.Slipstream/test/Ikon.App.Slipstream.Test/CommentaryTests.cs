public class CommentaryTests
{
    private static readonly Road Coast = ReadyTracks.Road("coral-coast")!;

    private static readonly Heat Two = HeatRules.Join(HeatRules.Join(HeatRules.New(), 1, "mia", "Mia", Driver.Wheel), 2, "leo", "Leo", Driver.Wheel);
    private const int Mia = 7;
    private const int Leo = 6;

    private static CarNow Car(double progress, double done = 0, double draft = 0) => new(progress, done, 50, draft, false, 0, 0, 0, 0, 0, 0);

    /// <summary>Everybody else is far behind Mia and Leo.</summary>
    private static CarNow[] Cars(CarNow mia, CarNow leo) => [.. Enumerable.Range(0, 6).Select(i => Car(0.1 - i * 0.01)), leo, mia];

    private static Watch NewWatch(int crashesBefore = 0, int winsBefore = 0) => new(Coast, (_, _) => crashesBefore, _ => winsBefore, 0);

    private static News News(Moment moment, int weight, double at, double until) => new(moment, "Mia", "Leo", weight, at, until);

    [Fact]
    public void APassCountsOnceItHasSettled()
    {
        var watch = NewWatch();
        watch.See(Two, Cars(Car(0.50), Car(0.52)), [], 10);

        Assert.Empty(watch.See(Two, Cars(Car(0.54), Car(0.53)), [], 10.1));
        // Back again at once: that was no pass
        Assert.Empty(watch.See(Two, Cars(Car(0.55), Car(0.56)), [], 10.2));
        Assert.Empty(watch.See(Two, Cars(Car(0.58), Car(0.57)), [], 10.3));
        var pass = Assert.Single(watch.See(Two, Cars(Car(0.60), Car(0.59)), [], 10.7));
        Assert.Equal((Moment.Lead, "Mia", "Leo"), (pass.Moment, pass.A, pass.B));
    }

    [Fact]
    public void TwoPeopleWhoKeepPassingEachOtherHaveAFeud()
    {
        var watch = NewWatch();
        watch.See(Two, Cars(Car(0.50), Car(0.52)), [], 10);
        var news = new List<News>();

        for (var k = 1; k <= 3; k++)
        {
            var isMiaAhead = k % 2 == 1;

            for (var t = 0; t < 2; t++)
            {
                news.AddRange(watch.See(Two, Cars(Car(isMiaAhead ? 0.6 : 0.5), Car(isMiaAhead ? 0.5 : 0.6)), [], 10 + k * 3 + t));
            }
        }

        Assert.Equal((Moment.Feud, 3), (news[^1].Moment, news[^1].Count));
    }

    [Fact]
    public void ACrashInTheSameCornerIsRememberedFromEarlierRaces()
    {
        var watch = NewWatch(crashesBefore: 2);
        var turn = Coast.Turns[3];
        var news = watch.See(Two, Cars(Car(1 + (turn.From + turn.To) / 2), Car(0.5)), [new Happening("crash", Mia, -1, 20)], 30);
        var crash = Assert.Single(news, n => n.Moment == Moment.CrashAgain);

        Assert.Equal(("Mia", 4, 3), (crash.A, crash.Turn, crash.Count));
    }

    [Theory]
    [InlineData(0.05, new[] { Moment.Photo })]
    [InlineData(1.5, new[] { Moment.Win, Moment.Finish })]
    public void TwoCarsAtTheLineTogetherMakeAPhotoFinishInsteadOfAWin(double gap, Moment[] expected)
    {
        var watch = NewWatch();
        watch.See(Two, Cars(Car(2.9), Car(2.8)), [], 90);
        var news = watch.See(Two, Cars(Car(3, done: 95), Car(2.9)), [new Happening("finish", Mia, -1, 95)], 95).ToList();
        news.AddRange(watch.See(Two, Cars(Car(3.1, done: 95), Car(2.95)), [], 95 + gap - 0.02));
        news.AddRange(watch.See(Two, Cars(Car(3.1, done: 95), Car(3, done: 95 + gap)), [new Happening("finish", Leo, -1, 95 + gap)], 95 + gap));
        news.AddRange(watch.See(Two, Cars(Car(3.1, done: 95), Car(3.1, done: 95 + gap)), [], 97));

        Assert.Equal(expected, news.Select(n => n.Moment));
    }

    [Fact]
    public void OldNewsIsNeverSaid()
    {
        var caller = new Caller();
        caller.Hear([News(Moment.Pass, 50, at: 10, until: 11.8)]);

        Assert.Null(caller.Next(11.9, () => null) as Call.Say);
    }

    [Fact]
    public void OnlySomethingMuchBiggerCutsALineOff()
    {
        var caller = new Caller();
        caller.Speaks(true, News(Moment.Pass, 50, 10, 12), 10);
        caller.Hear([News(Moment.Lead, 72, 10.5, 12.5)]);
        Assert.Null(caller.Next(10.6, () => null));

        caller.Hear([News(Moment.Crash, 85, 10.7, 13)]);
        Assert.Equal(Moment.Crash, Assert.IsType<Call.Say>(caller.Next(10.8, () => null)).News.Moment);
    }

    [Fact]
    public void ALongSilenceIsFilled()
    {
        var caller = new Caller();
        caller.Speaks(false, null, 20);

        Assert.Null(caller.Next(20.5, () => null));
        Assert.IsType<Call.Fill>(caller.Next(20.1 + Caller.Silence, () => null));
    }

    [Theory]
    [InlineData("Mia leads Leo by 1.2 seconds!", true)]
    [InlineData("Mia johtaa, eroa 1,2 sekuntia!", true)]
    [InlineData("Mia leads by 3 seconds!", false)]
    [InlineData("Mia leads, and Otto is flying!", false)]
    [InlineData("Mia leads Leo, and what a day it has been for everybody who came here to see this race", false)]
    [InlineData("", false)]
    public void AFreshLineKeepsToItsFact(string line, bool isFaithful) =>
        Assert.Equal(isFaithful, Caller.IsFaithful(line, new Fact("Mia leads the race, 1.2 seconds ahead of Leo.", ["Mia", "Leo"]), ["Mia", "Leo", "Otto"], words: 9));

    [Fact]
    public void AFreshLineIsNotSaidWhenThePlacesHaveChanged()
    {
        var line = new FreshLine("Mia is ahead", 10, ["Mia"], "1");

        Assert.True(Caller.IsStillTrue(line, 12, "1"));
        Assert.False(Caller.IsStillTrue(line, 12, "2"));
        Assert.False(Caller.IsStillTrue(line, 12 + Caller.FreshFor, "1"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    [InlineData("fi")]
    [InlineData("sv")]
    public void EveryLanguageHasALineForEveryMomentWithNothingLeftBlank(string language)
    {
        using var reader = new StreamReader(typeof(CommentaryTests).Assembly.GetManifestResourceStream($"{language}.json")!);
        var phrases = Phrases.FromJson(reader.ReadToEnd());

        foreach (var moment in Enum.GetValues<Moment>())
        {
            // The least that a moment can come with: a crash on a straight has no corner, and a seventh crash no word
            var count = moment is Moment.Pass or Moment.Slingshot or Moment.Finish or Moment.Photo or Moment.Lead ? 1 : moment is Moment.CrashAgain or Moment.WinAgain ? 2 : moment == Moment.Feud ? 3 : 0;
            var news = new News(moment, "Mia", "Leo", 50, 0, 1, Turn: moment == Moment.CrashAgain ? 4 : 0, Count: count);

            for (var i = 0; i < 12; i++)
            {
                var line = phrases.Say(news, new Random(i));
                Assert.NotNull(line);
                Assert.DoesNotContain('{', line);
            }
        }
    }

    [Fact]
    public void ANameWithBracesIsOnlyAName()
    {
        var phrases = new Phrases(["second time"], ["first"], new Dictionary<string, IReadOnlyList<string>> { ["pass"] = ["{a} passes {b}"] });

        Assert.Equal("{b} passes Leo", phrases.Say(new News(Moment.Pass, "{b}", "Leo", 1, 0, 1), new Random(1)));
    }
}
