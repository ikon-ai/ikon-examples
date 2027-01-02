/// <summary>A piece with everything that follows from where it is.</summary>
/// <param name="Bottom">How high its lower edge is.</param>
/// <param name="On">The piece it stands on.</param>
public sealed record Placed(Piece Piece, Item Item, Box Box, double Bottom, string? On)
{
    public double Head => Bottom + Item.Height;
}

public sealed record Problem(string Text, IReadOnlyList<string> Pieces);

/// <summary>A room's pieces at their real sizes, and what is wrong with where they are.</summary>
public sealed class Layout
{
    // Furniture may touch
    private const double Slack = 2;
    private const double TuckUnder = 34;
    private const double DoorRoom = 70;
    private const double WindowRoom = 50;
    private const double Cell = 10;
    private const double Shoulder = 20;
    private const double ArmsLength = 45;

    private readonly int _index;

    public IReadOnlyList<Placed> Pieces { get; }
    public IReadOnlyList<Problem> Problems { get; }

    public Layout(Room room, int index)
    {
        _index = index;
        Pieces = Stand(room.Pieces);
        Problems = [.. FindProblems()];
    }

    private Box DoorWay => new(Shell.DoorOnRight(_index) ? Shell.Width - DoorRoom / 2 : DoorRoom / 2, (Shell.DoorBack + Shell.DoorFront) / 2, DoorRoom / 2, (Shell.DoorFront - Shell.DoorBack) / 2, 0);

    private static Box WindowPlace => new((Shell.WindowLeft + Shell.WindowRight) / 2, WindowRoom / 2, (Shell.WindowRight - Shell.WindowLeft) / 2, WindowRoom / 2, 0);

    private static Box BoxOf(Piece piece, Item item) => new(piece.X, piece.Y, item.Width / 2d, item.Depth / 2d, piece.Turn);

    private static bool Solid(Placed p) => p.Item.Place == Place.Floor;

    private static List<Placed> Stand(IEnumerable<Piece> pieces)
    {
        var known = pieces.Select(p => (Piece: p, Item: Catalog.Of(p))).ToList();
        var placed = new List<Placed>();

        foreach (var (piece, item) in known.Where(k => k.Item.Place != Place.Small))
        {
            var held = item.Place == Place.Wall ? OnWall(piece, item) : Keep(piece, item);
            placed.Add(new Placed(held, item, BoxOf(held, item), item.Place switch { Place.Wall => item.Hang, Place.Ceiling => Shell.Height - item.Height, _ => 0 }, null));
        }

        foreach (var (piece, item) in known.Where(k => k.Item.Place == Place.Small))
        {
            var under = placed.Where(p => p.Item is { Place: Place.Floor, Top: > 0 } && p.Box.Holds(piece.X, piece.Y)).MaxBy(p => p.Item.Top);
            var held = Keep(piece, item);
            placed.Add(new Placed(held, item, BoxOf(held, item), under?.Item.Top ?? 0, under?.Piece.Id));
        }

        return placed;
    }

    private static Piece Keep(Piece piece, Item item)
    {
        var reach = BoxOf(piece, item).Reach;
        return piece with { X = Math.Clamp(piece.X, reach.X, Math.Max(reach.X, Shell.Width - reach.X)), Y = Math.Clamp(piece.Y, reach.Y, Math.Max(reach.Y, Shell.Depth - reach.Y)) };
    }

    // A piece that hangs is always flat against the nearest wall
    private static Piece OnWall(Piece piece, Item item)
    {
        var across = item.Width / 2d;
        var off = item.Depth / 2d;
        var walls = new[] { (Far: piece.Y, Turn: 0d), (Far: piece.X, Turn: 270d), (Far: Shell.Width - piece.X, Turn: 90d) };

        return walls.MinBy(w => w.Far).Turn switch
        {
            0d => piece with { Turn = 0, Y = off, X = Math.Clamp(piece.X, across, Shell.Width - across) },
            270d => piece with { Turn = 270, X = off, Y = Math.Clamp(piece.Y, across, Shell.Depth - across) },
            _ => piece with { Turn = 90, X = Shell.Width - off, Y = Math.Clamp(piece.Y, across, Shell.Depth - across) },
        };
    }

