using Planet.Fusion;
using Planet.Rooms;
using Planet.Voice;

namespace Planet.Test;

// What one person types or says, and what a model makes of it, on its way to the others in the room.
public class ExchangeTest
{
    private const string Sam = "sam";

    private sealed class Room : Exchange.IRoom
    {
        public Fit Verdict { get; set; } = Fit.Fine;

        // The verdict on an answer that was looked up, when it differs from the one on the words.
        public Fit? AnswerVerdict { get; set; }

        public LookupResult? Found { get; set; }

        public bool IsLookUpUsedUp { get; set; }

        public bool IsForgotten { get; set; }

        // Somebody presses "Forget what was said here" while the question is being looked up.
        public bool IsForgottenWhileLookingUp { get; set; }

        public List<string> Checked { get; } = [];

        public List<(string UserId, string Words, string Note)> ToAsker { get; } = [];

        public List<string> ToRoom { get; } = [];

        public List<VoiceCommand> Acted { get; } = [];

        public List<string> Said { get; } = [];

        public List<LookupResult> Answered { get; } = [];

        // Everything any page other than the asker's could show or play.
        public IEnumerable<string> SeenByOthers => ToRoom.Concat(Said).Concat(Answered.Select(a => a.Answer));

        public void ShowToAsker(string userId, string words, string note)
        {
            ToAsker.Add((userId, words, note));
        }

        public void ShowToRoom(string userId, string words)
        {
            ToRoom.Add(words);
        }

        public Task<Fit> CheckAsync(string words)
        {
            Checked.Add(words);

            return Task.FromResult(Checked.Count > 1 && AnswerVerdict is { } verdict ? verdict : Verdict);
        }

        public Task ActAsync(string userId, VoiceCommand command)
        {
            Acted.Add(command);
            return Task.CompletedTask;
        }

        public Task<LookupResult?> LookUpAsync(string userId, string question)
        {
            IsForgotten |= IsForgottenWhileLookingUp;

            if (IsLookUpUsedUp)
            {
                throw new UsedUpException("enough looked up");
            }

            return Task.FromResult(Found);
        }

        public Task AnswerAsync(string userId, string question, LookupResult found)
        {
            Answered.Add(found);
            return Task.CompletedTask;
        }

        public Task SayAsync(string userId, string line)
        {
            Said.Add(line);
            return Task.CompletedTask;
        }
    }

    private static Func<Task<VoiceCommand>> Read(VoiceCommand command)
    {
        return () => Task.FromResult(command);
    }

    private static VoiceCommand GoTo(string place)
    {
        return new VoiceCommand { Intent = VoiceIntent.GoToPlace, Place = place, Latitude = 10, Longitude = 10 };
    }

    private static VoiceCommand Question(string question)
    {
        return new VoiceCommand { Intent = VoiceIntent.Research, Reply = question };
    }

    [Fact]
    public async Task ThePersonSeesTheirOwnWordsBeforeAnythingIsChecked()
    {
        var room = new Room();
        var seenFirst = new List<string>();

        await new Exchange(room).RunAsync(Sam, "show me Atlantis", () =>
        {
            seenFirst.AddRange(room.ToAsker.Select(a => a.Words));
            Assert.Empty(room.Checked);
            return Task.FromResult(GoTo("Atlantis"));
        });

        Assert.Equal(["show me Atlantis"], seenFirst);
    }

    [Fact]
    public async Task WordsThatPassReachTheRoomAndAreActedOn()
    {
        var room = new Room();

        Assert.True(await new Exchange(room).RunAsync(Sam, "show me Atlantis", Read(GoTo("Atlantis"))));

        Assert.Equal(["show me Atlantis"], room.ToRoom);
        Assert.Single(room.Acted);
    }

    [Theory]
    [InlineData(Fit.Refused, Exchange.RefusedLine)]
    [InlineData(Fit.NotChecked, Exchange.NotCheckedLine)]
    public async Task WordsThatFailTheCheckOrCouldNotBeCheckedStayWithTheirAuthor(Fit verdict, string note)
    {
        var room = new Room { Verdict = verdict };

        Assert.False(await new Exchange(room).RunAsync(Sam, "go to a slur", Read(GoTo("a slur"))));

        Assert.Empty(room.SeenByOthers);
        Assert.Empty(room.Acted);
        Assert.Equal((Sam, "go to a slur", note), room.ToAsker[^1]);
    }

    // An open microphone hears the room. Talk that was not meant for the app is never put on
    // anybody else's page, and costs no check.
    [Fact]
    public async Task OverheardTalkStaysWithWhoeversMicrophoneItWas()
    {
        var room = new Room();

        Assert.False(await new Exchange(room).RunAsync(Sam, "did you call your mother back", Read(VoiceCommand.Nothing)));

        Assert.Empty(room.SeenByOthers);
        Assert.Empty(room.Acted);
        Assert.Empty(room.Checked);
        Assert.Equal((Sam, "did you call your mother back", Exchange.NotAnInstruction), room.ToAsker[^1]);
    }

    [Fact]
    public async Task APersonWhoUsedUpTheDayIsToldSoAndNothingElseHappens()
    {
        var room = new Room();

        Assert.False(await new Exchange(room).RunAsync(Sam, "show me Atlantis", () => throw new UsedUpException("that is all for today")));

        Assert.Empty(room.SeenByOthers);
        Assert.Empty(room.Acted);
        Assert.Empty(room.Checked);
        Assert.Equal((Sam, "show me Atlantis", "that is all for today"), room.ToAsker[^1]);
    }

