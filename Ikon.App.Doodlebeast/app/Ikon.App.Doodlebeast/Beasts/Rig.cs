public enum PartKind { Body, Head, Leg, Arm, Wing, Tail, Eye, Mouth }

/// <summary>How a creature gets about, which follows from what it has.</summary>
public enum Gait { Hop, Walk, Fly }

/// <summary>Where a model believes a part of the drawing is. Nothing here is trusted before <see cref="Rig.Of"/> has checked it against the shape.</summary>
public sealed record Seen(PartKind Kind, Area Box);

/// <summary>A piece of the creature on the sheet of pieces.</summary>
/// <param name="X">Where the piece is on the sheet, in pixels.</param>
/// <param name="Left">Where it belongs in the cut-out, in pixels.</param>
public sealed record Piece(int X, int Y, int Width, int Height, int Left, int Top);

/// <summary>A part that turns on a pin, like the limb of a paper puppet.</summary>
/// <param name="Joint">Where the pin goes: the middle of the line along which the part hangs on the rest. In fractions of the cut-out.</param>
/// <param name="Tip">Its far end.</param>
/// <param name="Reach">How wide it is at the pin, as a fraction of the picture's width.</param>
/// <param name="Parent">The limb it hangs on, as a place in the list, or -1 for the body.</param>
public sealed record Limb(PartKind Kind, Piece Piece, Spot Joint, Spot Tip, double Reach, int Parent);

/// <summary>An eye that blinks or a mouth that moves.</summary>
/// <param name="Lid">The colour around it, as #RRGGBB, which closes over it.</param>
/// <param name="Line">Its own darkest colour, for the line of a closed eye.</param>
public sealed record Feature(PartKind Kind, Area Box, string Lid, string Line, int Parent);

/// <summary>
/// The puppet that is made of a cut-out: which pixels turn on which pin. A model only points: it gives a box for each part. This code finds the limb in
/// the box by its shape, a part that is thinner than the body and hangs on it by a narrow neck, and refuses what isn't one.
/// </summary>
/// <param name="Body">The body's piece on the sheet of pieces. Null when the creature has no limbs, and the cut-out itself is the body.</param>
/// <param name="Refused">Why each part that was proposed is not in the rig, for the log.</param>
public sealed record Rig(Gait Gait, Piece? Body, IReadOnlyList<Limb> Limbs, IReadOnlyList<Feature> Features, bool IsFallback, IReadOnlyList<string> Refused)
{
    public const int MostLimbs = 12;
    public const int MostEyes = 6;

    /// <summary>A limb holds at least this share of the creature.</summary>
    private const double SmallestLimb = 0.004;

    /// <summary>All limbs together leave the body at least this share. A head may be large, the rest may not.</summary>
    private const double SmallestBody = 0.22;
    private const double LargestLimb = 0.34;
    private const double LargestHead = 0.62;

    /// <summary>What is this much thicker than a limb is not the limb.</summary>
    private const double Thicker = 1.18;

    /// <summary>The share of a limb's box at its near end that may hold body, and is left out when the limb's thickness is measured.</summary>
    private const double NearEnd = 0.4;

    /// <summary>How far out of its box a limb is followed, as a share of the box.</summary>
    private const double Looser = 1;

    /// <summary>The line where a limb hangs on the rest is at most this many times the square root of its size.</summary>
    private const double WidestNeck = 1.7;

    /// <summary>A limb is at least this long from pin to tip, as a share of the creature's diagonal.</summary>
    private const double ShortestLimb = 0.05;

    /// <summary>An eye or a mouth is at most this share of the creature's box.</summary>
    private const double LargestFeature = 0.12;

    /// <summary>A piece that nobody pointed at counts as a limb when its size and length are at least this share of those of a limb that was found, and at most 1 divided by this share.</summary>
    private const double Alike = 0.45;

    /// <summary>A wing is a lobe: at its widest it is this many times as wide as where it hangs on the body. Two arms that the pen ran together are wide too, but nowhere wider than there.</summary>
    private const double LobeOverNeck = 1.2;

    /// <summary>Or it is this wide for its length all along, as a wing that grows out of the whole flank. Two arms run together are 0.58 of their length wide, drawn wings 0.7 and more.</summary>
    private const double LobeWidth = 0.65;

    /// <summary>A wing is at least this share of the creature. Stubby arms and paws are round too, and small.</summary>
    private const double SmallestLobe = 0.08;

    /// <summary>A lobe fills at least this share of the square of its length: drawn wings fill 0.6 of it, and arms and tails with their rim of paper 0.3 at most.</summary>
    private const double LobeFill = 0.42;

    /// <summary>While the code looks for limbs that nobody pointed at, it leaves out this many extra pixels next to the thick part of the body. A limb that is found gets them back.</summary>
    private const int Edge = 2;

    private const int Unowned = -1, Empty = -2;

    /// <summary>Where on the body a limb hangs.</summary>
    private enum Place { Under, Top, Left, Right }

    /// <summary>The puppet without pins: the whole cut-out hops.</summary>
    public static Rig Blob(IReadOnlyList<string>? refused = null) => new(Gait.Hop, null, [], [], true, refused ?? []);

