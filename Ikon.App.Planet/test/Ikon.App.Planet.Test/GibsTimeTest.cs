using System.Globalization;
using Planet.Gibs;

namespace Ikon.App.Planet.Test;

public class GibsTimeTest
{
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 18, 47, 30, TimeSpan.Zero);

    private static GibsLayer Layer(string id) => GibsCatalog.ById(id)!;

    [Fact]
    public void DailyLayersTakeTheUtcDate()
    {
        var frame = GibsTime.At(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), Now, Now);

        Assert.Equal("2026-09-06", frame.TimeSegment);
    }

    [Fact]
    public void TenMinuteLayersRoundDownToTheirGrid()
    {
        var frame = GibsTime.At(Layer("GOES-East_ABI_GeoColor"), Now, Now);

        Assert.Equal("2026-09-06T18:40:00Z", frame.TimeSegment);
    }

    [Fact]
    public void ThirtyMinuteLayersRoundDownToTheirGrid()
    {
        var frame = GibsTime.At(Layer("IMERG_Precipitation_Rate_30min"), Now, Now);

        Assert.Equal("2026-09-06T18:30:00Z", frame.TimeSegment);
    }

    [Fact]
    public void StaticLayersCarryNoTimeAtAll()
    {
        var frame = GibsTime.At(Layer("Reference_Labels"), Now, Now);

        Assert.Equal("", frame.TimeSegment);
        Assert.DoesNotContain("2026", GibsTime.TileUrlTemplate(frame), StringComparison.Ordinal);
    }

    // A day still being filled in, or still being processed after midnight, is a planet with a hole in it.
    [Theory]
    [InlineData("2026-12-23T00:10:00Z", "2026-12-21")]
    [InlineData("2026-12-23T07:59:00Z", "2026-12-21")]
    [InlineData("2026-12-23T08:00:00Z", "2026-12-22")]
    [InlineData("2026-12-23T23:50:00Z", "2026-12-22")]
    public void OnlyAFinishedDayIsTheNewest(string now, string expected)
    {
        var newest = GibsTime.NewestWholeDay(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));

        Assert.Equal(expected, newest.ToString("yyyy'-'MM'-'dd", CultureInfo.InvariantCulture));
    }

    // Row before column. Swapped, the diagonal still loads and everything else is an error.
    [Fact]
    public void ADatedLayerIsAddressedByDayThenRowThenColumn()
    {
        var frame = GibsTime.At(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), Now, Now);

        Assert.Equal(
            "https://gibs.earthdata.nasa.gov/wmts/epsg3857/best/VIIRS_NOAA20_CorrectedReflectance_TrueColor/default/2026-09-06/GoogleMapsCompatible_Level9/{z}/{y}/{x}.jpg",
            GibsTime.TileUrlTemplate(frame));
    }

    // The newest frame is asked for by name, because a time worked out here is often one that was
    // never published, and every tile of it is missing.
    [Fact]
    public void LatestAsksTheServiceForWhateverItHasNewest()
    {
        var frame = GibsTime.Latest(Layer("GOES-East_ABI_GeoColor"), Now);

        Assert.True(frame.IsLatest);
        Assert.EndsWith("/default/default/GoogleMapsCompatible_Level7/{z}/{y}/{x}.png", GibsTime.TileUrlTemplate(frame), StringComparison.Ordinal);
    }

    [Fact]
    public void ALayerWithoutTimesHasNoTimeInItsAddress()
    {
        var frame = GibsTime.Latest(Layer("Reference_Labels"), Now);

        Assert.EndsWith("/Reference_Labels/default/GoogleMapsCompatible_Level9/{z}/{y}/{x}.png", GibsTime.TileUrlTemplate(frame), StringComparison.Ordinal);
    }

    // The lag no longer picks the frame, but it still says roughly how old what is on screen is.
    [Fact]
    public void LatestStillSaysHowOldTheImageryIs()
    {
        Assert.Equal("from today", GibsTime.Latest(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), Now).SpokenAge);
        Assert.Equal("from the latest frame", GibsTime.Latest(Layer("GOES-East_ABI_GeoColor"), Now).SpokenAge);
    }

    [Fact]
    public void LatestCanReportYesterdayJustAfterMidnight()
    {
        var justAfterMidnight = new DateTimeOffset(2026, 9, 6, 1, 15, 0, TimeSpan.Zero);
        var frame = GibsTime.Latest(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), justAfterMidnight);

        Assert.Equal("from yesterday", frame.SpokenAge);
    }

    // A named past day is the one case that does name a time.
    [Fact]
    public void AnExplicitPastDayNamesItsDate()
    {
        var frame = GibsTime.At(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), Now.AddDays(-4), Now);

        Assert.Equal("2026-09-02", frame.TimeSegment);
        Assert.False(frame.IsLatest);
    }

    [Theory]
    [InlineData(0, "from today")]
    [InlineData(1, "from yesterday")]
    [InlineData(3, "from 3 days ago")]
    [InlineData(21, "from 3 weeks ago")]
    public void DailyAgeIsSpokenInWholeUnits(int daysBack, string expected)
    {
        var layer = Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor");
        var frame = GibsTime.At(layer, Now.AddDays(-daysBack), Now);

        Assert.Equal(expected, frame.SpokenAge);
    }

    [Fact]
    public void SubDailyAgeIsSpokenInMinutes()
    {
        var frame = GibsTime.At(Layer("GOES-East_ABI_GeoColor"), Now.AddMinutes(-32), Now);

        Assert.Contains("minutes ago", frame.SpokenAge, StringComparison.Ordinal);
    }

    [Fact]
    public void StaticLayersSayTheyAreAlwaysCurrent()
    {
        Assert.Equal("Coastlines", GibsTime.At(Layer("Coastlines_15m"), Now, Now).Label);
    }

    // A tile path is a wire format, not display text. Under a culture that writes times as 18.20 an
    // unescaped format string produces a path GIBS has never heard of, and every tile comes back 404
    // with nothing in any log to say why.
    [Theory]
    [InlineData("fi-FI")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public void TimeSegmentsAreTheSameUnderEveryCulture(string culture)
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;

        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(culture);

            Assert.Equal("2026-09-06", GibsTime.At(Layer("VIIRS_NOAA20_CorrectedReflectance_TrueColor"), Now, Now).TimeSegment);
            Assert.Equal("2026-09-06T18:40:00Z", GibsTime.At(Layer("GOES-East_ABI_GeoColor"), Now, Now).TimeSegment);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }
}