    // "closer" moves the camera in the same breath: the app's own words need no check.
    [Theory]
    [InlineData("closer")]
    [InlineData("Zoom out a bit, please")]
    [InlineData("next story")]
    [InlineData("Show me the Baltic")]
    public void TheAppsOwnSentencesNeedNoCheck(string words)
    {
        Assert.True(Exchange.IsOwnPhrase(words));
    }

    // A command matched in code can sit inside a sentence that says anything else as well.
    [Theory]
    [InlineData("closer, you idiot")]
    [InlineData("zoom out and tell Kim she is a liar")]
    [InlineData("show me the war")]
    public void ASentenceWithOtherWordsInItIsChecked(string words)
    {
        Assert.False(Exchange.IsOwnPhrase(words));
    }

    [Fact]
    public async Task ACommandWithOtherWordsAroundItIsCheckedBeforeTheRoomSeesIt()
    {
        var room = new Room { Verdict = Fit.Refused };
        var fast = CommandInterpreter.FastPath("closer, you idiot");

        Assert.NotNull(fast);
        Assert.False(await new Exchange(room).RunAsync(Sam, "closer, you idiot", Read(fast)));

        Assert.Empty(room.SeenByOthers);
        Assert.Empty(room.Acted);
    }

    // The model can answer with words the person never used: a place it made of them, a subject, a
    // sentence of its own. Those are shown and spoken too, so they are checked with the words.
    [Fact]
    public void WhatTheModelMadeOfTheWordsIsCheckedWithThem()
    {
        var command = new VoiceCommand
        {
            Intent = VoiceIntent.Answer,
            Place = "Gotham",
            Topic = "the strike",
            BriefingQuery = "harbour fire",
            Reply = "That is the Baltic at night",
        };

        var toCheck = Exchange.ToCheck("what is that", command);

        Assert.All(new[] { "what is that", "Gotham", "the strike", "harbour fire", "That is the Baltic at night" }, part => Assert.Contains(part, toCheck, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AQuestionIsLookedUpAndItsAnswerCheckedBeforeItIsShown()
    {
        var found = new LookupResult("The launch is on Tuesday.", ["nasa.gov"], "Florida", 28.5, -80.6, 40);
        var room = new Room { Found = found };

        Assert.True(await new Exchange(room).RunAsync(Sam, "when is the launch", Read(Question("next Artemis launch date"))));

        Assert.Equal([found], room.Answered);
        Assert.Contains(room.Checked, c => c.Contains("The launch is on Tuesday."));
    }

    // The answer is written from pages strangers made. One that fails the check is neither shown nor read aloud.
    [Theory]
    [InlineData(Fit.Refused)]
    [InlineData(Fit.NotChecked)]
    public async Task AnAnswerThatFailsTheCheckIsNotShown(Fit verdict)
    {
        var room = new Room { Found = new LookupResult("Words from a planted page.", ["planted.example"], null, null, null, null), AnswerVerdict = verdict };

        await new Exchange(room).RunAsync(Sam, "what happened", Read(Question("what happened today")));

        Assert.Empty(room.Answered);
        Assert.Equal([Exchange.AnswerNotCheckedLine], room.Said);
        Assert.DoesNotContain(room.SeenByOthers, line => line.Contains("planted"));
    }

    [Fact]
    public async Task ALookupThatFailedIsSaidSoAndNothingIsMadeUp()
    {
        var room = new Room { Found = null };

        await new Exchange(room).RunAsync(Sam, "what happened", Read(Question("what happened today")));

        Assert.Empty(room.Answered);
        Assert.Equal([Exchange.LookupFailedLine], room.Said);
    }

    [Fact]
    public async Task APersonWhoHasLookedUpEnoughIsToldSo()
    {
        var room = new Room { IsLookUpUsedUp = true };

        await new Exchange(room).RunAsync(Sam, "what happened", Read(Question("what happened today")));

        Assert.Empty(room.Answered);
        Assert.Empty(room.Said);
        Assert.Equal("enough looked up", room.ToAsker[^1].Note);
    }

    // "Forget what was said here" was pressed while the answer was being looked up. The answer would
    // put the question back on screen and be read aloud.
    [Fact]
    public async Task AnAnswerThatArrivesAfterForgettingIsNotShownOrSaid()
    {
        var room = new Room
        {
            Found = new LookupResult("The launch is on Tuesday.", ["nasa.gov"], "Florida", 28.5, -80.6, 40),
            IsForgottenWhileLookingUp = true,
        };

        Assert.False(await new Exchange(room).RunAsync(Sam, "when is the launch", Read(Question("when is the next launch"))));

        Assert.Empty(room.Answered);
        Assert.Empty(room.Said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALookupThatFailsAfterForgettingPutsNothingBack(bool isUsedUp)
    {
        var room = new Room { IsLookUpUsedUp = isUsedUp, IsForgottenWhileLookingUp = true };
        var shownBefore = 0;

        await new Exchange(room).RunAsync(Sam, "when is the launch", () =>
        {
            shownBefore = room.ToAsker.Count;
            return Task.FromResult(Question("when is the next launch"));
        });

        Assert.Empty(room.Said);
        Assert.Equal(shownBefore, room.ToAsker.Count);
    }

    // Pressed while a model was still reading the sentence: the room never sees it, and nothing moves.
    [Fact]
    public async Task ARequestReadAfterForgettingDoesNothing()
    {
        var room = new Room();

        Assert.False(await new Exchange(room).RunAsync(Sam, "show me Atlantis", () =>
        {
            room.IsForgotten = true;
            return Task.FromResult(GoTo("Atlantis"));
        }));

        Assert.Empty(room.Checked);
        Assert.Empty(room.SeenByOthers);
        Assert.Empty(room.Acted);
        Assert.Single(room.ToAsker);
    }
}
