using System.Text.Json;
using Ikon.AI.Emergence;
using Planet.Gibs;
using Planet.Voice;

namespace Ikon.App.Planet.Test;

public class CommandInterpreterTest
{
    // The English phrases a room actually uses at a wall are matched in code so they land in the same
    // breath they were spoken. Each of these is a real thing someone says; a regression here is felt
    // as the wall having become sluggish.
    [Theory]
    [InlineData("zoom in", VoiceIntent.ZoomIn, VoiceMagnitude.Normal)]
    [InlineData("zoom in a bit", VoiceIntent.ZoomIn, VoiceMagnitude.Slight)]
    [InlineData("can you get closer", VoiceIntent.ZoomIn, VoiceMagnitude.Normal)]
    [InlineData("closer, a lot closer", VoiceIntent.ZoomIn, VoiceMagnitude.Large)]
    [InlineData("zoom out", VoiceIntent.ZoomOut, VoiceMagnitude.Normal)]
    [InlineData("back out a bit", VoiceIntent.ZoomOut, VoiceMagnitude.Slight)]
    [InlineData("can you show that from a larger view", VoiceIntent.ZoomOut, VoiceMagnitude.Normal)]
    [InlineData("pull back all the way", VoiceIntent.ZoomOut, VoiceMagnitude.Full)]
    [InlineData("give me the bigger picture", VoiceIntent.ZoomOut, VoiceMagnitude.Normal)]
    public void CommonZoomPhrasesNeedNoModel(string said, VoiceIntent intent, VoiceMagnitude magnitude)
    {
        var command = CommandInterpreter.FastPath(said);

        Assert.NotNull(command);
        Assert.Equal(intent, command!.Intent);
        Assert.Equal(magnitude, command.Magnitude);
    }

    [Theory]
    [InlineData("move north", PanDirection.North)]
    [InlineData("pan south a bit", PanDirection.South)]
    [InlineData("go east", PanDirection.East)]
    [InlineData("shift to the west", PanDirection.West)]
    [InlineData("move up", PanDirection.North)]
    public void PanPhrasesResolveADirection(string said, PanDirection direction)
    {
        var command = CommandInterpreter.FastPath(said);

        Assert.NotNull(command);
        Assert.Equal(VoiceIntent.Pan, command!.Intent);
        Assert.Equal(direction, command.Direction);
    }

    // "right" is a direction here, not a magnitude. Reading it as one would turn every rightward pan
    // into a large one and throw the frame off the thing being discussed.
    [Fact]
    public void MovingRightIsANormalSizedPan()
    {
        var command = CommandInterpreter.FastPath("move right");

        Assert.NotNull(command);
        Assert.Equal(PanDirection.East, command!.Direction);
        Assert.Equal(VoiceMagnitude.Normal, command.Magnitude);
    }

    [Theory]
    [InlineData("next", VoiceIntent.NextBriefing)]
    [InlineData("what else", VoiceIntent.NextBriefing)]
    [InlineData("go back", VoiceIntent.PreviousBriefing)]
    [InlineData("hold it there", VoiceIntent.HoldAmbient)]
    [InlineData("stay here", VoiceIntent.HoldAmbient)]
    [InlineData("carry on", VoiceIntent.ResumeAmbient)]
    [InlineData("be quiet", VoiceIntent.Quiet)]
    [InlineData("what are you watching", VoiceIntent.ListWatchlist)]
    public void ControlPhrasesNeedNoModel(string said, VoiceIntent expected)
    {
        Assert.Equal(expected, CommandInterpreter.FastPath(said)?.Intent);
    }

