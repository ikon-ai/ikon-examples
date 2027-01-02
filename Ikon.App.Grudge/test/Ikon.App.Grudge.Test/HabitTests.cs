public class HabitTests
{
    [Theory]
    // Somebody at (0, 10) who looks at the boss in the middle has positive x on their right
    [InlineData(0, 10, 1, 0, Side.Right)]
    [InlineData(0, 10, -1, 0, Side.Left)]
    [InlineData(0, 10, 0, 1, Side.Back)]
    [InlineData(0, -10, 1, 0, Side.Left)]
    [InlineData(10, 0, 0, -1, Side.Right)]
    [InlineData(0, 10, 0, -1, Side.None)]
    public void SidesAreSeenByThePersonWhoDodges(double x, double z, double dx, double dz, Side side)
    {
        Assert.Equal(side, Tally.SideOf(x, z, dx, dz, 0, 0));
    }

    [Fact]
    public void ADodgeIsCountedOnceAndOnlyWhenAnAttackIsComing()
    {
        var fight = new Fight(Plan.First, 1);
        var mia = fight.Join("mia", "Mia")!;
        fight.Prepare(Plan.First);
        void Dodge()
        {
            var (x, z) = (fight.X - mia.Body.X, fight.Z - mia.Body.Z);
            var far = Mover.Far(x, z);
            // To the left of somebody who faces him
            mia.Hands = new Hands(z / far, -x / far, Buttons.Dodge);
            fight.Advance();
            mia.Hands = default;
        }

        Dodge();
        Assert.Equal(0, mia.Tally.Dodges);

        for (var i = 0; i < 100; i++)
        {
            mia.Hands = new Hands(0, 0, Buttons.Throw);
            fight.Advance();
        }

        while (fight.Attacks.Count == 0 || fight.Step < fight.Attacks[0].StrikesAt - 10)
        {
            Assert.True(fight.Step < 5000, "He never attacked");
            mia.Hands = default;
            fight.Advance();
        }

        Dodge();
        fight.Advance();
        Assert.Equal((1, 1), (mia.Tally.Left, mia.Tally.Dodges));
    }

    [Fact]
    public void ACoupleOfTimesIsNoHabitAndNeitherIsHalfOfThem()
    {
        Assert.Empty(Habits.Find([("Mia", new Tally { Left = 3 }), ("Leo", new Tally { Left = 5, Right = 5 })]));

        var habit = Assert.Single(Habits.Find([("Mia", new Tally { Left = 11, Right = 1 })]));
        Assert.Equal((HabitKind.DodgesLeft, "Mia", 11, 12), (habit.Kind, habit.Name, habit.N, habit.Of));
    }

    [Fact]
    public void AHabitOfTheCrowdTakesMostOfThem()
    {
        var left = new Tally { Left = 6, Back = 1 };
        var right = new Tally { Right = 6 };

        Assert.Contains(Habits.Find([("A", left), ("B", left), ("C", right)]), h => h is { Name: null, Kind: HabitKind.DodgesLeft });
        Assert.DoesNotContain(Habits.Find([("A", left), ("B", right), ("C", right), ("D", left)]), h => h.Name == null);
        // One busy person is not a crowd
        Assert.DoesNotContain(Habits.Find([("A", new Tally { Left = 40 }), ("B", new Tally()), ("C", new Tally())]), h => h.Name == null);
    }

    [Fact]
    public void AlwaysHelpingTheSameFriendIsNoticedAndAnsweredWhereTheHelperComes()
    {
        var habit = Assert.Single(Habits.Find([("Mia", new Tally { Helps = new() { ["Leo"] = 4, ["Noor"] = 1 } })]));

        Assert.Equal((HabitKind.HelpsSameFriend, "Leo", 4, 5), (habit.Kind, habit.Friend, habit.N, habit.Of));
        Assert.Equal(new Move(AttackKind.Slap, Aim.Favourite, Side.Stay), Answers.To(habit)[0]);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fi")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt")]
    [InlineData("sv")]
    public void EveryFactIsSaidWithItsNameAndTrueNumbersInEveryLanguage(string language)
    {
        using var file = typeof(HabitTests).Assembly.GetManifestResourceStream($"{language}.json")!;
        var phrases = Phrases.FromJson(new StreamReader(file).ReadToEnd());

        foreach (var kind in Enum.GetValues<HabitKind>())
        {
            var line = phrases.Fact(new Habit(kind, "Mia", 11, 12, "Leo", AttackKind.Slap), new Random(1));
            Assert.Contains("Mia", line, StringComparison.Ordinal);
            Assert.Contains("11", line, StringComparison.Ordinal);
            Assert.DoesNotContain("{", line, StringComparison.Ordinal);
            Assert.NotEmpty(phrases.Threat(kind, new Random(1)));

            if (kind != HabitKind.HelpsSameFriend)
            {
                Assert.Contains("11", phrases.Fact(new Habit(kind, null, 11, 12), new Random(1)), StringComparison.Ordinal);
            }
        }

        Assert.All([phrases.Began, phrases.Nothing, phrases.Won, phrases.Beaten, phrases.Deaf, phrases.Hello], Assert.NotEmpty);
    }
}