    public int Count(PartKind kind) => Limbs.Count(l => l.Kind == kind) + Features.Count(f => f.Kind == kind);

    /// <param name="solid">One value for each pixel of the cut-out: 255 where the creature is.</param>
    /// <param name="rim">How many pixels of paper are around the drawn lines. A model's box is tight around the lines, and a limb's rim belongs to the limb.</param>
    /// <returns>The rig, and the sheet of its pieces when it has limbs.</returns>
    public static (Rig Rig, Pixels? Sheet) Of(IReadOnlyList<Seen> seen, Pixels beast, byte[] solid, int rim = 0)
    {
        var (width, height) = (beast.Width, beast.Height);
        var size = solid.Count(s => s > 0);
        var refused = new List<string>();

        if (size == 0 || !seen.Any(s => s.Kind == PartKind.Body))
        {
            return (Blob(["no body"]), null);
        }

        var owner = new int[solid.Length];

        for (var i = 0; i < owner.Length; i++)
        {
            owner[i] = solid[i] > 0 ? Unowned : Empty;
        }

        // How far each pixel of the creature is from its edge: half the width of a limb in its middle, and much more in the middle of a body
        var thickness = DistanceFrom([.. solid.Select(s => s == 0)], width, height, width + height);
        var (growX, growY) = ((rim + 2.0) / width, (rim + 2.0) / height);
        var wanted = seen.Where(s => s.Kind is not (PartKind.Body or PartKind.Eye or PartKind.Mouth)).Select(s => s with { Box = new Area(s.Box.Left - growX, s.Box.Top - growY, s.Box.Right + growX, s.Box.Bottom + growY) }).ToList();
        var kinds = new List<PartKind>();
        var necks = new List<List<int>>();
        var reaches = new List<float>();
        var middleOf = Mean([.. Enumerable.Range(0, owner.Length).Where(i => owner[i] == Unowned)], width, height);

        // How many of the boxes each pixel is in. Outside its own box a limb is followed only where no other part was pointed at
        var pointedAt = new byte[owner.Length];

        foreach (var box in wanted.Select(w => w.Box.InPicture()))
        {
            for (var y = (int)(box.Top * height); y < Math.Min(height, (int)Math.Ceiling(box.Bottom * height)); y++)
            {
                for (var x = (int)(box.Left * width); x < Math.Min(width, (int)Math.Ceiling(box.Right * width)); x++)
                {
                    pointedAt[y * width + x]++;
                }
            }
        }

        // Small parts first, so that a head takes what the ears and arms on it have left
        foreach (var part in wanted.OrderBy(s => s.Kind == PartKind.Head).ThenBy(s => s.Box.InPicture().Size).Take(MostLimbs * 2))
        {
            if (kinds.Count == MostLimbs)
            {
                refused.Add($"{part.Kind}: too many");
            }
            else if (Claim(part, middleOf, owner, thickness, pointedAt, kinds.Count, width, height, size, out var neck, out var reach) is { } why)
            {
                refused.Add($"{part.Kind}: {why}");
            }
            else
            {
                kinds.Add(part.Kind);
                necks.Add(neck);
                reaches.Add(reach);
            }
        }

        // The model has pointed, and from here on the shape decides: what else is a limb like the ones found, and what each limb is
        var pointed = kinds.Count;
        var heart = HeartOf(thickness, width, height);
        AdoptAlike(kinds, necks, reaches, owner, thickness, heart, width, height, size);
        Name(kinds, necks, owner, thickness, heart, width, height, size);

        // The body must stay the larger part of the puppet, or the boxes say something else than the drawing
        while (kinds.Count > 0 && owner.Count(o => o == Unowned) < size * SmallestBody)
        {
            var largest = Enumerable.Range(0, kinds.Count).MaxBy(i => owner.Count(o => o == i));
            refused.Add($"{kinds[largest]}: leaves no body");
            Release(owner, largest, kinds.Count - 1);
            kinds.RemoveAt(largest);
            necks.RemoveAt(largest);
            pointed -= largest < pointed ? 1 : 0;
        }

        // When most of what a model pointed at isn't there, the other parts it pointed at are not believed either, and no puppet is built on them. Its name, traits, voice and lines are still used
        if (wanted.Count > 0 && pointed * 2 < wanted.Count)
        {
            return (Blob(refused), null);
        }

        var pins = kinds.Select((kind, i) => Pin(kind, owner, i, necks[i], width, height)).ToList();

        // Only a head carries other parts, and nothing carries the head but the body
        pins = [.. pins.Select(p => p with { Parent = p.Kind != PartKind.Head && p.Parent >= 0 && kinds[p.Parent] == PartKind.Head ? p.Parent : Unowned })];
        var features = new List<Feature>();

        foreach (var part in seen.Where(s => s.Kind is PartKind.Eye or PartKind.Mouth))
        {
            var box = part.Box.InPicture();
            var middle = box.Middle;
            var at = Math.Clamp((int)(middle.Y * height), 0, height - 1) * width + Math.Clamp((int)(middle.X * width), 0, width - 1);

            if (box.Size <= 0 || box.Size > LargestFeature || owner[at] == Empty)
            {
                refused.Add($"{part.Kind}: {(owner[at] == Empty ? "outside the shape" : "too large")}");
            }
            else if (features.Count(f => f.Kind == part.Kind) >= (part.Kind == PartKind.Eye ? MostEyes : 1))
            {
                refused.Add($"{part.Kind}: too many");
            }
            else if (owner[at] >= 0 && kinds[owner[at]] != PartKind.Head)
            {
                refused.Add($"{part.Kind}: on a limb");
            }
            else
            {
                var (lid, line) = ColoursAround(beast, solid, box);
                features.Add(new Feature(part.Kind, box, lid, line, owner[at]));
            }
        }

        var (legs, wings) = (kinds.Count(k => k == PartKind.Leg), kinds.Count(k => k == PartKind.Wing));
        var gait = wings > 0 ? Gait.Fly : legs >= 2 ? Gait.Walk : Gait.Hop;

        if (pins.Count == 0)
        {
            return (new Rig(gait, null, [], features, false, refused), null);
        }

        var (sheet, bodyPiece, pieces) = Cut(beast, owner, pins, width, height);
        return (new Rig(gait, bodyPiece, [.. pins.Select((p, i) => new Limb(p.Kind, pieces[i], p.Joint, p.Tip, p.Reach, p.Parent))], features, false, refused), sheet);
    }

