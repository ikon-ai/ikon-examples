/// <summary>The chain of locks that is built from the things in a room.</summary>
public class ChainTests
{
    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void EveryLockOfEveryChainHasExactlyOneAnswer(int size)
    {
        for (var seed = 1; seed <= 15; seed++)
        {
            var things = Stands.Room(size, seed);
            // Build throws when the chain has a fault
            var chain = Chains.Build(things, seed * 31);
            Assert.All(chain.Locks, l => Assert.Equal(1, Proof.Answers(l, things)));
        }
    }

    [Fact]
    public void TheSampleRoomGivesAChainForEverySeed()
    {
        for (var seed = 0; seed < 60; seed++)
        {
            var chain = Chains.Build(Sample.Things, seed);
            Assert.Equal([LockKind.Find, LockKind.Code, LockKind.Order, LockKind.Find], chain.Locks.Select(l => l.Kind));
            Assert.All(chain.Locks, l => Assert.InRange(l.Texts.Count, 2, Proof.MostClues));
        }
    }

    [Fact]
    public void TheSameThingsAndSeedGiveTheSameChain()
    {
        var first = Chains.Build(Sample.Things, 7).Locks.SelectMany(l => l.Texts.Prepend(l.Task));
        var second = Chains.Build(Sample.Things, 7).Locks.SelectMany(l => l.Texts.Prepend(l.Task));
        Assert.Equal(first, second);
        Assert.NotEqual(first, Chains.Build(Sample.Things, 8).Locks.SelectMany(l => l.Texts.Prepend(l.Task)));
    }

    [Fact]
    public void ThingsThatNoTraitAndNoLetterTellsApartAreNamed()
    {
        // Five things with the same traits and the same letters in their names: only "it is not the ..." is left
        Thing[] things = [.. new[] { "least", "slate", "steal", "stale", "tales" }.Select((label, i) => new Thing(i, Kind.Box, label, Trait.KeepsThings, Trait.None))];

        for (var seed = 0; seed < 30; seed++)
        {
            var chain = Chains.Build(things, seed);
            Assert.Null(Proof.Fault(chain, things));
            Assert.All(chain.Locks.OfType<FindLock>(), l => Assert.Contains(l.Texts, t => t.StartsWith("It is not the", StringComparison.Ordinal)));
        }
    }

    [Fact]
    public void AThingThatNobodyIsSureOfIsNotRuledOutByThatClue()
    {
        // Whether somebody sits on a pillow, a blanket or a rug is anybody's guess, so "made to sit on" may say that it is the sofa or the armchair, and never that it is not the pillow
        var things = Rooms.From([new(Kind.Sofa), new(Kind.Armchair), new(Kind.Pillow), new(Kind.Blanket), new(Kind.Rug)], withDetails: false);
        var said = 0;

        for (var seed = 0; seed < 30; seed++)
        {
            var chain = Chains.Build(things, seed);
            Assert.Null(Proof.Fault(chain, things));

            foreach (var find in chain.Locks.OfType<FindLock>())
            {
                foreach (var clue in find.Clues.Where(c => c.Text.Contains("sit", StringComparison.Ordinal)))
                {
                    said++;
                    Assert.Contains(find.Target.Kind, new[] { Kind.Sofa, Kind.Armchair });
                    Assert.All(things.Where(t => t.IsUnsureOf(Trait.SitOn)), t => Assert.True(clue.Fits(t)));
                }
            }
        }

        Assert.True(said > 0);
    }

    [Fact]
    public void ARoomWithTooFewThingsGetsNoChain() => Assert.Throws<InvalidOperationException>(() => Chains.Build(Stands.Room(Rooms.Fewest - 1, 1), 1));

