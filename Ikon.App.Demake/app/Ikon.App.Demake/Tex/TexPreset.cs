namespace Ikon.App.Demake;

/// <summary>
/// The stock materials — the texture side of <see cref="VoxInstrument.Preset"/>.
///
/// A preset is six or seven numbers, not a picture, and that is the point: a
/// shared library of ART would make every cart look the same, but a shared
/// library of STRUCTURE does not, any more than every Demake song sounds alike
/// because they all reach for the "pluck" instrument. Change the seed and it is
/// a different patch of the same material; change the ramp the cart bakes it
/// through and it is a different world entirely.
/// </summary>
public static class TexPreset
{
    /// <summary>
    /// Look up a material by name. The seed picks which patch of it you get —
    /// bake the same preset with four seeds to break up the repetition that
    /// gives a tiled floor its tell-tale grid.
    /// </summary>
    public static TexField Get(string name, int seed = 0) => name switch
    {
        // Fine blades over sparse clumps: the clumps are what stop a lawn
        // reading as noise, and they want to be sparser than instinct says.
        "grass" => Tex.Fbm(8, seed, octaves: 3)
            .Contrast(1.5)
            .Blend(Tex.Cells(3, seed + 11, jitter: 1.2).Level(1.4), TexBlend.Mul, 0.35),

        "dirt" => Tex.Value(6, seed)
            .Contrast(0.8)
            .Blend(Tex.Cells(9, seed + 23, jitter: 1.3), TexBlend.Mul, 0.3),

        "mud" => Tex.Fbm(3, seed, octaves: 4, gain: 0.65)
            .Warp(Tex.Perlin(4, seed + 31), 0.25)
            .Contrast(0.7),

        // Worley lit as a height map — flat, the same field is just static.
        "stone" => Tex.Cells(3, seed, jitter: 0.7)
            .Invert()
            .Bump(strength: 1.1, mix: 0.5)
            .Contrast(1.3)
            .Blend(Tex.Fbm(8, seed + 41), TexBlend.Mul, 0.2),

        "rock" => Tex.Cells(2, seed, jitter: 0.9)
            .Warp(Tex.Perlin(4, seed + 53), 0.18)
            .Invert()
            .Bump(strength: 1.4, mix: 0.5)
            .Contrast(1.2),

        "gravel" => Tex.Cells(5, seed, jitter: 1.3)
            .Invert()
            .Bump(strength: 0.9, mix: 0.5)
            .Contrast(1.2),

        "sand" => Tex.Stripes(4, 2)
            .Warp(Tex.Fbm(3, seed, octaves: 3), 0.35)
            .Contrast(0.45)
            .Level(1, 0.12),

        // Ripples: stripes are the wave train, the warp is the swell under it.
        "water" => Tex.Stripes(1, 3)
            .Warp(Tex.Fbm(2, seed, octaves: 3), 0.3)
            .Contrast(0.6)
            .Level(1, 0.2),

        // Grain runs ALONG the board, so the warp has to be much weaker across
        // the bands than along them or it reads as marble instead of timber.
        "wood" => Tex.Stripes(0, 6)
            .Warp(Tex.Fbm(2, seed + 7, octaves: 2), 0.12)
            .Contrast(1.2),

        "plank" => Tex.Stripes(0, 7)
            .Warp(Tex.Fbm(2, seed + 7, octaves: 2), 0.1)
            .Contrast(1.2)
            .Mask(Tex.Flat(0.15), Tex.Bricks(1, 3, mortar: 0.06).Invert()),

        "brick" => Tex.Bricks(2, 4)
            .Mask(Tex.Value(8, seed).Level(0.5, 0.35), Tex.Bricks(2, 4))
            .Blend(Tex.Fbm(6, seed + 61), TexBlend.Mul, 0.2),

        "bark" => Tex.Stripes(0, 4)
            .Warp(Tex.Fbm(3, seed + 71, octaves: 3), 0.4)
            .Contrast(1.6),

        "moss" => Tex.Cells(5, seed, jitter: 1.5)
            .Invert()
            .Blend(Tex.Fbm(10, seed + 83), TexBlend.Screen, 0.4)
            .Contrast(1.2),

        // A weave wants a visible over-and-under, so the warp and weft run at
        // four waves across sixteen pixels; eight moires against the pixel grid.
        "cloth" => Tex.Stripes(4, 0)
            .Blend(Tex.Stripes(0, 4), TexBlend.Max)
            .Contrast(0.8)
            .Blend(Tex.Fbm(5, seed + 97), TexBlend.Mix, 0.35),

        // The sheen is a slow noise, not a gradient: a ramp cannot close on
        // itself across the tile, and one bright edge would betray the grid.
        "metal" => Tex.Stripes(12, 2)
            .Warp(Tex.Perlin(3, seed + 101), 0.05)
            .Contrast(0.5)
            .Blend(Tex.Perlin(1, seed + 113), TexBlend.Mul, 0.4),

        _ => throw new ArgumentException($"Unknown material \"{name}\" — presets: {Names}")
    };

    public const string Names =
        "grass dirt mud stone rock gravel sand water wood plank brick bark moss cloth metal";
}