    private sealed record Pinned(PartKind Kind, Spot Joint, Spot Tip, double Reach, int Parent);

    /// <summary>Finds the limb in a box and gives it its pixels: what is there of the creature, without everything that is thicker than the limb.</summary>
    /// <returns>Why there is no limb, or null when the pixels are now its own.</returns>
    private static string? Claim(Seen part, Spot middleOf, int[] owner, float[] thickness, byte[] pointedAt, int limb, int width, int height, int size, out List<int> neck, out float reach)
    {
        (neck, reach) = ([], 0);
        var box = part.Box.InPicture();

        if (box.Size < part.Box.Size * 0.5 || box.Size <= 0)
        {
            return "outside the picture";
        }

        var (left, top) = ((int)Math.Floor(box.Left * width), (int)Math.Floor(box.Top * height));
        var (right, bottom) = (Math.Min(width, (int)Math.Ceiling(box.Right * width)), Math.Min(height, (int)Math.Ceiling(box.Bottom * height)));

        // How thick the limb is shows in the part of its box that is away from the middle of the creature: a model's box often takes in some of the body at the near end
        var (awayX, awayY) = ((left + right) / 2.0 - middleOf.X * width, (top + bottom) / 2.0 - middleOf.Y * height);
        var (farLeft, farTop, farRight, farBottom) = (left, top, right, bottom);

        if (Math.Abs(awayX) >= Math.Abs(awayY) && Math.Abs(awayX) > width * 0.05)
        {
            (farLeft, farRight) = awayX > 0 ? (left + (int)((right - left) * NearEnd), right) : (left, right - (int)((right - left) * NearEnd));
        }
        else if (Math.Abs(awayY) > height * 0.05)
        {
            (farTop, farBottom) = awayY > 0 ? (top + (int)((bottom - top) * NearEnd), bottom) : (top, bottom - (int)((bottom - top) * NearEnd));
        }

        var inBox = new List<int>();
        var limbThick = 0f;

        for (var y = top; y < bottom; y++)
        {
            for (var x = left; x < right; x++)
            {
                var at = y * width + x;

                if (owner[at] != Unowned)
                {
                    continue;
                }

                inBox.Add(at);

                if (x >= farLeft && x < farRight && y >= farTop && y < farBottom)
                {
                    limbThick = Math.Max(limbThick, thickness[at]);
                }
            }
        }

        if (inBox.Count == 0 || limbThick <= 0)
        {
            return "nothing of the creature in it";
        }

        // Everything that is clearly thicker than the limb, grown back to its full size, is not the limb. What is left of the box is
        reach = (float)(limbThick * Thicker + 1);

        if (FromCore(owner, thickness, reach, width, height) is not { } fromCore)
        {
            return "as thick as the body";
        }

        // A box is seldom exact, so the limb is followed out of it as far as it stays thin, up to the box's own size again
        var (moreX, moreY) = (Math.Max(12, (int)((right - left) * Looser)), Math.Max(12, (int)((bottom - top) * Looser)));
        var queue = new Queue<int>();
        var thin = reach + 0.5f;

        foreach (var at in inBox.Where(at => fromCore[at] > thin))
        {
            owner[at] = limb;
            queue.Enqueue(at);
        }

        while (queue.TryDequeue(out var at))
        {
            var (x, y) = (at % width, at / width);
            Follow(at - width, y > Math.Max(0, top - moreY));
            Follow(at + width, y < Math.Min(height, bottom + moreY) - 1);
            Follow(at - 1, x > Math.Max(0, left - moreX));
            Follow(at + 1, x < Math.Min(width, right + moreX) - 1);
        }

        void Follow(int at, bool isNear)
        {
            if (isNear && owner[at] == Unowned && fromCore[at] > thin && pointedAt[at] == 0)
            {
                owner[at] = limb;
                queue.Enqueue(at);
            }
        }

        // A box often catches a corner of something else, so only the largest piece in it stays
        KeepLargestPiece(owner, limb, width, height);
        return Settle(part.Kind, owner, fromCore, reach, limb, width, height, size, out neck);
    }