    // Deliberately narrow. A pattern that fires on something it should not costs a wrong camera
    // move, which is worse than the round trip it saved. The fast path is English only; a room
    // speaking anything else goes to the model every time.
    [Theory]
    [InlineData("what's happening in the baltic")]
    [InlineData("show me iceland")]
    [InlineData("go back a week")]
    [InlineData("when is the next artemis mission")]
    [InlineData("zoom in on lisbon")]
    [InlineData("get closer to iceland")]
    [InlineData("do the talks continue tomorrow")]
    [InlineData("the previous eruption in iceland")]
    [InlineData("go back 3 days")]
    [InlineData("how many people were evacuated")]
    [InlineData("zoomaa vähän lähemmäs")]
    [InlineData("siirry pohjoiseen")]
    [InlineData("もっと近くに")]
    [InlineData("東京を見せて")]
    [InlineData("")]
    [InlineData("   ")]
    public void AnythingElseFallsThroughToTheModel(string said)
    {
        Assert.Null(CommandInterpreter.FastPath(said));
    }

    // A Finnish "a little closer" carries its magnitude in the model's answer, and only there. No
    // English pattern runs over the utterance on this route — what was said is the model's to read.
    [Fact]
    public async Task ANonEnglishUtteranceIsInterpretedByTheModel()
    {
        var model = Scripted(new VoiceCommandDraft { Intent = "zoomin", Magnitude = "slight" });

        var command = await CommandInterpreter.InterpretAsync("zoomaa vähän lähemmäs", Context(), CancellationToken.None, model);

        Assert.Equal(VoiceIntent.ZoomIn, command.Intent);
        Assert.Equal(VoiceMagnitude.Slight, command.Magnitude);
    }

    // The model names the place the way the gazetteer does, whatever language it heard, so a
    // Japanese request lands on the gazetteer's framing of Tokyo and is spoken back by that name.
    [Fact]
    public async Task ANonEnglishPlaceRequestResolvesThroughTheGazetteer()
    {
        var model = Scripted(new VoiceCommandDraft { Intent = "gotoplace", Place = "Tokyo", Latitude = 35.6, Longitude = 139.7, SpanKilometres = 40 });

        var command = await CommandInterpreter.InterpretAsync("東京を見せて", Context(), CancellationToken.None, model);

        var expected = Gazetteer.Find("Tokyo")!.Value;

        Assert.Equal(VoiceIntent.GoToPlace, command.Intent);
        Assert.Equal(expected.Latitude, command.Latitude);
        Assert.Equal(expected.SpanKilometres, command.SpanKilometres);
        Assert.Equal("Tokyo", command.Place);
    }

    [Fact]
    public void TheModelIsToldTheGazetteersNames()
    {
        Assert.Contains("- The Baltic", Gazetteer.NamesForPrompt, StringComparison.Ordinal);
        Assert.Contains("- Helsinki", Gazetteer.NamesForPrompt, StringComparison.Ordinal);
    }

