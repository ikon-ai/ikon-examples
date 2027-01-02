public class ExplainTests
{
    [Fact]
    public void MovingAShiftSaysWhichRulesItBreaksAndWhichItMends()
    {
        var model = new Model(Some.Team(2, days: 2, cover: new Cover(1, 0, 0)), []);
        var rows = Some.Rows(model, "E-", "--");
        var moved = Explain.Move(model, rows, 0, 0, 0, 1, 0)!;
        Assert.Equal(Model.Off, moved.Rows[0][0]);
        Assert.Equal((sbyte)Shift.Early, moved.Rows[0][1]);
        Assert.Single(moved.Broken, b => b.Rule == Rule.Cover && b.Day == 0);
        Assert.Single(moved.Mended, b => b.Rule == Rule.Cover && b.Day == 1);
        // The plan that was asked about is not touched
        Assert.Equal((sbyte)Shift.Early, rows[0][0]);
    }

    [Fact]
    public void OntoACellWithAShiftTheTwoChangePlaces()
    {
        var model = new Model(Some.Team(2, days: 1, cover: new Cover(1, 1, 0)), []);
        var rows = Some.Rows(model, "E", "L");
        var moved = Explain.Move(model, rows, 0, 0, 1, 0, 0)!;
        Assert.Equal([(sbyte)Shift.Late, (sbyte)Shift.Early], moved.Rows.Select(r => r[0]));
        Assert.Empty(moved.Broken);
        // An empty cell has nothing to move, and two of the same kind change nothing
        Assert.Null(Explain.Move(model, Some.Rows(model, "-", "L"), 0, 0, 1, 0, 0));
        Assert.Null(Explain.Move(model, Some.Rows(model, "E", "E"), 0, 0, 1, 0, 0));
    }

    [Fact]
    public void ADragOntoACellThatBreaksRestIsReported()
    {
        var model = new Model(Some.Team(2, days: 3, cover: new Cover(1, 0, 0)), []);
        var moved = Explain.Move(model, Some.Rows(model, "L--", "--E"), 1, 2, 0, 1, 0)!;
        Assert.Contains(moved.Broken, b => b.Rule == Rule.Rest && b.Person == 0 && b.Day == 1);
    }

    [Fact]
    public void WhatAMoveReportsIsWhatAFullCheckOfThePlanWouldFind()
    {
        var (model, solved) = Some.Ward();
        var random = new Random(7);

        for (var i = 0; i < 300; i++)
        {
            var (p, d, q, d2) = (random.Next(model.People), random.Next(model.Days), random.Next(model.People), random.Next(model.Days));

            if (Explain.Move(model, solved.Rows, p, d, q, d2, 0) is not { } moved)
            {
                continue;
            }

            Assert.Equal(model.Check(moved.Rows).Select(b => b.Key).Order(StringComparer.Ordinal), moved.Broken.Select(b => b.Key).Order(StringComparer.Ordinal));
            Assert.Equal(model.Cost(moved.Rows).Points - solved.Points, moved.Points, 6);
        }
    }

    /// <summary>A plan with some of its cells changed at random, so that it breaks rules of every kind.</summary>
    private static sbyte[][] Shaken(Model model, sbyte[][] rows, Random random, int changes)
    {
        var shaken = Model.Copy(rows);

        for (var i = 0; i < changes; i++)
        {
            shaken[random.Next(model.People)][random.Next(model.Days)] = (sbyte)(random.Next(4) - 1);
        }

        return shaken;
    }

    // "Every rule holds" is said for a move only when its Left is 0, so Left must be what a check of the whole plan finds, also when the plan was broken before
    [Fact]
    public void OnPlansThatBreakRulesAMoveAndATradeStillAgreeWithAFullCheck()
    {
        var (ward, solved) = Some.Ward();
        // The same ward with a shift that two people must work, so that such musts are among what breaks
        var model = new Model(ward.Team, [.. ward.Wishes, Some.Wish(WishKind.WantShift, "ben", from: 2, shift: Shift.Late, id: "want1"), Some.Wish(WishKind.WantShift, "chloe", from: 2, shift: Shift.Late, id: "want2")]);
        var random = new Random(11);
        var (judged, broken) = (0, 0);

        for (var plan = 0; plan < 40; plan++)
        {
            var rows = Shaken(model, solved.Rows, random, plan % 8 * 3);
            var before = model.Check(rows);

            for (var i = 0; i < 60; i++)
            {
                var (p, d, q, d2) = (random.Next(model.People), random.Next(model.Days), random.Next(model.People), random.Next(model.Days));

                if ((i % 2 == 0 ? Explain.Move(model, rows, p, d, q, d2, before.Count) : Explain.Trade(model, rows, p, d, q, d2, before.Count)) is not { } moved)
                {
                    continue;
                }

                var after = model.Check(moved.Rows);
                Assert.Equal(after.Count, moved.Left);
                // Broken is every rule that the plan did not break before, or broke by less
                var expected = after.Where(b => before.All(was => was.Key != b.Key) || before.First(was => was.Key == b.Key).Size < b.Size - 1e-9).Select(b => b.Key).Order(StringComparer.Ordinal);
                Assert.Equal(expected, moved.Broken.Select(b => b.Key).Order(StringComparer.Ordinal));
                var mended = before.Where(b => after.All(now => now.Key != b.Key) || after.First(now => now.Key == b.Key).Size < b.Size - 1e-9).Select(b => b.Key).Order(StringComparer.Ordinal);
                Assert.Equal(mended, moved.Mended.Select(b => b.Key).Order(StringComparer.Ordinal));
                judged++;
                broken += before.Count > 0 ? 1 : 0;
            }
        }

        Assert.True(judged > 500 && broken > 300);
    }

    [Fact]
    public void MakingABrokenRuleWorseIsBreakingIt()
    {
        // An early that needs four has three. Taking a second person off it is not "nothing new"
        var model = new Model(Some.Team(6, days: 2, cover: new Cover(4, 0, 0)), []);
        var rows = Some.Rows(model, "EE", "EE", "EE", "-E", "--", "--");
        var standing = model.Check(rows).Count;
        Assert.Equal(1, standing);
        var moved = Explain.Move(model, rows, 0, 0, 4, 1, standing)!;
        Assert.Contains(moved.Broken, b => b.Rule == Rule.Cover && b.Day == 0 && b.Size == 2);
        // Somebody already over their hours gets one more shift in that week: the same rule, broken by more
        var week = new Model(Some.Team(2, days: 7, cover: new Cover(1, 0, 0)), []);
        var over = Some.Rows(week, "EEEEEE-", "------E");
        var more = Explain.Move(week, over, 1, 6, 0, 6, week.Check(over).Count)!;
        Assert.Contains(more.Broken, b => b.Rule == Rule.WeekHours && b.Person == 0);
        // A move that breaks nothing new on a plan that breaks a rule elsewhere leaves that rule broken, and says so
        var elsewhere = Explain.Move(model, rows, 1, 1, 4, 1, standing)!;
        Assert.Empty(elsewhere.Broken);
        Assert.Equal(1, elsewhere.Left);
    }

    [Fact]
    public void ATradeLeavesCoverAloneAndOnlyLegalTradesAreOffered()
    {
        var (model, solved) = Some.Ward();
        var offered = 0;

        for (var p = 0; p < model.People; p++)
        {
            var day = Enumerable.Range(0, model.Days).First(d => solved.Rows[p][d] >= 0);

            foreach (var (q, d2, points) in Explain.Trades(model, solved.Rows, p, day))
            {
                offered++;
                var traded = Explain.Trade(model, solved.Rows, p, day, q, d2, 0)!;
                Assert.Empty(model.Check(traded.Rows));
                Assert.Equal(solved.Rows[q][d2], traded.Rows[p][d2]);
                Assert.Equal(solved.Rows[p][day], traded.Rows[q][day]);
                Assert.Equal(points, traded.Points);
            }
        }

        Assert.True(offered > 0);
        // A trade that breaks the rest rule is not offered. A works two lates and B two earlies: a trade on either day gives one of them a late and then an early
        var model2 = new Model(Some.Team(2, days: 2, cover: new Cover(1, 1, 0)), []);
        var rows = Some.Rows(model2, "LL", "EE");
        Assert.DoesNotContain(Explain.Trades(model2, rows, 0, 0), t => t.Day == 0);
        Assert.Empty(Explain.Trades(model2, rows, 0, 1));
    }

    [Fact]
    public void WhyMeNamesTheSoftenedWishAndWhoElseCouldNot()
    {
        var (model, solved) = Some.Ward();
        var daniel = model.PlaceOf("daniel");
        // Three shifts on the second Saturday each need somebody who can take charge, and only Daniel, Elena and Imran may work that day
        Assert.True(solved.Rows[daniel][12] >= 0);
        var why = Explain.Cell(model, solved.Rows, daniel, 12);
        Assert.Contains(why.Reasons, r => r.WishId == Sample.Softened && r.Points == Weights.DayOff);
        Assert.Contains(why.Reasons, r => r.Text.Contains("take charge", StringComparison.Ordinal));
        // Nobody who is free that day may take it: whoever can't take charge leaves the shift without, and the other three have the day off
        Assert.All(why.Others, c => Assert.False(c.IsAllowed));
        Assert.Contains(why.Others, c => c.Person == model.PlaceOf("lena") && c.Why[0].WishId == "w10");
    }

    [Fact]
    public void WhyMeIsEmptyForADayOff()
    {
        var (model, solved) = Some.Ward();
        var hannah = model.PlaceOf("hannah");
        Assert.Equal(Model.Off, solved.Rows[hannah][10]);
        Assert.Empty(Explain.Cell(model, solved.Rows, hannah, 10).Reasons);
    }
}