    /// <summary>Checks that the pixels a limb was given are a limb: something long and thin that hangs on the thicker rest by a narrow place and points away from it.</summary>
    /// <param name="fromCore">How far each pixel is from what is too thick to be the limb.</param>
    /// <returns>Why it is no limb, and then the pixels are the body's again. Null when it is one.</returns>
    private static string? Settle(PartKind kind, int[] owner, float[] fromCore, float reach, int limb, int width, int height, int size, out List<int> neck)
    {
        AdoptWhatItCarries(owner, limb, width, height);

        // The pin goes where the limb meets what is thicker than it. Where it only touches another thin part, such as the foot of the leg beside it, nothing is pinned
        var (touching, own) = Neck(owner, limb, width, height, at => fromCore[at] <= reach + 0.5f);
        neck = LargestRun(touching, width);
        var why = own.Count < size * SmallestLimb ? "too small"
            : own.Count > size * (kind == PartKind.Head ? LargestHead : LargestLimb) ? "too large"
            : neck.Count == 0 ? "hangs on nothing"
            : neck.Count > WidestNeck * Math.Sqrt(own.Count) ? "no narrow place to pin it"
            : null;

        if (why == null)
        {
            var joint = Mean(neck, width, height);
            var middle = Mean(own, width, height);
            var rest = Mean([.. Enumerable.Range(0, owner.Length).Where(i => owner[i] == Unowned)], width, height);
            var diagonal = Math.Sqrt((double)width * width + (double)height * height);
            var far = own.Max(i => Distance(i % width, i / width, joint.X * width, joint.Y * height));

            // A limb points away from the body, and a leg does not point up
            why = far < diagonal * ShortestLimb ? "too short"
                : Distance(middle.X * width, middle.Y * height, rest.X * width, rest.Y * height) < Distance(joint.X * width, joint.Y * height, rest.X * width, rest.Y * height) * 0.8 ? "points into the body"
                : kind == PartKind.Leg && (middle.Y - joint.Y) * height < -far * 0.35 ? "a leg that points up"
                : null;
        }

        if (why != null)
        {
            Release(owner, limb, limb);
        }

        return why;
    }

    /// <summary>How far each pixel is from everything that is clearly thicker than a limb, grown back to its full size. A pixel that is farther away than the limb is thick can belong to the limb.</summary>
    /// <returns>Null when nothing of the creature is thicker than the limb.</returns>
    private static float[]? FromCore(int[] owner, float[] thickness, float reach, int width, int height)
    {
        var core = new bool[owner.Length];
        var hasCore = false;

        for (var i = 0; i < owner.Length; i++)
        {
            core[i] = owner[i] != Empty && thickness[i] > reach;
            hasCore |= core[i];
        }

        return hasCore ? DistanceFrom(core, width, height, reach + 2) : null;
    }

    /// <summary>
    /// Finds the limbs that the model didn't point at. It often gives one box for two arms that lie side by side, or its boxes slip off the last leg
    /// of a row. A thin piece of the creature that is as large and as long as a limb that was found, and hangs where that one hangs, is one more of them.
    /// </summary>
    private static void AdoptAlike(List<PartKind> kinds, List<List<int>> necks, List<float> reaches, int[] owner, float[] thickness, Area heart, int width, int height, int size)
    {
        var found = kinds.Count;

        for (var like = 0; like < found && kinds.Count < MostLimbs; like++)
        {
            if (kinds[like] is not (PartKind.Leg or PartKind.Arm or PartKind.Wing) || FromCore(owner, thickness, reaches[like], width, height) is not { } fromCore)
            {
                continue;
            }

            var first = Measure(owner, like, necks[like], thickness, heart, width, height);
            var thin = reaches[like] + 0.5f;
            var piece = new int[owner.Length];
            var pieces = new List<List<int>>();
            var queue = new Queue<int>();

            for (var start = 0; start < owner.Length; start++)
            {
                // The limit is a little stricter than for a limb. Otherwise the edge of the body, which is about as far from the thick part, would join separate pieces into one
                if (piece[start] != 0 || owner[start] != Unowned || fromCore[start] <= thin + Edge)
                {
                    continue;
                }

                var pixels = new List<int>();
                queue.Enqueue(start);
                piece[start] = 1;

                while (queue.TryDequeue(out var at))
                {
                    var (x, y) = (at % width, at / width);
                    pixels.Add(at);
                    Look(at - width, y > 0);
                    Look(at + width, y < height - 1);
                    Look(at - 1, x > 0);
                    Look(at + 1, x < width - 1);
                }

                pieces.Add(pixels);
            }

            foreach (var pixels in pieces.Where(p => p.Count >= first.Size * Alike * 0.8).OrderByDescending(p => p.Count))
            {
                if (kinds.Count == MostLimbs)
                {
                    break;
                }

                var limb = kinds.Count;

                foreach (var at in pixels)
                {
                    owner[at] = limb;
                }

                // And back to its full width
                for (var (grown, round) = (pixels, 0); round < Edge + 1; round++)
                {
                    var next = new List<int>();

                    foreach (var at in grown)
                    {
                        var (x, y) = (at % width, at / width);
                        Grow(at - width, y > 0);
                        Grow(at + width, y < height - 1);
                        Grow(at - 1, x > 0);
                        Grow(at + 1, x < width - 1);
                    }

                    grown = next;

                    void Grow(int at, bool isInside)
                    {
                        if (isInside && owner[at] == Unowned && fromCore[at] > thin)
                        {
                            owner[at] = limb;
                            next.Add(at);
                        }
                    }
                }

                if (Settle(kinds[like], owner, fromCore, reaches[like], limb, width, height, size, out var neck) != null)
                {
                    continue;
                }

                var other = Measure(owner, limb, neck, thickness, heart, width, height);
                var isSamePlace = other.Place == first.Place || (first.Place is Place.Left or Place.Right && other.Place is Place.Left or Place.Right);

                if (!isSamePlace || !IsAlike(other.Size, first.Size) || !IsAlike(other.Length, first.Length))
                {
                    Release(owner, limb, limb);
                    continue;
                }

                kinds.Add(kinds[like]);
                necks.Add(neck);
                reaches.Add(reaches[like]);
            }

            void Look(int at, bool isInside)
            {
                if (isInside && piece[at] == 0 && owner[at] == Unowned && fromCore[at] > thin + Edge)
                {
                    piece[at] = 1;
                    queue.Enqueue(at);
                }
            }
        }

        static bool IsAlike(double one, double other) => one >= other * Alike && one <= other / Alike;
    }

