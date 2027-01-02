using System.Text.RegularExpressions;
using Planet.Gibs;

namespace Ikon.App.Planet.Test;

public class GibsCatalogTest
{
    // The single most expensive mistake available in this app: a layer whose declared max zoom does
    // not match the tile matrix set it is served from. GIBS answers HTTP 400 — not an empty tile —
    // for a level it does not publish, so the wall goes black on a command that looked like it
    // worked. The level is in the tile matrix set's own name, so the two can be checked against each
    // other without a network call.
    [Fact]
    public void MaxZoomMatchesTheTileMatrixSet()
    {
        foreach (var layer in GibsCatalog.All)
        {
            var match = Regex.Match(layer.TileMatrixSet, @"_Level(\d+)$");

            Assert.True(match.Success, $"{layer.Id} has an unrecognised tile matrix set '{layer.TileMatrixSet}'");
            Assert.Equal(int.Parse(match.Groups[1].Value), layer.MaxZoom);
        }
    }

    [Fact]
    public void LayerIdsAreUnique()
    {
        var ids = GibsCatalog.All.Select(l => l.Id).ToArray();

        Assert.Equal(ids.Length, ids.Distinct().Count());
    }

    [Fact]
    public void EveryLayerCarriesTheFieldsTheUrlBuilderNeeds()
    {
        foreach (var layer in GibsCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(layer.Id));
            Assert.False(string.IsNullOrWhiteSpace(layer.Title));
            Assert.False(string.IsNullOrWhiteSpace(layer.Spoken));
            Assert.Contains(layer.Extension, new[] { "jpg", "png" });
            Assert.InRange(layer.Opacity, 0.05, 1.0);
        }
    }

    [Fact]
    public void DefaultIsABaseLayer()
    {
        Assert.False(GibsCatalog.Default.IsOverlay);
        Assert.Contains(GibsCatalog.Default, GibsCatalog.BaseLayers);
    }

    [Fact]
    public void BaseLayersAndOverlaysPartitionTheCatalogue()
    {
        Assert.Equal(GibsCatalog.All.Count, GibsCatalog.BaseLayers.Count + GibsCatalog.Overlays.Count);
        Assert.All(GibsCatalog.Overlays, l => Assert.True(l.IsOverlay));
    }

    // The longest matching alias wins, so a request naming a specific product is not answered by a
    // layer that merely shares a word with it.
    [Fact]
    public void SpokenMatchPrefersTheMoreSpecificAlias()
    {
        var sst = GibsCatalog.MatchSpoken("show me sea surface temperature");

        Assert.NotNull(sst);
        Assert.Equal("GHRSST_L4_MUR_Sea_Surface_Temperature", sst!.Id);
    }

    [Theory]
    [InlineData("switch to night", "VIIRS_Black_Marble")]
    [InlineData("where are the fires", "VIIRS_NOAA20_CorrectedReflectance_BandsM11-I2-I1")]
    [InlineData("show me the live weather", "GOES-East_ABI_GeoColor")]
    [InlineData("is it raining", "IMERG_Precipitation_Rate_30min")]
    public void SpokenMatchFindsTheExpectedLayer(string phrase, string expectedId)
    {
        Assert.Equal(expectedId, GibsCatalog.MatchSpoken(phrase)?.Id);
    }

    // A geostationary satellite sees one disc. Every other product here is polar-orbiting and
    // global, and claiming coverage it does not have is how the wall ends up black.
    [Fact]
    public void OnlyTheGeostationaryLayersDeclareCoverage()
    {
        foreach (var layer in GibsCatalog.All)
        {
            if (layer.Id.StartsWith("GOES", StringComparison.Ordinal))
            {
                Assert.NotNull(layer.Coverage);
            }
            else
            {
                Assert.Null(layer.Coverage);
                Assert.True(layer.Covers(0, 0));
                Assert.True(layer.Covers(70, 179));
            }
        }
    }

    [Fact]
    public void GoesEastSeesTheAtlanticAndNotThePacific()
    {
        var east = GibsCatalog.ById("GOES-East_ABI_GeoColor")!;

        Assert.True(east.Covers(25, -80));
        Assert.True(east.Covers(-10, -40));
        Assert.False(east.Covers(22.6, -144.7));
        Assert.False(east.Covers(52, 13));
    }

    // GOES-West's disc crosses the antimeridian, so its west edge is a larger number than its east
    // edge — the case a naive range check gets exactly backwards.
    [Fact]
    public void GoesWestSeesAcrossTheAntimeridian()
    {
        var west = GibsCatalog.ById("GOES-West_ABI_GeoColor")!;

        Assert.True(west.Covers(22.6, -144.7));
        Assert.True(west.Covers(20, 170));
        Assert.False(west.Covers(25, -40));
        Assert.False(west.Covers(52, 13));
    }

    [Fact]
    public void SpokenMatchReturnsNothingForAnUnrelatedPhrase()
    {
        Assert.Null(GibsCatalog.MatchSpoken("what time is the meeting"));
        Assert.Null(GibsCatalog.MatchSpoken(""));
    }
}
