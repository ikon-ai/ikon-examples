using System.Text.RegularExpressions;
using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

public class PaletteTest
{
    /// <summary>
    /// The server picks colours by number and the Rust chip in the browser turns the number into a colour.
    /// With two different tables the game still draws, in the wrong colours, and nothing reports it.
    /// </summary>
    [Fact]
    public void TheChipDrawsTheColoursTheServerPicks()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "raster.rs"));
        var table = source[source.IndexOf("PALETTE: [[u8; 3]; 128]", StringComparison.Ordinal)..];
        var chip = Regex.Matches(table, @"\[\s*0x([0-9A-Fa-f]{2}),\s*0x([0-9A-Fa-f]{2}),\s*0x([0-9A-Fa-f]{2})\s*\]")
            .Take(64)
            .Select(m => $"#{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}".ToUpperInvariant());

        Assert.Equal(Demake64.PaletteHex.Take(64).Select(color => color.ToUpperInvariant()), chip);
    }
}