    /// <summary>
    /// Says what each limb is from its shape and its place, whatever the model called it. Two lobes are wings and not arms. An arm under the body
    /// that points down is a leg. Arms come in pairs, so a single one, thin or bushy, is a tail, and two tails across from each other are arms.
    /// </summary>
    private static void Name(List<PartKind> kinds, List<List<int>> necks, int[] owner, float[] thickness, Area heart, int width, int height, int size)
    {
        var shapes = kinds.Select((_, i) => Measure(owner, i, necks[i], thickness, heart, width, height)).ToList();

        var lobes = Enumerable.Range(0, kinds.Count).Where(i => kinds[i] == PartKind.Arm && shapes[i].Place != Place.Under && IsLobe(shapes[i])).ToList();

        // Large, filling most of the square of its length, and either wider out there than where it hangs on the body or wide all along
        bool IsLobe(Measured shape) => shape.Size >= size * SmallestLobe && shape.Size >= shape.Length * shape.Length * LobeFill && (shape.Widest >= shape.Neck * LobeOverNeck || shape.Widest >= shape.Length * LobeWidth);

        for (var i = 0; i < kinds.Count; i++)
        {

            if (lobes.Count >= 2 && lobes.Contains(i))
            {
                kinds[i] = PartKind.Wing;
            }
            else if (kinds[i] == PartKind.Arm && shapes[i].Place == Place.Under && shapes[i].Down > shapes[i].Length * 0.7)
            {
                kinds[i] = PartKind.Leg;
            }
        }

        var arms = Enumerable.Range(0, kinds.Count).Where(i => kinds[i] == PartKind.Arm).ToList();
        var tails = Enumerable.Range(0, kinds.Count).Where(i => kinds[i] == PartKind.Tail).ToList();

        if (arms.Count == 1 && tails.Count == 0 && shapes[arms[0]].Place is Place.Left or Place.Right)
        {
            kinds[arms[0]] = PartKind.Tail;
        }
        else if (arms.Count == 0 && tails.Count == 2 && shapes[tails[0]].Place is Place.Left or Place.Right && shapes[tails[1]].Place is Place.Left or Place.Right && shapes[tails[0]].Place != shapes[tails[1]].Place)
        {
            (kinds[tails[0]], kinds[tails[1]]) = (PartKind.Arm, PartKind.Arm);
        }
    }

    /// <param name="Length">From the pin to the far end, in pixels.</param>
    /// <param name="Widest">How wide its widest place is, in pixels.</param>
    /// <param name="Neck">How wide it is where it hangs on the rest, in pixels.</param>
    /// <param name="Down">How far its far end is below the pin, in pixels.</param>
    private sealed record Measured(int Size, double Length, double Widest, double Neck, double Down, Place Place);