    private IEnumerable<Problem> FindProblems()
    {
        var things = Pieces.Where(p => p.Item.Place != Place.Rug).ToList();

        for (var i = 0; i < things.Count; i++)
        {
            for (var j = i + 1; j < things.Count; j++)
            {
                if (Clash(things[i], things[j]) != null)
                {
                    yield return new Problem($"The {things[i].Item.Name} and the {things[j].Item.Name} are in the same place", [things[i].Piece.Id, things[j].Piece.Id]);
                }
            }
        }

        foreach (var p in things.Where(p => p.Item.Place == Place.Small && p.On == null))
        {
            yield return new Problem($"The {p.Item.Name} needs something to stand on", [p.Piece.Id]);
        }

        foreach (var p in things)
        {
            if (OnDoor(p) is { } off && Far(off) > Slack)
            {
                yield return new Problem($"The {p.Item.Name} blocks the door", [p.Piece.Id]);
            }

            if (OnWindow(p) is { } away && Far(away) > Slack)
            {
                yield return new Problem($"The {p.Item.Name} covers the window", [p.Piece.Id]);
            }
        }

        foreach (var p in Unreachable())
        {
            yield return new Problem($"You can't get to the {p.Item.Name}", [p.Piece.Id]);
        }
    }

    private static double Far((double X, double Y) way) => Math.Sqrt(way.X * way.X + way.Y * way.Y);

    private (double X, double Y)? OnDoor(Placed p) => p.Item.Place is Place.Floor or Place.Wall && p.Bottom < Shell.DoorHeight ? p.Box.WayOff(DoorWay) : null;

    private static (double X, double Y)? OnWindow(Placed p) => p.Item.Place is Place.Floor or Place.Wall && p.Head > Shell.WindowSill + 20 && p.Bottom < Shell.WindowTop ? p.Box.WayOff(WindowPlace) : null;

    // The move that takes a off b, when they are at the same height and may not share the place
    private static (double X, double Y)? Clash(Placed a, Placed b)
    {
        if (a.On == b.Piece.Id || b.On == a.Piece.Id || a.Bottom >= b.Head - 1 || b.Bottom >= a.Head - 1)
        {
            return null;
        }

        var way = a.Box.WayOff(b.Box);
        var allowed = Tucked(a, b) || Tucked(b, a) ? TuckUnder : Slack;
        return way is { } w && Far(w) > allowed ? w : null;
    }

    private static bool Tucked(Placed seat, Placed table) => seat.Item.Tucks && table.Item is { Group: "Tables" or "Kitchen", Place: Place.Floor };

