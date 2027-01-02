using SkiaSharp;

namespace Ikon.App.Agora.Test;

public class PaintingTests
{
    [Fact]
    public void AVeryTallPaintingStaysSmall()
    {
        using var picture = SKBitmap.Decode(AgoraApp.Rasterize("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1 100000" width="1" height="100000"><rect width="1" height="100000" fill="red"/></svg>"""));

        Assert.InRange(picture.Height, 1, 1400);
        Assert.InRange(picture.Width, 1, 1000);
    }

    [Fact]
    public void APaintingUsesItsOwnPartsAndNoOthers()
    {
        // A file stands for anything outside the painting
        var outside = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():n}.svg");
        File.WriteAllText(outside, """<svg xmlns="http://www.w3.org/2000/svg" width="10" height="10"><rect id="r" width="10" height="10" fill="red"/></svg>""");
        var uri = new Uri(outside).AbsoluteUri;

        try
        {
            using var picture = SKBitmap.Decode(AgoraApp.Rasterize($"""
                <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 20 10" width="20" height="10">
                  <rect id="own" width="10" height="10" fill="blue"/>
                  <image href="{uri}" width="10" height="10"/>
                  <use href="{uri}#r"/>
                  <use href="#own" x="10"/>
                </svg>
                """));

            Assert.Equal((SKColors.Blue, SKColors.Blue), (picture.GetPixel(250, 250), picture.GetPixel(750, 250)));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public void ABrokenPaintingGivesNoPicture() => Assert.Empty(AgoraApp.Rasterize("<svg"));
}