    private static Measured Measure(int[] owner, int limb, List<int> neck, float[] thickness, Area heart, int width, int height)
    {
        var joint = Mean(neck, width, height);
        var (jointX, jointY) = (joint.X * width, joint.Y * height);
        var (size, length, widest, down) = (0, 0.0, 0f, 0.0);

        for (var i = 0; i < owner.Length; i++)
        {
            if (owner[i] != limb)
            {
                continue;
            }

            size++;
            widest = Math.Max(widest, thickness[i]);

            if (Distance(i % width, i / width, jointX, jointY) is var far && far > length)
            {
                (length, down) = (far, i / width - jointY);
            }
        }

        // Where the pin is, seen from the middle of the body, in halves of the width and height of the body's heart
        var (acrossBody, downBody) = ((joint.X - heart.Middle.X) / Math.Max(1.0 / width, heart.Width / 2), (joint.Y - heart.Middle.Y) / Math.Max(1.0 / height, heart.Height / 2));
        var place = downBody > 0 && downBody >= Math.Abs(acrossBody) * 0.8 ? Place.Under : downBody < 0 && -downBody >= Math.Abs(acrossBody) ? Place.Top : acrossBody < 0 ? Place.Left : Place.Right;
        return new Measured(size, length, widest * 2, neck.Max(i => Distance(i % width, i / width, jointX, jointY)) * 2 + 1, down, place);
    }

    /// <summary>The box around the heart of the body: everything that is at least half as far from the creature's edge as its innermost place. No limb reaches in there, whatever is pinned or not.</summary>
    private static Area HeartOf(float[] thickness, int width, int height)
    {
        var deep = thickness.Max() / 2;
        var (left, top, right, bottom) = (width, height, 0, 0);

        for (var i = 0; i < thickness.Length; i++)
        {
            if (thickness[i] >= deep)
            {
                (left, top, right, bottom) = (Math.Min(left, i % width), Math.Min(top, i / width), Math.Max(right, i % width + 1), Math.Max(bottom, i / width + 1));
            }
        }

        return new Area((double)left / width, (double)top / height, (double)right / width, (double)bottom / height);
    }

    /// <summary>Gives a limb's pixels back to the body, and moves the limbs after it one place down.</summary>
    private static void Release(int[] owner, int limb, int last)
    {
        for (var i = 0; i < owner.Length; i++)
        {
            owner[i] = owner[i] == limb ? Unowned : owner[i] > limb && owner[i] <= last ? owner[i] - 1 : owner[i];
        }
    }

    /// <summary>Leaves a limb only the largest connected piece of its pixels.</summary>
    private static void KeepLargestPiece(int[] owner, int limb, int width, int height)
    {
        var piece = new int[owner.Length];
        var queue = new Queue<int>();
        var (pieces, best, bestCount) = (0, 0, 0);

        for (var start = 0; start < owner.Length; start++)
        {
            if (piece[start] != 0 || owner[start] != limb)
            {
                continue;
            }

            var count = 0;
            pieces++;
            queue.Enqueue(start);
            piece[start] = pieces;

            while (queue.TryDequeue(out var at))
            {
                var (x, y) = (at % width, at / width);
                count++;
                Look(at - width, y > 0);
                Look(at + width, y < height - 1);
                Look(at - 1, x > 0);
                Look(at + 1, x < width - 1);
            }

            (best, bestCount) = count > bestCount ? (pieces, count) : (best, bestCount);
        }

        for (var i = 0; i < owner.Length; i++)
        {
            if (owner[i] == limb && piece[i] != best)
            {
                owner[i] = Unowned;
            }
        }

        void Look(int at, bool isInside)
        {
            if (isInside && piece[at] == 0 && owner[at] == limb)
            {
                piece[at] = pieces;
                queue.Enqueue(at);
            }
        }
    }

    /// <summary>
    /// Gives a limb what only it holds on to the creature: the ball at the end of a tail, a hand, a foot. Such an end is thicker than the limb,
    /// so it was not taken with it, and without this it would hang in the air when the limb turns.
    /// </summary>
    private static void AdoptWhatItCarries(int[] owner, int limb, int width, int height)
    {
        var island = new int[owner.Length];
        var queue = new Queue<int>();
        var sizes = new List<int> { 0 };
        var touching = new HashSet<int>();

        for (var start = 0; start < owner.Length; start++)
        {
            if (island[start] != 0 || owner[start] != Unowned)
            {
                continue;
            }

            var count = 0;
            queue.Enqueue(start);
            island[start] = sizes.Count;

            while (queue.TryDequeue(out var at))
            {
                var (x, y) = (at % width, at / width);
                count++;
                Look(at - width, y > 0);
                Look(at + width, y < height - 1);
                Look(at - 1, x > 0);
                Look(at + 1, x < width - 1);
            }

            sizes.Add(count);
        }

        if (sizes.Count <= 2)
        {
            return;
        }

        // The largest part of what nobody has taken is the body, whatever touches it
        var body = Enumerable.Range(1, sizes.Count - 1).MaxBy(i => sizes[i]);

        for (var i = 0; i < owner.Length; i++)
        {
            if (island[i] != 0 && island[i] != body && touching.Contains(island[i]))
            {
                owner[i] = limb;
            }
        }

        void Look(int at, bool isInside)
        {
            if (!isInside)
            {
                return;
            }

            if (owner[at] == limb)
            {
                touching.Add(sizes.Count);
            }
            else if (island[at] == 0 && owner[at] == Unowned)
            {
                island[at] = sizes.Count;
                queue.Enqueue(at);
            }
        }
    }