    [Fact]
    public void ALockWithTwoAnswersIsFound()
    {
        var things = Sample.Things;
        var lamp = things.Single(t => t.Kind == Kind.Lamp);
        // The lamp and the radio both run on electricity
        var loose = new FindLock("x", "x", lamp, [new Clue<Thing>("It runs on electricity.", t => t.Has(Trait.Electric)), new Clue<Thing>("It is not soft.", t => !t.Has(Trait.Soft))]);
        Assert.Equal(2, Proof.Answers(loose, things));
        Assert.NotNull(Proof.Fault(new Chain([loose]), things));
    }

    [Fact]
    public void ALockWhoseCluesAreNotTrueOfItsAnswerIsFound()
    {
        var things = Sample.Things;
        var lamp = things.Single(t => t.Kind == Kind.Lamp);
        var wrong = new FindLock("x", "x", lamp, [new Clue<Thing>("It grows.", t => t.Has(Trait.Grows)), new Clue<Thing>("It is not soft.", t => !t.Has(Trait.Soft))]);
        Assert.Equal(0, Proof.Answers(wrong, things));
        Assert.NotNull(Proof.Fault(new Chain([wrong]), things));
    }

    [Fact]
    public void AChainAboutAThingFromAnotherRoomIsFound()
    {
        var chain = Chains.Build(Sample.Things, 3);
        Assert.NotNull(Proof.Fault(chain, Stands.Room(9, 5)));
    }

    [Fact]
    public void TheWiringNamesItsThingsAndTheKeypadItsPlace()
    {
        var chain = Chains.Build(Sample.Things, 11);
        var keypad = chain.Locks.OfType<CodeLock>().Single();
        var wiring = chain.Locks.OfType<OrderLock>().Single();
        Assert.Contains(keypad.At.Label, keypad.Task, StringComparison.Ordinal);
        Assert.All(wiring.Order, t => Assert.Contains(t.Label, wiring.Task, StringComparison.Ordinal));
        Assert.Equal(4, wiring.Order.Count);
    }