    // Walks the floor from the door in steps of a cell, keeping shoulders clear of the furniture
    private IEnumerable<Placed> Unreachable()
    {
        var solid = Pieces.Where(Solid).ToList();
        var wide = (int)(Shell.Width / Cell);
        var deep = (int)(Shell.Depth / Cell);
        var free = new bool[wide, deep];

        for (var i = 0; i < wide; i++)
        {
            for (var j = 0; j < deep; j++)
            {
                var (x, y) = ((i + 0.5) * Cell, (j + 0.5) * Cell);
                free[i, j] = x > Shoulder && x < Shell.Width - Shoulder && y > Shoulder && !solid.Any(p => !p.Item.Tucks && p.Box.DistanceTo(x, y) < Shoulder);
            }
        }

        var seen = new bool[wide, deep];
        var next = new Queue<(int I, int J)>();

        for (var i = 0; i < wide; i++)
        {
            for (var j = 0; j < deep; j++)
            {
                if (free[i, j] && DoorWay.Holds((i + 0.5) * Cell, (j + 0.5) * Cell))
                {
                    seen[i, j] = true;
                    next.Enqueue((i, j));
                }
            }
        }

        while (next.TryDequeue(out var at))
        {
            foreach (var (i, j) in new[] { (at.I + 1, at.J), (at.I - 1, at.J), (at.I, at.J + 1), (at.I, at.J - 1) })
            {
                if (i >= 0 && j >= 0 && i < wide && j < deep && free[i, j] && !seen[i, j])
                {
                    seen[i, j] = true;
                    next.Enqueue((i, j));
                }
            }
        }

        bool Reached(Placed p)
        {
            for (var i = 0; i < wide; i++)
            {
                for (var j = 0; j < deep; j++)
                {
                    if (seen[i, j] && p.Box.DistanceTo((i + 0.5) * Cell, (j + 0.5) * Cell) < ArmsLength)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        return solid.Where(p => p.Item.Use && !Reached(p));
    }

    /// <summary>The same pieces moved apart, off the door and window, and small things put on the nearest piece that can carry them.</summary>
    public IReadOnlyList<Piece> Tidied()
    {
        const int Rounds = 80;
        var pieces = Pieces.Select(p => p.Piece).ToList();

        for (var round = 0; round < Rounds; round++)
        {
            var placed = Stand(pieces);
            var moves = placed.ToDictionary(p => p.Piece.Id, _ => (X: 0d, Y: 0d));

            void Push(Placed p, (double X, double Y) way, double share) => moves[p.Piece.Id] = (moves[p.Piece.Id].X + way.X * share, moves[p.Piece.Id].Y + way.Y * share);

            foreach (var p in placed)
            {
                if (OnDoor(p) is { } offDoor)
                {
                    Push(p, offDoor, 1.05);
                }

                if (OnWindow(p) != null)
                {
                    // Sideways, so that it stays against the wall and doesn't end up in what stands before it
                    var right = p.Piece.X > WindowPlace.X;
                    var clear = WindowPlace.HalfWidth + p.Box.Reach.X;
                    Push(p, (WindowPlace.X + (right ? clear : -clear) - p.Piece.X, 0), 1.05);
                }

                if (p.Item.Place == Place.Small && p.On == null && placed.Where(o => o.Item is { Place: Place.Floor, Top: > 0 }).MinBy(o => o.Box.DistanceTo(p.Piece.X, p.Piece.Y)) is { } nearest)
                {
                    var spot = nearest.Box.Inside(p.Piece.X, p.Piece.Y);
                    var (x, y) = nearest.Box.Outside(Within(spot.Across, nearest.Box.HalfWidth - p.Box.HalfWidth), Within(spot.Front, nearest.Box.HalfDepth - p.Box.HalfDepth));
                    Push(p, (x - p.Piece.X, y - p.Piece.Y), 1);
                }
            }

            foreach (var (a, i) in placed.Select((a, i) => (a, i)).Where(x => x.a.Item.Place != Place.Rug))
            {
                foreach (var b in placed.Skip(i + 1).Where(b => b.Item.Place != Place.Rug))
                {
                    if (Clash(a, b) is { } way)
                    {
                        // The smaller of two gives way more
                        var (sizeA, sizeB) = (a.Item.Width * a.Item.Depth, b.Item.Width * b.Item.Depth);
                        var share = (double)sizeB / (sizeA + sizeB);
                        Push(a, way, share * 1.05);
                        Push(b, way, -(1 - share) * 1.05);
                    }
                }
            }

            if (moves.Values.All(m => Far(m) < 0.01))
            {
                break;
            }

            // What stands on a piece goes with it
            pieces = [.. placed.Select(p =>
            {
                var own = moves[p.Piece.Id];
                var carried = p.On != null ? moves[p.On] : default;
                return p.Piece with { X = p.Piece.X + own.X + carried.X, Y = p.Piece.Y + own.Y + carried.Y };
            })];
        }

        return [.. Stand(pieces).Select(p => p.Piece with { X = Math.Round(p.Piece.X, 1), Y = Math.Round(p.Piece.Y, 1) })];
    }

    private static double Within(double value, double limit) => limit <= 0 ? 0 : Math.Clamp(value, -limit, limit);

    /// <summary>One piece moved or turned, with whatever stands on it.</summary>
    public IReadOnlyList<Piece> Moved(string id, double x, double y, double turn)
    {
        if (Pieces.FirstOrDefault(p => p.Piece.Id == id) is not { } moving)
        {
            return [.. Pieces.Select(p => p.Piece)];
        }

        var held = Stand([moving.Piece with { X = x, Y = y, Turn = ((turn % 360) + 360) % 360 }])[0];

        return [.. Pieces.Select(p =>
        {
            if (p.Piece.Id == id)
            {
                return held.Piece;
            }

            if (p.On != id)
            {
                return p.Piece;
            }

            var spot = moving.Box.Inside(p.Piece.X, p.Piece.Y);
            var (carriedX, carriedY) = held.Box.Outside(spot.Across, spot.Front);
            return p.Piece with { X = carriedX, Y = carriedY, Turn = (p.Piece.Turn + held.Piece.Turn - moving.Piece.Turn + 360) % 360 };
        })];
    }

    /// <summary>Somewhere free for one more piece, as near the middle as there is room.</summary>
    public Piece Fit(Piece piece)
    {
        var item = Catalog.Of(piece);

        for (var far = 0; far < 240; far += 20)
        {
            for (var way = 0; way < 360; way += far == 0 ? 360 : 30)
            {
                var spot = piece with { X = Shell.Width / 2 + far * Math.Cos(way * Math.PI / 180), Y = Shell.Depth / 2 + far * Math.Sin(way * Math.PI / 180) };
                var placed = Stand([.. Pieces.Select(p => p.Piece), spot]).First(p => p.Piece.Id == piece.Id);

                if ((item.Place != Place.Small || placed.On != null) && OnDoor(placed) == null && OnWindow(placed) == null && (item.Place == Place.Rug || Pieces.All(p => p.Item.Place == Place.Rug || Clash(p, placed) == null)))
                {
                    return placed.Piece;
                }
            }
        }

        return piece with { X = Shell.Width / 2, Y = Shell.Depth / 2 };
    }
}
