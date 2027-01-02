using static Rooms;

/// <summary>Who holds which half, whose turn it is, what each half is shown, and what is left when a conversation ends.</summary>
public class RulesTest
{
    [Fact]
    public void Arrive_TheFirstPhoneGetsBothHalves_AndTheNextOneNothing()
    {
        var room = Rules.Arrive(OnePhone, Kim);

        Assert.True(room.Holds(Sam, Side.Near) && room.Holds(Sam, Side.Far));
        Assert.False(room.IsHere(Kim));
    }

    [Fact]
    public void Answer_LetIn_GivesTheAskingPhoneTheFarHalfOnly()
    {
        Assert.True(TwoPhones.Holds(Kim, Side.Far));
        Assert.True(TwoPhones.Holds(Sam, Side.Near));
        Assert.False(TwoPhones.Holds(Kim, Side.Near));
        Assert.Null(TwoPhones.Asking);
    }

    [Fact]
    public void Answer_No_LeavesThePhoneOutside()
    {
        var room = Rules.Answer(Rules.Ask(OnePhone, Kim), Sam, Kim, isLetIn: false);

        Assert.False(room.IsHere(Kim));
        Assert.Null(room.Asking);
    }

    // The dialog was drawn for Kim. If Kim has left and a stranger asks before the press arrives, the stranger is not let in by it
    [Fact]
    public void Answer_AboutSomebodyWhoAsksNoLonger_LetsNobodyIn()
    {
        var room = Rules.Ask(Rules.Leave(Rules.Ask(OnePhone, Kim), Kim), "eve");

        var answered = Rules.Answer(room, Sam, Kim, isLetIn: true);

        Assert.False(answered.IsOnTwoPhones);
        Assert.Equal("eve", answered.Asking);
    }

    [Fact]
    public void Answer_FromAPhoneOutside_LetsNobodyIn() =>
        Assert.False(Rules.Answer(Rules.Ask(OnePhone, Kim), Kim, Kim, isLetIn: true).IsHere(Kim));

    [Fact]
    public void WhyNotAsk_AThirdPhone_IsToldTheConversationIsFull()
    {
        Assert.Equal("full", Rules.WhyNotAsk(TwoPhones, "eve"));
        Assert.Equal("otherAsks", Rules.WhyNotAsk(Rules.Ask(OnePhone, Kim), "eve"));
        Assert.Equal(Kim, Rules.Ask(Rules.Ask(OnePhone, Kim), "eve").Asking);
        Assert.Null(Rules.WhyNotAsk(OnePhone, Kim));
    }

    [Fact]
    public void ShownTo_TheOtherHalf_ReadsOnlyWhatWasDelivered_InItsOwnLanguage()
    {
        var room = OnePhone.Delivered(Side.Near, "Good morning", "Buenos días");
        room = Rules.Say(room, room.Talk, Sam, Side.Near, "Not sure of this", isSure: false).Room;
        room = Rules.Say(room, room.Talk, Sam, Side.Near, "On its way", isSure: true).Room;

        var far = Rules.ShownTo(room, Side.Far);
        var near = Rules.ShownTo(room, Side.Near);

        var only = Assert.Single(far);
        Assert.Equal(("Buenos días", "es", false), (only.Text, only.Language, only.IsMine));
        Assert.Equal(["Good morning", "Not sure of this", "On its way"], near.Select(l => l.Text));
        Assert.All(near, l => Assert.True(l.IsMine));
    }

    // The first phone is asked whether the second may read "what is said here from now on"
    [Fact]
    public void ShownTo_APhoneThatWasLetIn_SeesNothingFromBeforeItJoined()
    {
        var before = OnePhone.Delivered(Side.Near, "Before", "Antes").Delivered(Side.Far, "Antes también", "Before too");
        var room = Rules.Answer(Rules.Ask(before, Kim), Sam, Kim, isLetIn: true).Delivered(Side.Near, "After", "Después");

        Assert.Equal(["Después"], Rules.ShownTo(room, Side.Far).Select(l => l.Text));
        Assert.Equal(["Before", "Before too", "After"], Rules.ShownTo(room, Side.Near).Select(l => l.Text));

        // Not when the first phone leaves and the second holds both halves, either
        var alone = Rules.Leave(room, Sam);
        Assert.Equal(["Después"], Rules.ShownTo(alone, Side.Near).Select(l => l.Text));
        Assert.Equal(["After"], Rules.ShownTo(alone, Side.Far).Select(l => l.Text));
        Assert.Single(alone.Lines);

        // The first phone has all of it again when the second leaves
        Assert.Equal(3, Rules.ShownTo(Rules.Leave(room, Kim), Side.Near).Count);
    }