    [Fact]
    public void TheFuseAndTheBreakerAreOnDifferentThings()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var finds = Chains.Build(Stands.Room(5, seed), seed).Locks.OfType<FindLock>().ToList();
            Assert.NotEqual(finds[0].Target, finds[1].Target);
        }
    }

    [Fact]
    public void AClueIsAboutWhatIsKnownOfItsAnswerAndRulesOutOnlyWhatIsKnownToDiffer()
    {
        for (var seed = 1; seed <= 60; seed++)
        {
            var things = Stands.Seen(5 + seed % 5, seed);

            foreach (var find in Chains.Build(things, seed).Locks.OfType<FindLock>())
            {
                foreach (var clue in find.Clues)
                {
                    foreach (var (trait, _, _) in Kinds.Sayings.Where(s => s.Has == clue.Text || s.HasNot == clue.Text))
                    {
                        Assert.False(find.Target.IsUnsureOf(trait));
                        Assert.All(things.Where(t => t.IsUnsureOf(trait)), t => Assert.True(clue.Fits(t)));
                    }

                    if (clue.Text.StartsWith("It is mostly", StringComparison.Ordinal))
                    {
                        Assert.True(clue.Text.Contains("made of", StringComparison.Ordinal) || clue.Text.EndsWith("leaves.", StringComparison.Ordinal) ? find.Target.Material != Material.Unsure : find.Target.Colour != Colour.Unsure);
                        Assert.All(things.Where(t => t.Colour == Colour.Unsure && t.Material == Material.Unsure), t => Assert.True(clue.Fits(t)));
                    }

                    if (clue.Text.Contains("bigger than", StringComparison.Ordinal) || clue.Text.Contains("smaller than", StringComparison.Ordinal))
                    {
                        Assert.NotEqual(Size.Unsure, find.Target.Size);
                        Assert.All(things.Where(t => t.Size == Size.Unsure && !clue.Text.EndsWith($"the {t.Label}.", StringComparison.Ordinal)), t => Assert.True(clue.Fits(t)));
                    }

                    if (clue.Text.Contains("photo", StringComparison.Ordinal))
                    {
                        Assert.True(find.Target.HasPlace);
                        Assert.All(things.Where(t => !t.HasPlace), t => Assert.True(clue.Fits(t)));
                    }
                }
            }
        }
    }

    [Fact]
    public void LettersAreOnlyUsedWhenNothingToSeeTellsTheThingsApart()
    {
        var (withLetters, all) = (0, 0);

        for (var seed = 1; seed <= 60; seed++)
        {
            var things = Stands.Seen(5 + seed % 5, seed);

            foreach (var find in Chains.Build(things, seed).Locks.OfType<FindLock>())
            {
                all++;

                if (find.Clues.Any(c => c.About != About.Sight))
                {
                    withLetters++;
                    // Without its letters and names the lock has more than one answer, and no clue about the things themselves could change that
                    var sight = find.Clues.Where(c => c.About == About.Sight).ToList();
                    Assert.True(things.Count(t => sight.All(c => c.Fits(t))) > 1);
                }
            }
        }

        // Measured: 7 of 120 locks need letters in rooms where a third of everything is unsure
        Assert.InRange(withLetters, 0, all / 4);
    }

    [Fact]
    public void WhatALookSettlesIsUsedAndWhatAKindIsSureOfIsNotOverruled()
    {
        var things = Rooms.From([new(Kind.Rug, OnFloor: Sure.Yes, Soft: Sure.No, KeepsThings: Sure.Yes), new(Kind.Window, GivesLight: Sure.No, OnWall: Sure.Yes), new(Kind.Table, KeepsThings: Sure.Yes, Photo: 1, Left: 10, Right: 300), new(Kind.Lamp, GivesLight: Sure.No, Photo: 9, Left: 500, Right: 400)], withDetails: false);
        var (rug, window, table, lamp) = (things[0], things[1], things[2], things[3]);
        Assert.True(rug.Has(Trait.OnFloor) && !rug.IsUnsureOf(Trait.OnFloor) && rug.IsUnsureOf(Trait.OnWall));
        // A rug is soft and stores nothing, whatever a look says
        Assert.True(rug.Has(Trait.Soft) && !rug.Has(Trait.KeepsThings));
        Assert.True(window.Has(Trait.OnWall) && !window.Has(Trait.GivesLight) && !window.IsUnsureOf(Trait.GivesLight));
        Assert.True(table.Has(Trait.KeepsThings) && table.HasPlace);
        // A lamp lights a room, and a place that can't be is no place
        Assert.True(lamp.Has(Trait.GivesLight) && !lamp.HasPlace);
    }

    [Fact]
    public void LeftOfNeedsTheSamePhotoAndRoomBetween()
    {
        var sofa = new Thing(0, Kind.Sofa, "sofa", Trait.None, Trait.None, Photo: 1, Left: 300, Right: 600);
        Assert.True((sofa with { Left = 0, Right = 300 - Thing.Gap }).IsLeftOf(sofa));
        Assert.False((sofa with { Left = 0, Right = 301 - Thing.Gap }).IsLeftOf(sofa));
        Assert.False((sofa with { Left = 0, Right = 100, Photo = 2 }).IsLeftOf(sofa));
        Assert.False(sofa.IsLeftOf(sofa with { Left = 0, Right = 100 }));
    }

    [Fact]
    public void AKindIsNeverSureAndUnsureOfTheSameThing() => Assert.All(Kinds.Known, k => Assert.Equal(Trait.None, Kinds.Traits(k) & Kinds.Unsure(k)));

    [Fact]
    public void EverythingAboutTheSampleRoomIsKnown()
    {
        Assert.All(Sample.Things, t => Assert.Equal(Trait.None, t.Unsure));
        Assert.Equal(Enumerable.Range(0, 9), Sample.Things.Select(t => t.Id));
        Assert.Equal(9, Sample.Things.Select(t => t.Kind).Distinct().Count());
    }
}