    /// <summary>The pixels of a limb that touch a part of the rest of the creature, and all of its pixels.</summary>
    /// <param name="isRest">Which pixels of the rest count.</param>
    private static (List<int> Neck, List<int> Own) Neck(int[] owner, int limb, int width, int height, Func<int, bool> isRest)
    {
        var (neck, own) = (new List<int>(), new List<int>());

        for (var i = 0; i < owner.Length; i++)
        {
            if (owner[i] != limb)
            {
                continue;
            }

            own.Add(i);
            var (x, y) = (i % width, i / width);

            if (Other(i - width, y > 0) || Other(i + width, y < height - 1) || Other(i - 1, x > 0) || Other(i + 1, x < width - 1))
            {
                neck.Add(i);
            }
        }

        return (neck, own);

        bool Other(int at, bool isInside) => isInside && owner[at] != limb && owner[at] != Empty && isRest(at);
    }

    /// <summary>The largest group of pixels that lie beside each other.</summary>
    private static List<int> LargestRun(List<int> pixels, int width)
    {
        var left = pixels.ToHashSet();
        var best = new List<int>();
        var queue = new Queue<int>();

        foreach (var start in pixels)
        {
            if (!left.Remove(start))
            {
                continue;
            }

            var run = new List<int>();
            queue.Enqueue(start);

            while (queue.TryDequeue(out var at))
            {
                run.Add(at);

                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        // A pixel at the picture's side edge has no neighbour on the other side of it
                        if (at % width + dx >= 0 && at % width + dx < width && left.Remove(at + dy * width + dx))
                        {
                            queue.Enqueue(at + dy * width + dx);
                        }
                    }
                }
            }