    // The far half of the first phone said something that was not passed on, and then that half went to a second phone
    [Fact]
    public void ShownTo_ALineNotPassedOnBeforeTheSecondPhoneJoined_StaysWithTheFirstPhone()
    {
        var (said, line) = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Far, "Hola", isSure: true);
        var room = Rules.Stop(Rules.Answer(Rules.Ask(said, Kim), Sam, Kim, isLetIn: true), said.Talk, line!.Number, "refused");

        Assert.Empty(Rules.ShownTo(room, Side.Far));
        var mine = Assert.Single(Rules.ShownTo(room, Side.Near));
        Assert.Equal((true, "Hola", "refused"), (mine.IsMine, mine.Text, mine.Why));
        Assert.Single(Rules.TakeBack(room, Kim, line.Number).Lines);
        Assert.Empty(Rules.TakeBack(room, Sam, line.Number).Lines);
    }

    [Fact]
    public void ShownTo_AStoppedLine_StaysWithItsSpeaker()
    {
        var (room, line) = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "Hello", isSure: true);
        room = Rules.Stop(room, room.Talk, line!.Number, "refused");

        Assert.Empty(Rules.ShownTo(room, Side.Far));
        Assert.Equal("refused", Assert.Single(Rules.ShownTo(room, Side.Near)).Why);
    }

    [Fact]
    public void Begin_WhileTheOtherHalfTalks_IsRefused()
    {
        var room = Rules.Begin(OnePhone, Sam, Side.Near);

        Assert.Equal("otherTalks", Rules.WhyNotTalk(room, Sam, Side.Far));
        Assert.Equal(Side.Near, Rules.Begin(room, Sam, Side.Far).Talking);
        Assert.Null(Rules.WhyNotTalk(Rules.Rest(room, Side.Near), Sam, Side.Far));
    }

    [Fact]
    public void Begin_OnTwoPhones_OnlyTheHoldersOwnHalf()
    {
        Assert.Equal("notYours", Rules.WhyNotTalk(TwoPhones, Kim, Side.Near));
        Assert.Null(Rules.Begin(TwoPhones, Kim, Side.Near).Talking);
        Assert.Equal(Side.Far, Rules.Begin(TwoPhones, Kim, Side.Far).Talking);
    }

    [Fact]
    public void Begin_TakesTheSampleAway()
    {
        Assert.True(OnePhone.IsSample);
        Assert.False(Rules.Begin(OnePhone, Sam, Side.Near).IsSample);
    }

    [Fact]
    public void Say_KeepsTheLanguagesOfTheMoment_WhenAHalfChangesItsLanguageLater()
    {
        var room = OnePhone.Delivered(Side.Near, "Good morning", "Buenos días");
        room = Rules.Speak(room, Sam, Side.Far, "fi");
        var (_, later) = Rules.Say(room, room.Talk, Sam, Side.Near, "Hello", isSure: true);

        Assert.Equal(("en", "es"), (room.Lines[0].From, room.Lines[0].To));
        Assert.Equal(("en", "fi"), (later!.From, later.To));
    }

    [Fact]
    public void Say_IsCutToTheLongestLine_AndNothingIsNotALine()
    {
        var (_, line) = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, new string('a', Rules.LongestLine + 50), isSure: true);

        Assert.Equal(Rules.LongestLine, line!.Original.Length);
        Assert.Null(Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "  \n ", isSure: true).Said);
    }

    // A press that was still being recognized when the conversation ended
    [Fact]
    public void Say_FromAnEarlierConversation_IsNotAdded()
    {
        var next = Rules.StartOver(OnePhone);

        Assert.Null(Rules.Say(next, OnePhone.Talk, Sam, Side.Near, "Hello", isSure: true).Said);
        Assert.Empty(Rules.Say(next, OnePhone.Talk, Sam, Side.Near, "Hello", isSure: true).Room.Lines);
    }

    [Fact]
    public void Say_IntoAHalfOnTheOtherPhone_IsNotAdded() =>
        Assert.Null(Rules.Say(TwoPhones, TwoPhones.Talk, Kim, Side.Near, "Hello", isSure: true).Said);

    // A translation that comes back after "Don't keep" must not put words into the next conversation
    [Fact]
    public void Deliver_ForAnEarlierConversationOrALineThatIsGone_ChangesNothing()
    {
        var (room, line) = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "Hello", isSure: true);
        var next = Rules.Say(Rules.StartOver(room), room.Talk + 1, Sam, Side.Near, "Another", isSure: true).Room;

        Assert.Null(Rules.Deliver(next, room.Talk, line!.Number, "Hola").Delivered);
        Assert.Null(Rules.Deliver(Rules.TakeBack(Rules.Stop(room, room.Talk, line.Number, "failed"), Sam, line.Number), room.Talk, line.Number, "Hola").Delivered);
        Assert.Equal("Hola", Rules.Deliver(room, room.Talk, line.Number, "Hola").Delivered!.Translation);
    }

    [Fact]
    public void Deliver_AnUnsureLine_WaitsForItsSpeaker()
    {
        var (room, line) = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "Hello", isSure: false);

        Assert.Null(Rules.Deliver(room, room.Talk, line!.Number, "Hola").Delivered);

        var (confirmed, now) = Rules.Confirm(room, Sam, line.Number);
        Assert.Equal(LineState.Translating, now!.State);
        Assert.NotNull(Rules.Deliver(confirmed, confirmed.Talk, line.Number, "Hola").Delivered);
    }

    [Fact]
    public void Confirm_AndTakeBack_AreForTheSpeakersPhoneOnly()
    {
        var (room, line) = Rules.Say(TwoPhones, TwoPhones.Talk, Sam, Side.Near, "Hello", isSure: false);

        Assert.Null(Rules.Confirm(room, Kim, line!.Number).Confirmed);
        Assert.Single(Rules.TakeBack(room, Kim, line.Number).Lines);
        Assert.Empty(Rules.TakeBack(room, Sam, line.Number).Lines);
    }

    [Fact]
    public void TakeBack_WhatTheOtherHalfHasRead_Stays()
    {
        var room = OnePhone.Delivered(Side.Near, "Hello", "Hola");

        Assert.Single(Rules.TakeBack(room, Sam, room.Lines[0].Number).Lines);
    }

    [Fact]
    public void Context_HasOnlyDeliveredLines_AndStaysShort()
    {
        var room = OnePhone.Delivered(Side.Near, "First", "Primero").Delivered(Side.Far, "Segundo", "Second");
        room = Rules.Say(room, room.Talk, Sam, Side.Near, "Doubted", isSure: false).Room;

        Assert.Equal("A: First\nB: Segundo", Rules.Context(room, int.MaxValue));
        Assert.Equal("A: First", Rules.Context(room, room.Lines[1].Number));

        for (var i = 0; i < 20; i++)
        {
            room = room.Delivered(Side.Near, new string('x', 100), "y");
        }

        Assert.InRange(Rules.Context(room, int.MaxValue).Length, 1, Rules.MostContext);
    }

    [Fact]
    public void End_WithNothingDelivered_StartsOverAtOnce()
    {
        var room = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "Doubted", isSure: false).Room;
        var ended = Rules.End(room, Sam);

        Assert.Null(ended.Ending);
        Assert.Empty(ended.Lines);
        Assert.Equal(room.Talk + 1, ended.Talk);
    }

    [Fact]
    public void Vote_OneNo_DeletesEverythingAtOnce()
    {
        var room = Rules.End(TwoPhones.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var voted = Rules.Vote(Rules.Vote(room, Sam, Side.Near, isKept: true), Kim, Side.Far, isKept: false);

        Assert.Empty(voted.Lines);
        Assert.Null(voted.Ending);
        Assert.Equal(room.Talk + 1, voted.Talk);
    }

    [Fact]
    public void Vote_BothYes_IsAgreed_AndOneYesIsNot()
    {
        var room = Rules.End(TwoPhones.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var one = Rules.Vote(room, Sam, Side.Near, isKept: true);

        Assert.False(one.Ending!.IsAgreed);
        Assert.True(Rules.Vote(one, Kim, Side.Far, isKept: true).Ending!.IsAgreed);
    }

    // On two phones nobody can answer for the other
    [Fact]
    public void Vote_ForTheHalfOnTheOtherPhone_DoesNotCount()
    {
        var room = Rules.End(TwoPhones.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var voted = Rules.Vote(Rules.Vote(room, Sam, Side.Near, isKept: true), Sam, Side.Far, isKept: true);

        Assert.False(voted.Ending!.IsAgreed);
    }

    // The phone that stays holds both halves then, and would answer "Keep" for the one that left
    [Theory]
    [InlineData(Sam)]
    [InlineData(Kim)]
    public void Leave_BeforeBothAnsweredTheEnding_KeepsNothing(string leaves)
    {
        var room = Rules.End(TwoPhones.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var left = Rules.Leave(Rules.Vote(room, Sam, Side.Near, isKept: true), leaves);

        Assert.Null(left.Ending);
        Assert.Empty(left.Lines);
        Assert.Equal(room.Talk + 1, left.Talk);
        Assert.False(Rules.Save(left, room.Talk).IsMine);
    }

    [Fact]
    public void Leave_AfterBothSaidKeep_DoesNotUndoIt()
    {
        var room = Rules.End(TwoPhones.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var agreed = Rules.Vote(Rules.Vote(room, Sam, Side.Near, isKept: true), Kim, Side.Far, isKept: true);

        Assert.True(Rules.Leave(agreed, Kim).Ending!.IsAgreed);
        Assert.Single(Rules.Leave(agreed, Kim).Lines);
    }

    [Fact]
    public void Save_IsStartedOnce_AndCanBeTriedAgainAfterAFailure()
    {
        var room = Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam);
        room = Rules.Vote(Rules.Vote(room, Sam, Side.Near, isKept: true), Sam, Side.Far, isKept: true);

        var (saving, isMine) = Rules.Save(room, room.Talk);
        Assert.True(isMine);
        Assert.False(Rules.Save(saving, room.Talk).IsMine);

        var failed = Rules.Saved(saving, room.Talk, isKept: false);
        Assert.True(failed.Ending!.IsFailed);
        Assert.True(Rules.Save(failed, room.Talk).IsMine);

        var kept = Rules.Saved(saving, room.Talk, isKept: true);
        Assert.True(kept.Ending!.IsKept);
        Assert.False(Rules.Save(kept, room.Talk).IsMine);
    }

    [Fact]
    public void Save_BeforeBothSaidYes_IsNotStarted()
    {
        var room = Rules.Vote(Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam), Sam, Side.Near, isKept: true);

        Assert.False(Rules.Save(room, room.Talk).IsMine);
    }

    // The timer of an ending that was answered long ago must not end the conversation after it
    [Fact]
    public void GiveUp_OfAnEarlierEnding_DoesNothingToALaterOne()
    {
        var first = Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam);
        var second = Rules.End(Rules.StartOver(first).Delivered(Side.Near, "Again", "Otra vez"), Sam);

        Assert.Single(Rules.GiveUp(second, first.Talk, first.Ending!.Number).Lines);
        Assert.Empty(Rules.GiveUp(second, second.Talk, second.Ending!.Number).Lines);
    }

    // A deletion ends an ending without starting a new conversation, so the next ending has the same conversation number
    [Fact]
    public void GiveUp_OfAnEndingThatADeletionCancelled_DoesNothingToTheNextOne()
    {
        var room = TwoPhones.Delivered(Side.Near, "Hello", "Hola").Delivered(Side.Far, "Gracias", "Thanks");
        var first = Rules.End(room, Sam);
        var second = Rules.End(Rules.Forget(first, Kim), Sam);

        Assert.Equal(first.Talk, second.Talk);
        Assert.NotNull(Rules.GiveUp(second, first.Talk, first.Ending!.Number).Ending);
        Assert.Null(Rules.GiveUp(second, second.Talk, second.Ending!.Number).Ending);
    }

    // Its speaker would never learn what became of it
    [Fact]
    public void End_WhileALineIsOnItsWay_Waits()
    {
        var room = Rules.Say(OnePhone, OnePhone.Talk, Sam, Side.Near, "On its way", isSure: true).Room;

        Assert.False(Rules.CanEnd(room));
        Assert.Single(Rules.End(room, Sam).Lines);
        Assert.Null(Rules.End(room.Delivered(Side.Far, "Hola", "Hello"), Sam).Ending);
        Assert.True(Rules.CanEnd(Rules.Stop(room, room.Talk, 1, "refused")));
        Assert.False(Rules.CanEnd(OnePhone));
    }

    [Fact]
    public void GiveUp_WhileSavingOrAfterKeeping_DoesNotDeleteWhatWasAgreed()
    {
        var room = Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam);
        room = Rules.Vote(Rules.Vote(room, Sam, Side.Near, isKept: true), Sam, Side.Far, isKept: true);
        var saving = Rules.Save(room, room.Talk).Room;

        Assert.Single(Rules.GiveUp(saving, room.Talk, room.Ending!.Number).Lines);
        Assert.Single(Rules.GiveUp(Rules.Saved(saving, room.Talk, isKept: true), room.Talk, room.Ending!.Number).Lines);
    }

    [Fact]
    public void Leave_TheSecondPhone_GivesItsHalfBack()
    {
        var room = Rules.Leave(TwoPhones.Delivered(Side.Far, "Hola", "Hello"), Kim);

        Assert.True(room.Holds(Sam, Side.Near) && room.Holds(Sam, Side.Far));
        Assert.Single(room.Lines);
    }

    // The phone that stays gets both halves, and was never shown what the other half said that was doubted, refused or still on its way
    [Theory]
    [InlineData(Sam, Side.Near)]
    [InlineData(Kim, Side.Far)]
    public void Leave_TakesWhatThatPhoneSaidAndNeverPassedOn(string leaves, Side side)
    {
        var room = TwoPhones.Delivered(side, "Delivered", "Entregado");
        room = Rules.Say(room, room.Talk, leaves, side, "Doubted", isSure: false).Room;
        var (said, refused) = Rules.Say(room, room.Talk, leaves, side, "Refused", isSure: true);
        room = Rules.Say(Rules.Stop(said, said.Talk, refused!.Number, "refused"), said.Talk, leaves, side, "On its way", isSure: true).Room;
        room = Rules.Say(room, room.Talk, leaves == Sam ? Kim : Sam, Rules.Other(side), "Mine, doubted", isSure: false).Room;

        var left = Rules.Leave(room, leaves);

        Assert.Equal(["Delivered", "Mine, doubted"], left.Lines.Select(l => l.Original));
    }

    [Fact]
    public void Leave_TheFirstPhone_MakesTheOtherOneTheNearHalf_WithItsOwnLanguageAndLines()
    {
        var room = Rules.Leave(TwoPhones.Delivered(Side.Far, "Hola", "Hello"), Sam);

        Assert.True(room.Holds(Kim, Side.Near) && room.Holds(Kim, Side.Far));
        Assert.Equal("es", room.Languages[Side.Near]);
        Assert.Equal(Side.Near, room.Lines[0].Side);
        Assert.Equal("Hola", Assert.Single(Rules.ShownTo(room, Side.Near)).Text);
    }

    // Whoever opens the same code next must find nothing of the people before
    [Fact]
    public void Leave_TheLastPhone_LeavesNothingForTheNextVisitor()
    {
        var room = Rules.Speak(OnePhone, Sam, Side.Far, "fi").Delivered(Side.Near, "Hello", "Hei");
        var left = Rules.Leave(Rules.Ask(room, Kim), Sam);

        Assert.Empty(left.Lines);
        Assert.Empty(left.Holders);
        Assert.Equal("es", left.Languages[Side.Far]);
        Assert.True(left.Talk > room.Talk);

        // A translation still under way for the people who left finds no conversation to land in
        var next = Rules.Arrive(left, "eve");
        Assert.Null(Rules.Deliver(next, room.Talk, 1, "x").Delivered);
        Assert.Null(Rules.Say(next, room.Talk, Sam, Side.Near, "late", isSure: true).Said);
    }

    [Fact]
    public void Forget_TakesWhatWasSaidIntoThatPhone_AndLeavesTheRest()
    {
        var room = TwoPhones.Delivered(Side.Near, "Hello", "Hola").Delivered(Side.Far, "Gracias", "Thanks");
        var forgotten = Rules.Forget(Rules.End(room, Sam), Sam);

        Assert.Equal("Gracias", Assert.Single(forgotten.Lines).Original);
        Assert.False(forgotten.IsHere(Sam));
        Assert.Null(forgotten.Ending);
    }

    // Kim left, and deletes their data from another conversation. What Kim said here is still on Sam's phone
    [Fact]
    public void Forget_SomebodyWhoLeftEarlier_TakesTheirWordsToo()
    {
        var room = Rules.Leave(TwoPhones.Delivered(Side.Near, "Hello", "Hola").Delivered(Side.Far, "Gracias", "Thanks"), Kim);
        Assert.Equal(2, room.Lines.Count);

        var forgotten = Rules.Forget(Rules.End(room, Sam), Kim);

        Assert.Equal("Hello", Assert.Single(forgotten.Lines).Original);
        Assert.True(forgotten.IsHere(Sam));
        Assert.Null(forgotten.Ending);
        Assert.Same(room, Rules.Forget(room, "eve"));
    }

    // Each question puts a dialog over the conversation
    [Fact]
    public void Ask_AfterBeingToldNoTwice_IsRefused()
    {
        var once = Rules.Answer(Rules.Ask(OnePhone, Kim), Sam, Kim, isLetIn: false);
        Assert.Null(Rules.WhyNotAsk(once, Kim));

        var twice = Rules.Answer(Rules.Ask(once, Kim), Sam, Kim, isLetIn: false);
        Assert.Equal("notLetIn", Rules.WhyNotAsk(twice, Kim));
        Assert.Null(Rules.Ask(twice, Kim).Asking);
        Assert.Null(Rules.WhyNotAsk(twice, "eve"));

        // The next people to open the code start afresh
        Assert.Null(Rules.WhyNotAsk(Rules.Arrive(Rules.Leave(twice, Sam), "eve"), Kim));
    }

    [Fact]
    public void IsCut_OnlyWhenTheEndWouldBeLost()
    {
        Assert.False(Rules.IsCut(new string('a', Rules.LongestLine)));
        Assert.False(Rules.IsCut(new string('a', Rules.LongestLine) + "   "));
        Assert.True(Rules.IsCut(new string('a', Rules.LongestLine) + " but never with alcohol"));
    }

    [Fact]
    public void Speak_DuringAnEnding_OrByAPhoneWithoutThatHalf_ChangesNothing()
    {
        Assert.Equal("es", Rules.Speak(TwoPhones, Sam, Side.Far, "fi").Languages[Side.Far]);
        Assert.Equal("fi", Rules.Speak(TwoPhones, Kim, Side.Far, "fi").Languages[Side.Far]);

        var ending = Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam);
        Assert.Equal("es", Rules.Speak(ending, Sam, Side.Far, "fi").Languages[Side.Far]);
    }

    [Fact]
    public void WhyNotTalk_AfterTheEnd_AndWhenTheConversationIsFull()
    {
        var ending = Rules.End(OnePhone.Delivered(Side.Near, "Hello", "Hola"), Sam);
        Assert.Equal("ended", Rules.WhyNotTalk(ending, Sam, Side.Near));

        var room = OnePhone;

        for (var i = 0; i < Rules.MostLines; i++)
        {
            room = Rules.Say(room, room.Talk, Sam, Side.Near, "x", isSure: true).Room;
        }

        Assert.Equal("long", Rules.WhyNotTalk(room, Sam, Side.Near));
        Assert.Null(Rules.Say(room, room.Talk, Sam, Side.Near, "one more", isSure: true).Said);
    }
}