    // "So what's happening in Asia?" came back as `none` and the wall did nothing at all — no
    // camera move, no speech, no sign it had heard. Whatever the model decides, a question naming a
    // place the gazetteer knows has to end up somewhere the wall can act on.
    [Fact]
    public void AQuestionNamingAPlaceResolvesToThatPlace()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "gotoplace", Place = "Asia" });

        var expected = Gazetteer.Find("asia")!.Value;

        Assert.Equal(VoiceIntent.GoToPlace, command.Intent);
        Assert.Equal(expected.Latitude, command.Latitude);
        Assert.Equal(expected.SpanKilometres, command.SpanKilometres);
    }

    // Whisper transcribes it with a stray article often enough to matter.
    [Fact]
    public void AStrayArticleDoesNotStopAPlaceResolving()
    {
        Assert.NotNull(Gazetteer.Find("the Asia"));
        Assert.NotNull(Gazetteer.Find("Asia"));
    }

    [Fact]
    public void AnUnrecognisedIntentBecomesNothing()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "do a barrel roll" });

        Assert.Equal(VoiceIntent.None, command.Intent);
    }

    // The gazetteer wins over the model's coordinates: a model asked for the middle of the Baltic
    // answers somewhere off Gotland with a framing of forty kilometres.
    [Fact]
    public void AKnownPlaceOverridesTheModelsCoordinates()
    {
        var command = CommandInterpreter.Validate(
            new VoiceCommandDraft
            {
                Intent = "gotoplace",
                Place = "the baltic",
                Latitude = 57.2,
                Longitude = 18.4,
                SpanKilometres = 40,
            });

        var expected = Gazetteer.Find("the baltic")!.Value;

        Assert.Equal(VoiceIntent.GoToPlace, command.Intent);
        Assert.Equal(expected.Latitude, command.Latitude);
        Assert.Equal(expected.SpanKilometres, command.SpanKilometres);

        // Spoken back as the gazetteer stores it, however the model cased it.
        Assert.Equal("The Baltic", command.Place);
    }

    [Fact]
    public void AnUnknownPlaceKeepsTheModelsCoordinates()
    {
        var command = CommandInterpreter.Validate(
            new VoiceCommandDraft
            {
                Intent = "gotoplace",
                Place = "Mauna Loa",
                Latitude = 19.42,
                Longitude = -155.29,
                SpanKilometres = 90,
            });

        Assert.Equal(19.42, command.Latitude);
        Assert.Equal(90, command.SpanKilometres);
    }

    // Moving the camera to 0,0 in the Gulf of Guinea is the failure this prevents: saying so is the
    // useful outcome.
    [Fact]
    public void AnUnplaceableRequestBecomesAnAnswerRatherThanACameraMove()
    {
        var command = CommandInterpreter.Validate(
            new VoiceCommandDraft { Intent = "gotoplace", Place = "somewhere over there" });

        Assert.Equal(VoiceIntent.Answer, command.Intent);
        Assert.Contains("could not place", command.Reply, StringComparison.Ordinal);
    }

    [Fact]
    public void AKindOfImageryCanNameThePlaceToSeeItOver()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "setlayer", Layer = "night lights", Place = "The Baltic" });

        Assert.Equal(VoiceIntent.SetLayer, command.Intent);
        Assert.InRange(command.Latitude!.Value, 53, 66);
    }

    [Fact]
    public void AKindOfImageryNeedsNoPlace()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "setlayer", Layer = "night lights" });

        Assert.Equal(VoiceIntent.SetLayer, command.Intent);
        Assert.Null(command.Latitude);
    }

    [Fact]
    public void OutOfRangeCoordinatesAreRefused()
    {
        var command = CommandInterpreter.Validate(
            new VoiceCommandDraft { Intent = "gotoplace", Place = "nowhere", Latitude = 500, Longitude = 900 });

        Assert.Equal(VoiceIntent.Answer, command.Intent);
    }

    [Fact]
    public void DaysBackIsOnlyKeptForATimeChange()
    {
        var time = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "settime", DaysBack = 7 });
        var zoom = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "zoomin", DaysBack = 7 });

        Assert.Equal(7, time.DaysBack);
        Assert.Null(zoom.DaysBack);
    }

    [Fact]
    public void NegativeDaysBackIsClampedToNow()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "settime", DaysBack = -4 });

        Assert.Equal(0, command.DaysBack);
    }

    // The model is the only reader of magnitude on its route. Falling back to an English pattern
    // over the utterance would read nothing out of "vähän" and quietly make every non-English zoom
    // a normal one, so an unstated magnitude is simply normal.
    [Fact]
    public void AnUnstatedMagnitudeIsNormal()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "zoomin", Magnitude = "" });

        Assert.Equal(VoiceMagnitude.Normal, command.Magnitude);
    }

    [Fact]
    public void EmptyModelFieldsBecomeNullRatherThanEmptyStrings()
    {
        var command = CommandInterpreter.Validate(new VoiceCommandDraft { Intent = "nextbriefing" });

        Assert.Null(command.Place);
        Assert.Null(command.LayerQuery);
        Assert.Null(command.Reply);
        Assert.Null(command.BriefingQuery);
    }

    private static ModelStream Scripted(VoiceCommandDraft draft)
    {
        return Emerge.Scripted([JsonSerializer.Serialize(draft)]);
    }

    private static VoiceContext Context()
    {
        return new VoiceContext
        {
            Viewport = Viewport.World,
            Layer = GibsCatalog.Default,
            ImageryWhen = "from this morning",
            Watchlist = [],
        };
    }
}
