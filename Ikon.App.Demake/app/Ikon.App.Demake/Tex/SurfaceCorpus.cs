namespace Ikon.App.Demake;

/// <summary>
/// The ground materials THE LAST BEACON is drawn with, by name.
///
/// The game works out every shape here with its own arithmetic. The surface unit has
/// no brick instruction, so a brick is a sawtooth written out in a listing.
/// </summary>
public static class SurfaceCorpus
{
    public static readonly (string Name, string Listing)[] All =
    [
        // Low frequency, low contrast, and a ramp stopping short of the
        // brightest greens: grass is what everything else sits on.
        ("grass", """
            noise 12 seed 3 period 4
            mul 0.30
            add 0.40
            st v0
            x
            mul 3
            st v1
            y
            mul 3
            add v1
            frac
            step 0.72
            mul -0.05
            add v0
            ramp jjZZf dither 0.1
            """),

        ("road", """
            noise 24 seed 5 period 4
            mul 0.8
            add 0.1
            st v0
            cells 36 seed 28 jitter 1.3 period 4
            mul 0.3
            add 0.7
            mul v0
            ramp 7CS dither 0.3
            """),

        // A sawtooth along both axes is what `saw` used to be, and it is four
        // instructions.
        ("sand", """
            warp 0.35 by
            fbm 12 seed 2 oct 3 period 4
            do
            x
            mul 4
            st v0
            y
            mul 2
            add v0
            frac
            end
            mul 0.5
            add 0.24
            ramp CSYPO dither 0.25
            """),

        // `frac` on a rising coordinate is a sawtooth, and a sawtooth thresholded
        // is a hard horizontal line — the style lab called it corduroy. A sine
        // whose phase a cell field drags out of true is what reads as swell.
        ("water", """
            y
            mul 2
            st v0
            cells 12 seed 7 jitter 1.4 period 4
            mul 1
            add v0
            sin
            mul 0.34
            add 0.44
            ramp qpo2 dither 0.2
            """),

        // The same swell, slower and a slot lower. Deep water is not black
        // water — it is the same sea with less light reaching back out of it.
        ("deep", """
            y
            mul 1
            st v0
            t
            mul 0.125
            add v0
            st v0
            cells 8 seed 61 jitter 1.4 period 4
            mul 0.6
            add v0
            sin
            mul 0.30
            add 0.24
            ramp qpo2 dither 0.2
            """),

        // THE COAST, as a field. Not a strip of tiles with a gradient painted
        // across them — the waterline itself is an expression of y, so the
        // shore curves because the arithmetic curves, and every cell along it
        // is woven at its own world coordinate. Curved edges match across tile
        // seams for the same reason two halves of a circle do.
        //
        // The line is the one PaintSea draws: a slow wander plus a faster one.
        // Scaled by a sixteenth so it shares x's units, then expanded so the
        // ramp crosses four tiles of beach.
        ("shore", """
            y
            mul 0.0625
            sin
            mul 3
            st v0
            y
            mul 0.15625
            sin
            mul 1.5
            add v0
            mul 0.0625
            st v0
            x
            mul 0.0625
            sub v0
            sub 0.5625
            mul 3.9
            st v0
            noise 5 seed 41
            mul 0.12
            add v0
            ramp ppp2OPYfj dither 0.3
            """),
        ("meadow", """
            noise 16 seed 21 period 4
            mul 0.26
            add 0.42
            st v0
            cells 24 seed 33 jitter 1.5 period 4
            step 0.10
            mul -1
            add 1
            mul 0.22
            add v0
            ramp jZZff dither 0.1 probes 1
            """),

        // A canopy: base tone, foliage sharpened until the crown's edge breaks
        // into leaves, and a disc saying where the crown is. The disc is `rad`
        // and a step — two instructions, where the old chip had an opcode that
        // drew everyone the same crown.
        ("wood", """
            noise 12 seed 3 period 4
            mul 0.3
            st v0
            cells 4 seed 51 jitter 1.5
            mul -1
            add 1
            mul 2.2
            add -0.6
            mul 0.45
            add 0.5
            st v1
            rad
            mul 2
            step 0.6
            mul -1
            add 1
            st v2
            ld v1
            sub v0
            mul v2
            add v0
            ramp Zfbj dither 0.3
            """),

        ("pine", """
            noise 12 seed 9 period 4
            mul 0.3
            st v0
            cells 6 seed 23 jitter 1.1
            mul -1
            add 1
            mul 2.6
            add -0.8
            mul 0.45
            add 0.5
            st v1
            rad
            mul 2
            step 0.7
            mul -1
            add 1
            st v2
            ld v1
            sub v0
            mul v2
            add v0
            ramp Zfbj dither 0.25
            """),

        // A mountain flank is the quietest stone on the map: one fbm field,
        // shadow cracks at the low tail, catch-lights at the high one.
        ("rock", """
            fbm 24 seed 15 oct 3 gain 0.55 period 13
            mul 0.8
            add 0.1
            ramp 755556 dither 0.3
            """),

        // Above the rock line the same stone breaks into facets: a cell field
        // says which face you are looking at, fbm roughens it, and the ramp
        // leans dark so the high country reads as crag rather than pavement.
        ("peak", """
            cells 5 seed 19 jitter 1.3 period 13
            mul 0.6
            st v0
            fbm 26 seed 8 oct 3 gain 0.55 period 13
            mul 0.45
            add v0
            ramp 2225566 dither 0.25
            """),

        // Wet flats with reeds: the meadow's sparse-dot idiom, pulled down
        // into the bog greens instead of up into flowers.
        ("marsh", """
            noise 12 seed 31 period 13
            mul 0.30
            add 0.30
            st v0
            cells 26 seed 12 jitter 1.5 period 13
            step 0.10
            mul -1
            add 1
            mul 0.4
            add v0
            ramp bbbiC dither 0.2
            """),

        // A paved street: cell interiors are the stones, the far field between
        // them is the seam, and a little noise keeps the courses from reading
        // as a diagram.
        ("cobble", """
            noise 24 seed 6 period 13
            mul 0.8
            add 0.1
            st v0
            cells 30 seed 47 jitter 1.3 period 13
            mul 0.3
            add 0.7
            mul v0
            ramp 7556 dither 0.3
            """),

        // Plank flooring: two board courses per tile, alternating tone, with
        // grain fbm running inside the boards. Woven at world coordinates the
        // boards run the length of a room instead of restarting every tile.
        ("floor", """
            y
            mul 2
            frac
            step 0.55
            mul 0.22
            st v0
            fbm 24 seed 18 oct 2 gain 0.5 period 13
            mul 0.3
            add 0.25
            add v0
            ramp CCYY dither 0.2
            """),

        // The dark a room sits in. Almost flat on purpose — the one thing the
        // unlit world must never do is glitter.
        ("void", """
            noise 9 seed 52 period 13
            ramp 7777776 dither 0.15
            """),

        // Broken stone: the cobble's cells with the discipline removed —
        // higher jitter, rougher fbm, and shadow in the gaps.
        ("rubble", """
            cells 34 seed 9 jitter 1.5 period 13
            mul 0.6
            st v0
            fbm 30 seed 27 oct 3 gain 0.6 period 13
            mul 0.55
            add v0
            mul 0.75
            ramp 75556 dither 0.35
            """),
    ];

    /// <summary>One surface by name, or a loud failure — a typo is not a blank tile.</summary>
    public static string Listing(string name)
    {
        foreach (var (surface, listing) in All)
        {
            if (surface == name)
            {
                return listing;
            }
        }

        throw new ArgumentException($"No surface named '{name}'");
    }
}