            best = run.Count > best.Count ? run : best;
        }

        return best;
    }

    private static Pinned Pin(PartKind kind, int[] owner, int limb, List<int> neck, int width, int height)
    {
        var own = Enumerable.Range(0, owner.Length).Where(i => owner[i] == limb).ToList();
        var joint = Mean(neck, width, height);
        var tip = own.MaxBy(i => Distance(i % width, i / width, joint.X * width, joint.Y * height));
        var reach = neck.Max(i => Distance(i % width, i / width, joint.X * width, joint.Y * height)) / width;

        // It hangs on what most of its neck touches
        var parents = new Dictionary<int, int>();

        foreach (var at in neck)
        {
            var (x, y) = (at % width, at / width);

            foreach (var next in new[] { y > 0 ? at - width : -1, y < height - 1 ? at + width : -1, x > 0 ? at - 1 : -1, x < width - 1 ? at + 1 : -1 })
            {
                if (next >= 0 && owner[next] != limb && owner[next] != Empty)
                {
                    parents[owner[next]] = parents.GetValueOrDefault(owner[next]) + 1;
                }
            }
        }

        var parent = parents.Count == 0 ? Unowned : parents.OrderByDescending(p => p.Value).ThenBy(p => p.Key).First().Key;
        return new Pinned(kind, joint, new Spot((tip % width + 0.5) / width, (tip / width + 0.5) / height), reach, parent);
    }

    /// <summary>
    /// Lays the pieces of the puppet out on one sheet: the body where it is in the cut-out, and each limb beside it. Around each pin both sides keep
    /// a round patch of the other, so that no gap opens when the limb turns.
    /// </summary>
    private static (Pixels Sheet, Piece Body, IReadOnlyList<Piece> Limbs) Cut(Pixels beast, int[] owner, IReadOnlyList<Pinned> pins, int width, int height)
    {
        const int Gap = 2;
        var caps = pins.Select(p => (X: p.Joint.X * width, Y: p.Joint.Y * height, R: Math.Max(3.5, p.Reach * width * 1.2))).ToList();
        var boxes = new List<(int Left, int Top, int Right, int Bottom)>();

        for (var limb = 0; limb < pins.Count; limb++)
        {
            var (left, top, right, bottom) = (width, height, -1, -1);

            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    if (IsOf(limb, x, y))
                    {
                        (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                    }
                }
            }

            boxes.Add((left, top, right + 1, bottom + 1));
        }

        // The limbs stand in columns to the right of the body, each column as tall as the body at most
        var places = new List<(int X, int Y)>();
        var (columnX, columnY, columnWidth) = (width + Gap, 0, 0);

        foreach (var (left, top, right, bottom) in boxes)
        {
            if (columnY > 0 && columnY + bottom - top > height)
            {
                (columnX, columnY, columnWidth) = (columnX + columnWidth + Gap, 0, 0);
            }

            places.Add((columnX, columnY));
            (columnY, columnWidth) = (columnY + bottom - top + Gap, Math.Max(columnWidth, right - left));
        }

        var sheetWidth = columnX + columnWidth;
        var sheetHeight = Math.Max(height, boxes.Zip(places, (b, p) => p.Y + b.Bottom - b.Top).Max());
        var sheet = new byte[sheetWidth * sheetHeight * 4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (IsOf(Unowned, x, y))
                {
                    beast.Rgba.AsSpan((y * width + x) * 4, 4).CopyTo(sheet.AsSpan((y * sheetWidth + x) * 4));
                }
            }
        }

        var pieces = new List<Piece>();

        for (var limb = 0; limb < pins.Count; limb++)
        {
            var ((left, top, right, bottom), (toX, toY)) = (boxes[limb], places[limb]);

            for (var y = top; y < bottom; y++)
            {
                for (var x = left; x < right; x++)
                {
                    if (IsOf(limb, x, y))
                    {
                        beast.Rgba.AsSpan((y * width + x) * 4, 4).CopyTo(sheet.AsSpan(((toY + y - top) * sheetWidth + toX + x - left) * 4));
                    }
                }
            }

            pieces.Add(new Piece(toX, toY, right - left, bottom - top, left, top));
        }

        return (new Pixels(sheet, sheetWidth, sheetHeight), new Piece(0, 0, width, height, 0, 0), pieces);

        // Whether a pixel is drawn with a piece: its own, and what is under the pins it shares
        bool IsOf(int piece, int x, int y)
        {
            var who = owner[y * width + x];

            if (who == Empty || who == piece)
            {
                return who == piece;
            }

            for (var i = 0; i < pins.Count; i++)
            {
                var isBetween = (i == piece && who == pins[i].Parent) || (pins[i].Parent == piece && who == i);

                if (isBetween && Distance(x + 0.5, y + 0.5, caps[i].X, caps[i].Y) <= caps[i].R)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static Spot Mean(List<int> pixels, int width, int height) =>
        pixels.Count == 0 ? new Spot(0.5, 0.5) : new Spot((pixels.Average(i => i % width) + 0.5) / width, (pixels.Average(i => i / width) + 0.5) / height);

    private static double Distance(double x, double y, double toX, double toY) => Math.Sqrt((x - toX) * (x - toX) + (y - toY) * (y - toY));

    /// <summary>How far each pixel is from what is set, in pixels, up to a limit.</summary>
    private static float[] DistanceFrom(bool[] set, int width, int height, float limit)
    {
        const float Straight = 1, Diagonal = 1.4142f;
        var far = limit + 2;
        var distance = new float[set.Length];

        for (var i = 0; i < set.Length; i++)
        {
            distance[i] = set[i] ? 0 : far;
        }

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = y * width + x;
                var best = distance[at];
                best = x > 0 ? Math.Min(best, distance[at - 1] + Straight) : best;
                best = y > 0 ? Math.Min(best, distance[at - width] + Straight) : best;
                best = x > 0 && y > 0 ? Math.Min(best, distance[at - width - 1] + Diagonal) : best;
                best = x < width - 1 && y > 0 ? Math.Min(best, distance[at - width + 1] + Diagonal) : best;
                distance[at] = best;
            }
        }

        for (var y = height - 1; y >= 0; y--)
        {
            for (var x = width - 1; x >= 0; x--)
            {
                var at = y * width + x;
                var best = distance[at];
                best = x < width - 1 ? Math.Min(best, distance[at + 1] + Straight) : best;
                best = y < height - 1 ? Math.Min(best, distance[at + width] + Straight) : best;
                best = x < width - 1 && y < height - 1 ? Math.Min(best, distance[at + width + 1] + Diagonal) : best;
                best = x > 0 && y < height - 1 ? Math.Min(best, distance[at + width - 1] + Diagonal) : best;
                distance[at] = best;
            }
        }

        return distance;
    }

    /// <summary>The mean colour of the creature in a ring around a box, and the darkest colour in it.</summary>
    private static (string Lid, string Line) ColoursAround(Pixels beast, byte[] solid, Area box)
    {
        var (width, height) = (beast.Width, beast.Height);
        var (growX, growY) = (Math.Max(box.Width * 0.3, 2.0 / width), Math.Max(box.Height * 0.3, 2.0 / height));
        var ring = new Area(box.Left - growX, box.Top - growY, box.Right + growX, box.Bottom + growY).InPicture();
        var sum = new double[3];
        var count = 0;
        var (dark, darkest) = (new byte[] { 40, 40, 40 }, 256 * 3);

        for (var y = (int)(ring.Top * height); y < Math.Min(height, (int)Math.Ceiling(ring.Bottom * height)); y++)
        {
            for (var x = (int)(ring.Left * width); x < Math.Min(width, (int)Math.Ceiling(ring.Right * width)); x++)
            {
                var at = y * width + x;

                if (solid[at] == 0)
                {
                    continue;
                }

                var (r, g, b) = (beast.Rgba[at * 4], beast.Rgba[at * 4 + 1], beast.Rgba[at * 4 + 2]);

                if (box.Holds(new Spot((x + 0.5) / width, (y + 0.5) / height)))
                {
                    if (r + g + b < darkest)
                    {
                        (dark, darkest) = ([r, g, b], r + g + b);
                    }
                }
                else
                {
                    (sum[0], sum[1], sum[2], count) = (sum[0] + r, sum[1] + g, sum[2] + b, count + 1);
                }
            }
        }

        var lid = count == 0 ? "#FAFAF5" : Hex((byte)(sum[0] / count), (byte)(sum[1] / count), (byte)(sum[2] / count));
        return (lid, Hex(dark[0], dark[1], dark[2]));
    }

    private static string Hex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";
}
