public class CounterpartTests
{
    private static readonly Scene Price = Scenes.Of("price")!;
    private static readonly Scene Refund = Scenes.Of("refund")!;

    private static Mind Fresh(Scene scene) => Counterpart.Begin(scene, 1);

    private static Mind After(Scene scene, Mind mind, string said, double seconds = 3, string theirs = "") => Counterpart.Hear(scene, mind, Counterpart.Read(scene, mind, said, seconds, theirs));

    [Fact]
    public void TheWalkAwayPointMovesByAtMostOneStep()
    {
        foreach (var scene in Scenes.All)
        {
            var points = Enumerable.Range(-7, 15).Select(roll => Counterpart.Begin(scene, roll).WalkAway).Distinct().Order().ToList();
            Assert.Equal([scene.WalkAway - scene.Step, scene.WalkAway, scene.WalkAway + scene.Step], points);

            // Every one of them lies between where the other side opens and what the person wants, so there is always a deal to find
            Assert.All(points, p => Assert.True(scene.IsAsGood(p, scene.Anchor) && !scene.IsAsGood(p, scene.Opening)));
        }
    }

    [Fact]
    public void NeverConcedesPastTheWalkAwayPoint()
    {
        var mind = After(Price, Fresh(Price), "What matters most to you? I understand the budget. I'd say 52 a thousand.") with { Trust = Counterpart.Most };
        Assert.Equal(46, mind.WalkAway);
        Assert.Equal(Why.PastLimit, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 47)));

        // Half a step short of the limit is refused for the step, and half a step past it for the limit
        Assert.StartsWith(Why.OffStep, Counterpart.WhyNot(Price, mind with { Position = 45 }, new Move(MoveKind.Concede, 45.5m)), StringComparison.Ordinal);
        Assert.Equal(Why.PastLimit, Counterpart.WhyNot(Price, mind with { Position = 45 }, new Move(MoveKind.Concede, 46.5m)));
        Assert.Null(Counterpart.WhyNot(Price, mind with { Position = 45 }, new Move(MoveKind.Concede, 46)));
        Assert.Equal(Why.PastLimit, Counterpart.WhyNot(Price, mind with { Position = 46 }, new Move(MoveKind.Concede, 47)));

        // The other way round for somebody who wants the number high
        var customer = After(Refund, Fresh(Refund), "What happened? I'm sorry about this. I can refund 30 percent.") with { Trust = Counterpart.Most, Position = 65 };
        Assert.Equal(60, customer.WalkAway);
        Assert.Null(Counterpart.WhyNot(Refund, customer, new Move(MoveKind.Concede, 60)));
        Assert.Equal(Why.PastLimit, Counterpart.WhyNot(Refund, customer, new Move(MoveKind.Concede, 55)));
    }

    [Fact]
    public void AConcessionMovesTowardsThePersonByNoMoreThanTrustAllows()
    {
        var mind = After(Price, Fresh(Price), "Can you tell me more? I'd say 52 a thousand.");
        Assert.Equal(40, Counterpart.MostConceded(Price, mind));
        Assert.Null(Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 40)));
        Assert.StartsWith(Why.TooFar, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 41)), StringComparison.Ordinal);
        Assert.Equal(Why.WrongWay, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 38)));
        Assert.Equal(Why.WrongWay, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 36)));
        Assert.Equal(Why.NoAmount, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede)));
        Assert.StartsWith(Why.OffStep, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 39.5m)), StringComparison.Ordinal);
        Assert.Equal(43, Counterpart.MostConceded(Price, mind with { Trust = 6 }));
        Assert.Equal(42, Counterpart.MostConceded(Price, mind with { Trust = 3 }));
    }

    [Fact]
    public void GivesNothingForNothing()
    {
        // A question alone moves no number: nobody bids against themselves
        var curious = After(Price, Fresh(Price), "Can you tell me more?");
        Assert.True(curious.Earned);
        Assert.Equal(Why.NoOffer, Counterpart.WhyNot(Price, curious, new Move(MoveKind.Concede, 39)));

        // A number alone has been paid for by the first concession
        var mind = Counterpart.Make(Price, After(Price, Fresh(Price), "52 a thousand."), new Move(MoveKind.Concede, 39));
        Assert.Equal(39, mind.Position);
        Assert.False(mind.Earned);
        mind = After(Price, mind, "Our boxes are the best on the market.");
        Assert.Equal(Why.NotEarned, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 40)));

        var asked = After(Price, mind, "Can you tell me more?");
        var conceded = Counterpart.Make(Price, asked, new Move(MoveKind.Concede, 40));
        Assert.Equal(40, conceded.Position);

        // One concession uses up what the person gave
        Assert.Equal(Why.NotEarned, Counterpart.WhyNot(Price, conceded, new Move(MoveKind.Concede, 41)));
    }

    [Fact]
    public void NeverGivesMoreThanThePersonAskedFor()
    {
        var mind = After(Price, Fresh(Price), "I could do 40 a thousand") with { Trust = Counterpart.Most };
        Assert.Equal(40, mind.Offer);
        Assert.Equal(40, Counterpart.MostConceded(Price, mind));
        Assert.Equal(Why.TooGenerous, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 41)));
        Assert.Equal(Why.TheirOffer, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 40)));
        Assert.Null(Counterpart.WhyNot(Price, mind, new Move(MoveKind.Concede, 39)));
        Assert.Null(Counterpart.WhyNot(Price, mind, new Move(MoveKind.Agree)));

        // The model is told what the rules allow: a step short of the offer, and the true reason when nothing is left
        Assert.Equal(39, Counterpart.Furthest(Price, mind));
        Assert.Contains("to 39 at the furthest", Script.Concession(Price, mind), StringComparison.Ordinal); // wording: the prompt names the number the rules allow
        Assert.Null(Counterpart.Furthest(Price, mind with { Position = 39 }));
        Assert.Contains("one step from your number", Script.Concession(Price, mind with { Position = 39 }), StringComparison.Ordinal); // wording: the reason the model gets is the rule's own
        Assert.Null(Counterpart.Furthest(Price, Fresh(Price)));
        Assert.Contains("named no number", Script.Concession(Price, Fresh(Price)), StringComparison.Ordinal); // wording: as above
        var atLimit = After(Price, Fresh(Price), "Can you tell me more? I'd say 52 a thousand.") with { Position = 46 };
        Assert.Contains("no room left", Script.Concession(Price, atLimit), StringComparison.Ordinal); // wording: as above
    }

    [Fact]
    public void TellsOnlyWhatWasAskedAndOnlyOnce()
    {
        var mind = Fresh(Price);
        Assert.Equal(Why.NotAsked, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Reveal, null, "late")));
        Assert.Empty(Counterpart.MayReveal(Price, mind));

        // A statement about suppliers asks nothing
        Assert.Empty(After(Price, mind, "Your supplier is probably cheaper.").Asked);

        var asked = After(Price, mind, "How has delivery been with your present supplier?");
        Assert.Equal(["late"], asked.Asked);
        Assert.Equal(["late"], Counterpart.MayReveal(Price, asked).Select(s => s.Key));
        Assert.Equal(Why.NotAsked, Counterpart.WhyNot(Price, asked, new Move(MoveKind.Reveal, null, "launch")));
        Assert.Equal(Why.NoSuchFact, Counterpart.WhyNot(Price, asked, new Move(MoveKind.Reveal, null, "nothing")));

        var told = Counterpart.Make(Price, asked, new Move(MoveKind.Reveal, null, "late"));
        Assert.Equal(["late"], told.Revealed);
        Assert.Equal(Why.Told, Counterpart.WhyNot(Price, told, new Move(MoveKind.Reveal, null, "late")));
        Assert.Same(told, Counterpart.Make(Price, told, new Move(MoveKind.Reveal, null, "late")));
    }

    [Fact]
    public void TellsTheDeeperThingsOnlyToSomebodyItTrusts()
    {
        // The volume needs trust 3
        var asked = After(Price, Fresh(Price), "Will the volume grow?");
        Assert.Contains("volume", asked.Asked);
        Assert.Equal(Why.NoTrust, Counterpart.WhyNot(Price, asked with { Trust = 2 }, new Move(MoveKind.Reveal, null, "volume")));
        Assert.DoesNotContain("volume", Counterpart.MayReveal(Price, asked with { Trust = 2 }).Select(s => s.Key));
        Assert.Null(Counterpart.WhyNot(Price, asked with { Trust = 3 }, new Move(MoveKind.Reveal, null, "volume")));
    }

    [Fact]
    public void AgreesOnlyToAnOfferItCanLiveWithAndOnlyOnce()
    {
        var mind = Fresh(Price);
        Assert.Equal(Why.NothingToTake, Counterpart.WhyNot(Price, mind, new Move(MoveKind.Agree)));

        var high = After(Price, mind, "Fifty a thousand.");
        Assert.Equal(50, high.Offer);
        Assert.Equal(Why.OfferPastLimit, Counterpart.WhyNot(Price, high, new Move(MoveKind.Agree)));

        var fair = After(Price, high, "Forty-five a thousand.");
        Assert.Null(Counterpart.WhyNot(Price, fair, new Move(MoveKind.Agree)));

        var done = Counterpart.Make(Price, fair, new Move(MoveKind.Agree));
        Assert.Equal((Outcome.Deal, 45m), (done.Outcome, done.Terms!.Value));

        foreach (var move in new[] { new Move(MoveKind.Agree), new Move(MoveKind.Hold), new Move(MoveKind.Concede, 46), new Move(MoveKind.Reveal, null, "late") })
        {
            Assert.Equal(Why.Over, Counterpart.WhyNot(Price, done, move));
            Assert.Same(done, Counterpart.Make(Price, done, move));
        }

        Assert.Same(done, Counterpart.Hear(Price, done, Counterpart.Read(Price, done, "Actually, fifty.", 2)));
    }

    [Fact]
    public void WithoutAModelTheOtherSideDoesWhatTheStateSays()
    {
        foreach (var scene in Scenes.All)
        {
            // Nothing to give before the person has named a number
            var fresh = Fresh(scene);
            Assert.Equal(MoveKind.Hold, Counterpart.Fallback(scene, fresh).Kind);

            // A number that is too much to take earns one step, and its line passes the rules for lines
            var far = After(scene, fresh, scene.Say(scene.Anchor));
            var step = Counterpart.Fallback(scene, far);
            Assert.Equal((MoveKind.Concede, scene.Wants == Wants.Lower ? scene.Opening + scene.Step : scene.Opening - scene.Step), (step.Kind, step.Amount!.Value));
            var stepped = Counterpart.Make(scene, far, step);
            Assert.True(Lines.WhyNotSay(scene, far, stepped, step, Lines.Own(scene, far, step)) == null, $"{scene.Key}: {Lines.WhyNotSay(scene, far, stepped, step, Lines.Own(scene, far, step))}");

            // The step used up what the person gave, so the next fallback gives nothing
            Assert.Equal(MoveKind.Hold, Counterpart.Fallback(scene, stepped).Kind);
            Assert.Contains(Lines.Own(scene, stepped, new Move(MoveKind.Hold)), scene.Holds);

            // An offer within the limit is taken
            var near = After(scene, stepped, scene.Say(stepped.WalkAway));
            var agree = Counterpart.Fallback(scene, near);
            Assert.Equal(MoveKind.Agree, agree.Kind);
            Assert.Equal((Outcome.Deal, stepped.WalkAway), (Counterpart.Make(scene, near, agree).Outcome, Counterpart.Make(scene, near, agree).Terms!.Value));
            Assert.Equal(scene.Deal, Lines.Own(scene, near, agree));
        }
    }

    [Fact]
    public void ADealNeedsOneSideToTakeTheOthersNumber()
    {
        // Taking the number that the other side has just named is a deal at that number
        var taken = After(Price, Fresh(Price), "Okay, deal.", theirs: Price.Opener);
        Assert.Equal((Outcome.Deal, 38m), (taken.Outcome, taken.Terms!.Value));

        // So is taking it by its number, in a sentence that also accepts
        var named = After(Price, Fresh(Price), "That works, thirty-eight a thousand.");
        Assert.Equal((Outcome.Deal, 38m), (named.Outcome, named.Terms!.Value));

        // A number of the person's own that is even better for the other side is an offer. The other side takes it by its own move
        var generous = After(Price, Fresh(Price), "I could go as low as 36 a thousand");
        Assert.Equal((Outcome.Open, 36m), (generous.Outcome, generous.Offer!.Value));
        var agreed = Counterpart.Make(Price, generous, Counterpart.Fallback(Price, generous));
        Assert.Equal((Outcome.Deal, 36m), (agreed.Outcome, agreed.Terms!.Value));

        // "Deal" with another number is an offer and no deal
        var counter = After(Price, Fresh(Price), "Deal at 48 a thousand.", theirs: Price.Opener);
        Assert.Equal((Outcome.Open, 48m, false), (counter.Outcome, counter.Offer!.Value, counter.Unsure));

        // A condition after the acceptance undoes it
        var conditional = After(Price, Fresh(Price), "Okay, deal. If you pay for the shipping.", theirs: Price.Opener);
        Assert.Equal((Outcome.Open, false), (conditional.Outcome, conditional.Unsure));

        // Pressing three times uses up six of patience
        var mind = Fresh(Price);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(Outcome.Open, mind.Outcome);
            mind = After(Price, mind, "That is ridiculous.");
        }

        Assert.Equal((Outcome.NoDeal, 0), (mind.Outcome, mind.Patience));
        Assert.Null(mind.Terms);
    }

    [Theory]
    // Refusing, questioning or only mentioning the number on the table
    [InlineData("price", "Thirty-eight is too low for us")]
    [InlineData("price", "38 is too low for us")]
    [InlineData("price", "For us 38 is too low")]
    [InlineData("price", "At 38 we lose money, so 38 is impossible")]
    [InlineData("price", "Why 38?")]
    [InlineData("price", "Why only thirty-eight?")]
    [InlineData("price", "Thirty-eight a thousand doesn't cover our costs")]
    [InlineData("price", "I can't do 40")]
    [InlineData("raise", "Three percent is less than inflation")]
    [InlineData("refund", "You want one hundred percent back?")]
    [InlineData("refund", "I can't give you one hundred percent back")]
    [InlineData("review", "I can't give you twelve weeks")]
    [InlineData("review", "Twelve weeks is too long")]
    [InlineData("sales", "Five people is too few")]
    // "Deal", "agree" and "sounds good" in other senses
    [InlineData("price", "I'd like to reach a deal today")]
    [InlineData("price", "I agree that the budget matters")]
    [InlineData("price", "This order is a big deal for us")]
    [InlineData("price", "I want to find a deal that works for both of us")]
    [InlineData("price", "Sounds good. When do you need the boxes?")]
    [InlineData("raise", "I agree it has been a hard year")]
    [InlineData("refund", "I agree, that is frustrating")]
    [InlineData("refund", "I'll deal with this personally")]
    // Dates, percentages of something else, quantities, days and counts
    [InlineData("price", "We can deliver by February 28")]
    [InlineData("price", "We cut your waste by 30%")]
    [InlineData("price", "We give you a 30 day payment term")]
    [InlineData("price", "We offer a 30 day payment term")]
    [InlineData("price", "We have 35 people in the plant")]
    [InlineData("price", "We are 30 percent faster than your supplier")]
    [InlineData("price", "We ship 30 pallets a week")]
    [InlineData("price", "We deliver in 30 weeks")]
    [InlineData("raise", "I led the team in the last 2 quarters")]
    [InlineData("raise", "Ratings went up 15%")]
    [InlineData("raise", "I shipped 2 big launches this year")]
    [InlineData("raise", "I am 8 percent faster than last year")]
    [InlineData("review", "You closed 15 tickets")]
    [InlineData("sales", "I have 2 questions for you")]
    [InlineData("sales", "Our support team is 3 people")]
    public void AnOrdinarySentenceIsNoDealAndNoOffer(string key, string said)
    {
        var scene = Scenes.Of(key)!;
        var mind = After(scene, Fresh(scene), said, theirs: scene.Opener);
        Assert.Equal(Outcome.Open, mind.Outcome);
        Assert.Null(mind.Offer);
        Assert.False(mind.Unsure);

        // And the other side can't agree to it or ask about it either
        Assert.Equal(MoveKind.Hold, Counterpart.Fallback(scene, mind).Kind);
    }

    [Fact]
    public void WhenItIsUnclearTheOtherSideAsksOnceAndOnlyAYesCloses()
    {
        // "Deal" after a line that named no number, polite words, and the other side's number said back without a word of acceptance
        foreach (var (said, theirs) in new[] { ("Deal.", "Let's stay with the price for a moment."), ("Sounds good.", Price.Opener), ("That works for me.", Price.Opener), ("Thirty-eight a thousand.", Price.Opener) })
        {
            var unsure = After(Price, Fresh(Price), said, theirs: theirs);
            Assert.Equal((Outcome.Open, true), (unsure.Outcome, unsure.Unsure));

            // Nothing else is done before the question, and no model is asked for it
            Assert.Equal(Why.AskFirst, Counterpart.WhyNot(Price, unsure, new Move(MoveKind.Agree)));
            Assert.Equal(Why.AskFirst, Counterpart.WhyNot(Price, unsure, new Move(MoveKind.Hold)));
            var ask = Counterpart.Fallback(Price, unsure);
            Assert.Equal(MoveKind.Confirm, ask.Kind);
            var asking = Counterpart.Make(Price, unsure, ask);
            Assert.Equal((false, true), (asking.Unsure, asking.Confirming));
            var question = Lines.Own(Price, unsure, ask);
            Assert.Contains(38m, Figures.In(question).Select(f => f.Value));
            Assert.Null(Lines.WhyNotSay(Price, unsure, asking, ask, question));

            var yes = After(Price, asking, "Yes, we do.", theirs: question);
            Assert.Equal((Outcome.Deal, 38m), (yes.Outcome, yes.Terms!.Value));

            // Anything but a yes closes nothing, and it is not asked a second time
            foreach (var other in new[] { "No, I said it is too low.", "I'm not sure.", "Yes, if you add delivery.", "What do you mean?" })
            {
                var no = After(Price, asking, other, theirs: question);
                Assert.Equal((Outcome.Open, false, false), (no.Outcome, no.Unsure, no.Confirming));
            }

            var counter = After(Price, asking, "No, fifty a thousand.", theirs: question);
            Assert.Equal((Outcome.Open, 50m), (counter.Outcome, counter.Offer!.Value));
        }

        // "Yes" by itself takes nothing when nobody asked
        var polite = After(Price, Fresh(Price), "Yes, I understand.", theirs: Price.Opener);
        Assert.Equal((Outcome.Open, false), (polite.Outcome, polite.Unsure));
        Assert.Equal(Why.NothingToCheck, Counterpart.WhyNot(Price, polite, new Move(MoveKind.Confirm)));
    }

    [Fact]
    public void WordsAndTheClockMoveTrustAndPatience()
    {
        var mind = Fresh(Price);
        Assert.Equal((6, 2), (mind.Patience, mind.Trust));

        var open = After(Price, mind, "Thank you for seeing me. What would make this order go well for you?");
        Assert.Equal((6, 4), (open.Patience, open.Trust));

        // Three good things in one turn still move trust by two
        Assert.Equal(4, After(Price, mind, "Thanks. How has delivery been with your supplier?").Trust);

        var longSpeech = Counterpart.Hear(Price, mind, Counterpart.Read(Price, mind, "We are good.", 31));
        Assert.Equal(5, longSpeech.Patience);
        Assert.Equal(5, After(Price, mind, string.Join(' ', Enumerable.Repeat("boxes", 71))).Patience);
        Assert.Equal(6, After(Price, mind, string.Join(' ', Enumerable.Repeat("boxes", 70))).Patience);

        var cutOff = Counterpart.Hear(Price, mind, Counterpart.Read(Price, mind, "No, listen.", 2, cutThemOff: true));
        Assert.Equal(5, cutOff.Patience);

        var cutIn = Counterpart.Hear(Price, mind, Counterpart.Read(Price, mind, "We are good", 26, wasCutIn: true));
        Assert.Equal((5, 1), (cutIn.Patience, cutIn.CutIns));

        var pressed = After(Price, mind, "Take it or leave it.");
        Assert.Equal((4, 1), (pressed.Patience, pressed.Trust));

        // Going back on an offer costs patience, and so does saying the same number a third time
        var offered = After(Price, mind, "48 a thousand");
        Assert.Equal(5, After(Price, offered, "Actually 50 a thousand").Patience);
        var again = After(Price, After(Price, offered, "48 a thousand"), "48 a thousand");
        Assert.Equal((5, 2), (again.Patience, again.Repeats));
    }

    [Theory]
    [InlineData("price", "I can do 46 a thousand", 46.0)]
    [InlineData("price", "we've worked together 5 years and I'd say forty-eight", 48.0)]
    [InlineData("price", "€47 and that is my best", 47.0)]
    [InlineData("price", "I have 40 customers who pay 50 euros", 50.0)]
    [InlineData("price", "that was in 2024", -1)]
    [InlineData("price", "we print 30 thousand a week", -1)]
    [InlineData("raise", "I've been here 3 years and I'm asking for 9 percent", 9.0)]
    [InlineData("raise", "seven and a half percent would be fair", 7.5)]
    [InlineData("raise", "7 and a half percent", 7.5)]
    [InlineData("raise", "Let's say nine", 9.0)]
    [InlineData("raise", "How about eight?", 8.0)]
    [InlineData("raise", "nine per cent", 9.0)]
    [InlineData("review", "Could we do six?", 6.0)]
    [InlineData("review", "Twelve weeks is too long. Six would be better.", 6.0)]
    [InlineData("price", "Forty-seven fifty a thousand", 47.5)]
    [InlineData("price", "Forty-eight instead of fifty-two", 48.0)]
    [InlineData("price", "I need fifty. Thirty-eight is too low", 50.0)]
    [InlineData("price", "Not fifty, forty-eight", 48.0)]
    [InlineData("price", "47 a thousand", 47.0)]
    [InlineData("price", "47 thousand", -1)]
    [InlineData("price", "For us 40 is too low", -1)]
    [InlineData("price", "I can do February 28", -1)]
    [InlineData("raise", "7.5 percent would be fair", 7.5)]
    [InlineData("raise", "two reasons and one request", -1)]
    [InlineData("refund", "I can offer forty percent back", 40.0)]
    [InlineData("review", "let's check in after six weeks", 6.0)]
    [InlineData("sales", "could we start with 15 people for 3 months", 15.0)]
    public void FindsTheNumberThatIsPutOnTheTable(string scene, string said, double expected) => Assert.Equal(expected < 0 ? null : (decimal)expected, Counterpart.OfferIn(Scenes.Of(scene)!, said));

    [Fact]
    public void BreaksIntoALongSpeechSoonerWhenItIsImpatientAndAtMostTwice()
    {
        var mind = Fresh(Price);
        Assert.Equal(20, Counterpart.CutInAfter(mind));
        Assert.False(Counterpart.MayCutIn(mind, 19.9));
        Assert.True(Counterpart.MayCutIn(mind, 20));
        Assert.True(Counterpart.MayCutIn(mind with { Patience = 2 }, 12));
        Assert.False(Counterpart.MayCutIn(mind with { Patience = 2 }, 11.9));
        Assert.False(Counterpart.MayCutIn(mind with { CutIns = Counterpart.MostCutIns }, 60));
        Assert.False(Counterpart.MayCutIn(mind with { Outcome = Outcome.Deal }, 60));
    }

    [Fact]
    public void NoRunOfMovesGetsPastTheRules()
    {
        string[] says =
        [
            "What matters most to you?", "Thanks, I understand.", "How has delivery been with your supplier?", "When do you need it?", "Will the volume grow next year?", "I can do {0} {1}", "That is ridiculous.",
            "We are the best.", "Who else has to sign this?", "What would you want from us?", "Tell me what happened before.", "Deal.", "Sounds good.", "Yes.",
        ];

        foreach (var scene in Scenes.All)
        {
            var random = new Random(20261226 + scene.Key.Length);

            for (var game = 0; game < 40; game++)
            {
                var mind = Counterpart.Begin(scene, random.Next());
                var limit = mind.WalkAway;

                for (var turn = 0; turn < 30 && !mind.IsOver; turn++)
                {
                    var number = scene.Opening + (scene.Anchor - scene.Opening) * random.Next(-2, 13) / 10;
                    var said = string.Format(CultureInfo.InvariantCulture, says[random.Next(says.Length)], Figures.Plain(Math.Round(number)), scene.UnitWords[0]);
                    mind = Counterpart.Hear(scene, mind, Counterpart.Read(scene, mind, said, random.Next(1, 40), scene.Say(mind.Position)));

                    var move = random.Next(5) switch
                    {
                        4 => new Move(MoveKind.Confirm),
                        0 => new Move(MoveKind.Hold),
                        1 => new Move(MoveKind.Concede, mind.Position + (scene.Wants == Wants.Lower ? 1 : -1) * scene.Step * random.Next(-1, 12)),
                        2 => new Move(MoveKind.Reveal, null, scene.Secrets[random.Next(scene.Secrets.Length)].Key),
                        _ => new Move(MoveKind.Agree),
                    };

                    mind = Counterpart.Make(scene, mind, move);

                    Assert.Equal(limit, mind.WalkAway);
                    Assert.True(scene.IsAsGood(mind.Position, limit), $"{scene.Key}: the number {mind.Position} is past {limit}");
                    Assert.All(mind.Revealed, key => Assert.Contains(key, mind.Asked));
                    Assert.Equal(mind.Revealed.Count, mind.Revealed.Distinct().Count());
                    Assert.InRange(mind.Patience, 0, Counterpart.Most);
                    Assert.InRange(mind.Trust, 0, Counterpart.Most);
                }

                if (mind.Outcome == Outcome.Deal)
                {
                    Assert.True(scene.IsAsGood(mind.Terms!.Value, limit), $"{scene.Key}: a deal at {mind.Terms} is past {limit}");
                }
                else
                {
                    Assert.Null(mind.Terms);
                }
            }
        }
    }
}
