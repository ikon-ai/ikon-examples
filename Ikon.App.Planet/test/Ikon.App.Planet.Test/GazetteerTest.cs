using Planet.Voice;

namespace Ikon.App.Planet.Test;

public class GazetteerTest
{
    [Fact]
    public void FindsAPlaceInsideASpokenSentence()
    {
        var place = Gazetteer.Find("can you show me the baltic");

        Assert.NotNull(place);
        Assert.Equal("The Baltic", place!.Value.Name);
    }

    // "the baltic sea" must not be answered by "the baltic": the longer name is the more specific
    // one, and picking the shorter would silently reframe the shot.
    [Fact]
    public void PrefersTheLongerMatchingName()
    {
        Assert.Equal("The Baltic Sea", Gazetteer.Find("the baltic sea")!.Value.Name);
        Assert.Equal("The South China Sea", Gazetteer.Find("the south china sea")!.Value.Name);
    }

    [Fact]
    public void IsCaseInsensitive()
    {
        Assert.Equal("Iceland", Gazetteer.Find("ICELAND")!.Value.Name);
    }

    // Matching folds compatibility forms, so a fullwidth spelling — what a Japanese keyboard
    // produces for Latin letters — is the same name. Nothing about English is assumed: the model
    // that names the place is what turns "東京" into "Tokyo", and this only has to recognise it.
    [Theory]
    [InlineData("Ｔｏｋｙｏ", "Tokyo")]
    [InlineData("ｈｅｌｓｉｎｋｉ", "Helsinki")]
    [InlineData("東京、つまり Tokyo", "Tokyo")]
    public void FullwidthAndMixedScriptSpellingsMatch(string query, string expected)
    {
        Assert.Equal(expected, Gazetteer.Find(query)!.Value.Name);
    }

    // A name in another language is the model's to translate, not this table's to guess at.
    [Fact]
    public void ANameInAnotherLanguageIsNotGuessedAt()
    {
        Assert.Null(Gazetteer.Find("Itämeri"));
        Assert.Null(Gazetteer.Find("バルト海"));
    }

    [Fact]
    public void ReturnsNothingForAPlaceItDoesNotHave()
    {
        Assert.Null(Gazetteer.Find("tatooine"));
        Assert.Null(Gazetteer.Find(""));
        Assert.Null(Gazetteer.Find(null));
    }

    [Fact]
    public void EveryEntryIsOnTheEarthAndFramedSensibly()
    {
        foreach (var place in Gazetteer.All)
        {
            Assert.InRange(place.Latitude, -90, 90);
            Assert.InRange(place.Longitude, -180, 180);
            Assert.InRange(place.SpanKilometres, 20, 20000);
        }
    }

    [Fact]
    public void NamesAreUnique()
    {
        var names = Gazetteer.All.Select(p => p.Name).ToArray();

        Assert.Equal(names.Length, names.Distinct().Count());
    }

    // Describing a point by whichever entry is nearest answers "a hurricane in the eastern Pacific"
    // with "Los Angeles", because a city's centre is closer than an ocean's. The place a point is
    // IN is the one worth saying.
    [Fact]
    public void AnOceanPointIsDescribedByTheOceanNotTheNearestCity()
    {
        // Mid-Pacific, thousands of kilometres from any coast. Los Angeles is the nearest entry by
        // centre distance and would be the answer if distance alone decided.
        Assert.Contains("Pacific", Gazetteer.Describe(20.0, -140.0), StringComparison.Ordinal);
    }

    // A point just off a coast belongs to the coast it is off. That is both what a room would say
    // and what finds the coverage — reporting on a hurricane near Baja names Mexico, not an ocean.
    [Fact]
    public void AnOffshorePointIsDescribedByTheLandItIsOff()
    {
        Assert.Equal("Mexico", Gazetteer.Describe(18.0, -110.0));
    }

    // Among the regions that contain a point, the smallest is the most specific true answer.
    [Fact]
    public void ALandPointIsDescribedByTheMostSpecificContainingPlace()
    {
        Assert.Equal("London", Gazetteer.Describe(51.5, -0.13));
        Assert.Equal("Helsinki", Gazetteer.Describe(60.17, 24.94));
    }

    [Fact]
    public void APointInsideNoEntryStillGetsAName()
    {
        var described = Gazetteer.Describe(-54.0, -35.0);

        Assert.False(string.IsNullOrWhiteSpace(described));
    }

    // What is shown or spoken is the name as the table stores it. No casing rule runs over it, so
    // a name that does not follow English title case would still come out as written.
    [Fact]
    public void NamesAreStoredAsTheyAreSpoken()
    {
        Assert.Equal("The Horn of Africa", Gazetteer.Find("the horn of africa")!.Value.Name);
        Assert.Equal("New York", Gazetteer.Find("NEW YORK")!.Value.Name);
        Assert.Equal("Helsinki", Gazetteer.Describe(60.17, 24.94));
    }

    // A city and the country around it must not resolve to the same framing — that is the whole
    // reason coordinates come with a span.
    [Fact]
    public void CitiesAreFramedTighterThanTheirCountries()
    {
        var helsinki = Gazetteer.Find("helsinki")!.Value;
        var finland = Gazetteer.Find("finland")!.Value;

        Assert.True(helsinki.SpanKilometres < finland.SpanKilometres / 4);
    }
}
