/// <summary>Builds what the AI has described: checks it, sets the doors, puts the furniture where people still get past, and has <see cref="Proof"/> show that the job can be done unseen.</summary>
public static partial class Architect
{
    private const int MostProps = 9;

    /// <summary>A design that can't be built, with the reason for the next attempt.</summary>
    public sealed class RefusedException(Refusal why, string reason) : Exception(reason)
    {
        public Refusal Why { get; } = why;
    }

    /// <summary>Why a design can't be built.</summary>
    public enum Refusal
    {
        NoWayUnseen,
        RoomNotDescribed,
        TooFewRooms,
        FloorSize,
        UnevenRows,
        LetterOnTwoFloors,
        NotARectangle,
        RoomTooBig,
        NoRoomInFront,
        NoPlaceForStairs,
        NoWallForTheThing,
        NoGuards,
    }

    /// <returns>A building in which the job can certainly be done unseen.</returns>
    public static (Blueprint Blueprint, Proof.Found Found) Build(Design design, string id, int seed)
    {
        var blueprint = Draw(design, id, new Random(seed));

        // A building that is too well guarded gets fewer guards
        for (; ; blueprint = blueprint with { Guards = [.. blueprint.Guards.SkipLast(1)] })
        {
            if (Proof.Find(new Plan(blueprint)) is { } found)
            {
                return (blueprint, found);
            }

            if (blueprint.Guards.Count == 1)
            {
                throw new RefusedException(Refusal.NoWayUnseen, "There is no way through the building that the guards don't see. Use more rooms, fewer guards and longer routes.");
            }
        }
    }

    private static Blueprint Draw(Design design, string id, Random random)
    {
        var maps = design.UpperFloor.Count > 0 ? new[] { design.GroundFloor, design.UpperFloor } : [design.GroundFloor];
        CheckMaps(maps);

        var rooms = new List<Room>();

        for (var floor = 0; floor < maps.Length; floor++)
        {
            foreach (var letter in maps[floor].SelectMany(row => row).Where(c => c != '.').Distinct())
            {
                var written = design.Rooms.Find(r => r.Letter.Trim() == letter.ToString() && r.Floor == floor) ?? design.Rooms.Find(r => r.Letter.Trim() == letter.ToString());

                if (written == null)
                {
                    throw new RefusedException(Refusal.RoomNotDescribed, $"The room {letter} is in a map and is not described.");
                }

                rooms.Add(new Room(letter, floor, Words.Clean(written.Name, 24), Catalog.Grounds.Contains(written.Ground) ? written.Ground : "wood", Tone(written.GroundColor, "#A9764A"), Tone(written.WallColor, "#C98A5C"), written.IsLit));
            }
        }

        if (rooms.Count < 4 || rooms.GroupBy(r => (r.Floor, r.Name.ToLowerInvariant())).Any(g => g.Count() > 1 || g.Key.Item2.Length == 0))
        {
            throw new RefusedException(Refusal.TooFewRooms, "A building needs at least four rooms, each with a name of its own.");
        }

        var goal = rooms.Find(r => r.Letter.ToString() == design.GoalRoom.Trim()) ?? rooms[^1];
        var bare = new Blueprint(id, Words.Clean(design.Name, 40), design.Errand.Contains("fetch", StringComparison.OrdinalIgnoreCase) ? Errand.Fetch : Errand.Return,
            Catalog.Things.Contains(design.Thing) ? design.Thing : "letter", Words.Clean(design.ThingName, 60), Words.Sentences(design.Story, 190), Words.Clean(design.Task, 70),
            maps, rooms, Doors(maps, rooms, random), [], new Placed(goal.Floor, goal.Letter, "goal", 2, 0), [], new Placed(0, rooms[0].Letter, "stairs", 0, 0), null, [], [.. design.Chatter.Select(c => Words.Clean(c, 60)).Where(c => c.Length > 0).Take(8)]);

        return Furnish(bare, design, random);
    }

    private static void CheckMaps(IReadOnlyList<List<string>> maps)
    {
        var (rows, columns) = (maps[0].Count, maps[0].FirstOrDefault()?.Length ?? 0);

        if (rows is < 2 or > 4 || columns is < 2 or > 6 || rows * columns < 6)
        {
            throw new RefusedException(Refusal.FloorSize, "A floor has two to four rows and two to six columns.");
        }

        var letters = new HashSet<char>();

        foreach (var map in maps)
        {
            if (map.Count != rows || map.Any(row => row.Length != columns))
            {
                throw new RefusedException(Refusal.UnevenRows, "Every floor has the same number of rows, and every row has the same number of letters.");
            }

            foreach (var letter in map.SelectMany(row => row).Where(c => c != '.').Distinct())
            {
                if (!char.IsAsciiLetterOrDigit(letter) || !letters.Add(letter))
                {
                    throw new RefusedException(Refusal.LetterOnTwoFloors, $"The letter {letter} may only be used on one floor.");
                }

                var cells = Cells(map, letter);
                var (w, h) = (cells.Max(c => c.X) - cells.Min(c => c.X) + 1, cells.Max(c => c.Z) - cells.Min(c => c.Z) + 1);

                if (w * h != cells.Count)
                {
                    throw new RefusedException(Refusal.NotARectangle, $"The room {letter} is not a rectangle.");
                }

                if (w * h > 6)
                {
                    throw new RefusedException(Refusal.RoomTooBig, $"The room {letter} is too big: six cells at most.");
                }
            }
        }
    }

    private static List<(int X, int Z)> Cells(IReadOnlyList<string> map, char letter) =>
        [.. map.SelectMany((row, z) => row.Select((c, x) => (c, x, z))).Where(c => c.c == letter).Select(c => (c.x, c.z))];

    /// <summary>A door wherever two rooms touch, so there is always another way round, and two ways in from the garden.</summary>
    private static List<DoorPlan> Doors(IReadOnlyList<List<string>> maps, List<Room> rooms, Random random)
    {
        var doors = new List<DoorPlan>();

        for (var floor = 0; floor < maps.Count; floor++)
        {
            var map = maps[floor];
            var pairs = new HashSet<(char, char)>();

            for (var z = 0; z < map.Count; z++)
            {
                for (var x = 0; x < map[0].Length; x++)
                {
                    foreach (var (nx, nz) in new[] { (x + 1, z), (x, z + 1) })
                    {
                        if (nx < map[0].Length && nz < map.Count && map[z][x] != map[nz][nx] && map[z][x] != '.' && map[nz][nx] != '.' && !pairs.Contains((map[nz][nx], map[z][x])) && pairs.Add((map[z][x], map[nz][nx])))
                        {
                            doors.Add(new DoorPlan(floor, map[z][x], map[nz][nx], random.NextSingle() < 0.35f ? DoorKind.Arch : DoorKind.Door, 0.3f + random.NextSingle() * 0.4f));
                        }
                    }
                }
            }
        }

        var bottom = maps[0][^1].Where(c => c != '.').Distinct().ToArray();
        var top = maps[0][0].Where(c => c != '.' && !bottom.Contains(c)).Distinct().ToArray();

        if (bottom.Length == 0)
        {
            throw new RefusedException(Refusal.NoRoomInFront, "The last row of the ground floor needs a room.");
        }

        doors.Add(new DoorPlan(0, bottom[^1], '.', DoorKind.Locked));
        var back = top.Length > 0 ? top[0] : bottom[0];

        if (back != bottom[^1])
        {
            doors.Add(new DoorPlan(0, back, '.', DoorKind.Door));
        }
        else
        {
            doors[^1] = doors[^1] with { Kind = DoorKind.Door };
        }

        return doors;
    }

    private static Blueprint Furnish(Blueprint bare, Design design, Random random)
    {
        var plan = new Plan(bare);
        var spaces = bare.Rooms.Select((_, i) => new Space(plan, i)).ToArray();
        var props = new List<Placed>();

        // First what the job needs, then what is only there to be seen
        var stairs = bare.Stairs;
        Placed? lift = null;

        if (bare.Maps.Count > 1)
        {
            var ways = Shafts(plan, spaces).OrderBy(_ => random.Next()).ToList();

            if (ways.Count == 0)
            {
                throw new RefusedException(Refusal.NoPlaceForStairs, "The upper floor has no room above a room of the ground floor, so there is no place for stairs.");
            }

            stairs = Take(ways[0], "stairs");
            var others = ways.Where(w => w.Low.Room != ways[0].Low.Room).ToList();
            lift = others.Count > 0 ? Take(others[0], "lift") : null;
        }

        var goalRoom = plan.IndexOf(bare.Goal.Floor, bare.Goal.Room);
        var goal = spaces[goalRoom].PutAtWall("painting", random, isGoal: true) ?? throw new RefusedException(Refusal.NoWallForTheThing, $"{bare.Rooms[goalRoom].Name} has no wall for the thing. Make it bigger.");
        var items = new List<Placed>();

        foreach (var item in design.Items.Where(Catalog.Items.ContainsKey).Distinct().Take(3))
        {
            var free = Enumerable.Range(0, spaces.Length).Where(i => i != goalRoom).OrderBy(i => (bare.Rooms[i].Floor, random.Next())).Skip(items.Count).FirstOrDefault();

            if (spaces[free].PutLoose(random) is { } at)
            {
                items.Add(at with { Kind = item });
            }
        }

        for (var i = 0; i < spaces.Length; i++)
        {
            var written = design.Rooms.Find(r => r.Letter.Trim() == bare.Rooms[i].Letter.ToString())!;
            var (_, _, w, d) = plan.AreaOf(i);
            props.Add(new Placed(bare.Rooms[i].Floor, bare.Rooms[i].Letter, "pendant", w / 2, d / 2));

            // A long room needs more than one lamp
            if (w > 10 || d > 10)
            {
                props[^1] = props[^1] with { X = w > 10 ? 3 : w / 2, Z = d > 10 ? 3 : d / 2 };
                props.Add(props[^1] with { X = w > 10 ? w - 4 : w / 2, Z = d > 10 ? d - 4 : d / 2 });
            }

            foreach (var kind in written.Props.Select(p => p.Trim().ToLowerInvariant()).Where(k => Catalog.Forms.ContainsKey(k) && k is not ("pendant" or "stairs" or "lift")).Take(MostProps))
            {
                if ((Catalog.Of(kind).AtWall ? spaces[i].PutAtWall(kind, random) : spaces[i].PutFree(kind, random)) is { } placed)
                {
                    props.Add(placed);
                }
            }
        }

        AddGarden(plan, props);
        var furnished = bare with { Stairs = stairs, Lift = lift, Goal = goal with { Kind = design.Thing }, Items = items, Props = props };
        return furnished with { Guards = Guards(new Plan(furnished), design, random) };

        Placed Take((Placed Low, Placed High) way, string kind)
        {
            spaces[plan.IndexOf(0, way.Low.Room)].Block(way.Low.X, way.Low.Z);
            spaces[plan.IndexOf(1, way.High.Room)].Block(way.High.X, way.High.Z);
            return way.Low with { Kind = kind };
        }
    }

    /// <summary>Squares that are free on both floors, for stairs and a lift.</summary>
    private static IEnumerable<(Placed Low, Placed High)> Shafts(Plan plan, Space[] spaces)
    {
        for (var low = 0; low < spaces.Length; low++)
        {
            for (var high = 0; high < spaces.Length; high++)
            {
                if (plan.Blueprint.Rooms[low].Floor != 0 || plan.Blueprint.Rooms[high].Floor != 1)
                {
                    continue;
                }

                var (a, b) = (plan.AreaOf(low), plan.AreaOf(high));

                for (var z = Math.Max(a.Z, b.Z); z < Math.Min(a.Z + a.D, b.Z + b.D); z++)
                {
                    for (var x = Math.Max(a.X, b.X); x < Math.Min(a.X + a.W, b.X + b.W); x++)
                    {
                        if (spaces[low].CanTake(x - a.X, z - a.Z, 1, 1) && spaces[high].CanTake(x - b.X, z - b.Z, 1, 1))
                        {
                            yield return (new Placed(0, plan.Blueprint.Rooms[low].Letter, "stairs", x - a.X, z - a.Z), new Placed(1, plan.Blueprint.Rooms[high].Letter, "stairs", x - b.X, z - b.Z));
                        }
                    }
                }
            }
        }
    }

    private static List<GuardCard> Guards(Plan plan, Design design, Random random)
    {
        var guards = new List<GuardCard>();
        var voices = Catalog.Voices.Keys.ToList();

        foreach (var written in design.Guards.Where(g => g.Name.Trim().Length > 0).Take(3))
        {
            var floor = Math.Clamp(written.Floor, 0, plan.Floors - 1);
            var letters = written.Rooms.Select(r => r.Trim()).Where(r => r.Length == 1 && plan.IndexOf(floor, r[0]) >= 0).Select(r => r[0]).Distinct().Take(5).ToList();

            if (letters.Count < 2)
            {
                letters = [.. plan.Blueprint.Rooms.Where(r => r.Floor == floor).OrderBy(_ => random.Next()).Take(4).Select(r => r.Letter)];
            }

            var stops = letters.Select(letter =>
            {
                var (x, z, w, d) = plan.AreaOf(plan.IndexOf(floor, letter));
                var spot = plan.NearestOpen(new Spot(floor, x + 1.5f + random.NextSingle() * (w - 3), z + 1.5f + random.NextSingle() * (d - 3)));
                return new Stop(letter, (int)spot.X - x, (int)spot.Z - z, 2.5f + random.NextSingle() * 2);
            }).ToList();

            var voice = voices.Contains(written.Voice.Trim()) ? written.Voice.Trim() : voices[0];
            voices.Remove(voice);
            guards.Add(new GuardCard(Words.Clean(written.Name, 16), floor, voice, Catalog.Shapes.Contains(written.Shape) ? written.Shape : "round", Tone(written.Coat, "#3F6FB5"), Math.Clamp(written.Trust, 0, 9), Words.Clean(written.Character, 260), Words.Clean(written.Knows, 400), stops));
        }

        if (guards.Count == 0)
        {
            throw new RefusedException(Refusal.NoGuards, "The building has no guards.");
        }

        return guards;
    }

    private static void AddGarden(Plan plan, List<Placed> props)
    {
        // The corners of the garden and the way along the front, away from the bicycle
        foreach (var (kind, x, z) in new[] { ("tree", 1, 2), ("tree", plan.Width - 2, 3), ("tree", 2, plan.Depth / 2), ("tree", plan.Width - 3, plan.Depth - 9), ("lantern", plan.Width / 2 - 3, plan.Depth - 3), ("lantern", plan.Width / 2 + 4, plan.Depth - 3), ("lantern", 2, 6), ("bench", plan.Width / 2, plan.Depth - 2) })
        {
            props.Add(new Placed(0, '.', kind, x, z, kind == "bench" ? 2 : 0));
        }
    }

    /// <summary>A colour that lamplight can show: neither black nor white.</summary>
    private static string Tone(string hex, string otherwise)
    {
        if (!Hex().IsMatch(hex))
        {
            return otherwise;
        }

        var parts = Enumerable.Range(0, 3).Select(i => Convert.ToInt32(hex.Substring(1 + i * 2, 2), 16) / 255.0).ToArray();
        var light = (parts.Max() + parts.Min()) / 2;
        var by = light < 0.32 ? 0.32 / Math.Max(light, 0.05) : light > 0.74 ? 0.74 / light : 1;
        return "#" + string.Concat(parts.Select(p => ((int)Math.Round(Math.Clamp((p + (light < 0.05 ? 0.05 : 0)) * by, 0, 1) * 255)).ToString("X2")));
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex Hex();

    /// <summary>The floor of one room while it is furnished. What is put down never cuts a door off from another.</summary>
    private sealed class Space
    {
        private readonly int _w;
        private readonly int _d;
        private readonly bool[,] _isTaken;
        private readonly bool[,] _isKept;
        private readonly bool[,] _hasPicture;
        private readonly Room _room;
        private readonly List<(int X, int Z)> _ways = [];

        public Space(Plan plan, int room)
        {
            _room = plan.Blueprint.Rooms[room];
            var (left, top, w, d) = plan.AreaOf(room);
            (_w, _d) = (w, d);
            _isTaken = new bool[w, d];
            _isKept = new bool[w, d];
            _hasPicture = new bool[w, d];

            foreach (var door in plan.Doors.Where(p => p.From == room || p.To == room))
            {
                foreach (var side in new[] { -0.5f, 0.5f })
                {
                    foreach (var aside in door.Kind == DoorKind.Arch ? [-1.5f, -0.5f, 0.5f, 1.5f] : new[] { -1f, 0f, 1f })
                    {
                        var (x, z) = door.AlongX ? (door.X + aside, door.Z + side) : (door.X + side, door.Z + aside);
                        var (ix, iz) = ((int)MathF.Floor(x) - left, (int)MathF.Floor(z) - top);

                        if (ix >= 0 && iz >= 0 && ix < w && iz < d)
                        {
                            // The switch is beside the door, so that stays free too
                            _isKept[ix, iz] = true;

                            if (MathF.Abs(aside) < 0.6f)
                            {
                                _ways.Add((ix, iz));
                            }
                        }
                    }
                }
            }
        }

        public void Block(int x, int z) => _isTaken[x, z] = true;

        public bool CanTake(int x, int z, int w, int d)
        {
            for (var i = 0; i < w * d; i++)
            {
                var (ix, iz) = (x + i % w, z + i / w);

                if (ix < 0 || iz < 0 || ix >= _w || iz >= _d || _isTaken[ix, iz] || _isKept[ix, iz])
                {
                    return false;
                }
            }

            return IsWholeWithout(x, z, w, d);
        }

        public Placed? PutAtWall(string kind, Random random, bool isGoal = false)
        {
            var form = Catalog.Of(kind);
            var spots = new List<(int X, int Z, int Turn)>();

            for (var x = 0; x <= _w - form.W; x++)
            {
                // The north wall is the one that is seen best
                spots.Add((x, 0, 0));
                spots.Add((x, 0, 0));
                spots.Add((x, _d - form.D, 2));
            }

            for (var z = 0; z <= _d - form.W; z++)
            {
                spots.Add((_w - form.D, z, 1));
                spots.Add((0, z, 3));
            }

            foreach (var (x, z, turn) in spots.Where(s => !isGoal || s.Turn == 0).OrderBy(_ => random.Next()))
            {
                var (w, d) = turn % 2 == 0 ? (form.W, form.D) : (form.D, form.W);

                if (!CanTake(x, z, w, d) || HasPicture(x, z, w, d))
                {
                    continue;
                }

                Mark(form.Block == global::Block.None ? _hasPicture : _isTaken, x, z, w, d);

                if (isGoal)
                {
                    // Somebody has to stand before it
                    Mark(_isKept, x, z, w, d);
                    _ways.Add((x, z));
                    return new Placed(_room.Floor, _room.Letter, kind, x, z);
                }

                return new Placed(_room.Floor, _room.Letter, kind, x, z, turn);
            }

            return null;
        }

        public Placed? PutFree(string kind, Random random)
        {
            var form = Catalog.Of(kind);
            var turn = form.W <= _w && form.D <= _d ? 0 : 1;
            var (w, d) = turn == 0 ? (form.W, form.D) : (form.D, form.W);
            var spots = Enumerable.Range(0, _w * _d).Select(i => (X: i % _w, Z: i / _w)).Where(s => s.X + w <= _w && s.Z + d <= _d);

            // Big things in the middle, small things anywhere
            var isBig = w * d >= 4;
            spots = isBig ? spots.OrderBy(s => Math.Abs(s.X + w / 2f - _w / 2f) + Math.Abs(s.Z + d / 2f - _d / 2f) + random.NextSingle()) : spots.OrderBy(_ => random.Next());

            foreach (var (x, z) in spots)
            {
                if (form.Block == global::Block.None)
                {
                    return new Placed(_room.Floor, _room.Letter, kind, x, z, turn);
                }

                if (CanTake(x, z, w, d) && !HasPicture(x, z, w, d))
                {
                    Mark(_isTaken, x, z, w, d);
                    return new Placed(_room.Floor, _room.Letter, kind, x, z, turn);
                }
            }

            return null;
        }

        /// <summary>A free square that stays free, for something to pick up.</summary>
        public Placed? PutLoose(Random random)
        {
            foreach (var square in Enumerable.Range(0, _w * _d).OrderBy(_ => random.Next()))
            {
                var (x, z) = (square % _w, square / _w);

                if (!_isTaken[x, z] && !_isKept[x, z])
                {
                    _isKept[x, z] = true;
                    _ways.Add((x, z));
                    return new Placed(_room.Floor, _room.Letter, "", x, z);
                }
            }

            return null;
        }

        private bool HasPicture(int x, int z, int w, int d) => Enumerable.Range(0, w * d).Any(i => _hasPicture[x + i % w, z + i / w]);

        private static void Mark(bool[,] marks, int x, int z, int w, int d)
        {
            for (var i = 0; i < w * d; i++)
            {
                marks[x + i % w, z + i / w] = true;
            }
        }

        /// <summary>Whether every free square of the room can still be reached from every other.</summary>
        private bool IsWholeWithout(int x, int z, int w, int d)
        {
            var isFree = new bool[_w, _d];
            var count = 0;
            (int X, int Z) first = (-1, -1);

            for (var i = 0; i < _w * _d; i++)
            {
                var (ix, iz) = (i % _w, i / _w);

                if (!_isTaken[ix, iz] && !(ix >= x && ix < x + w && iz >= z && iz < z + d))
                {
                    isFree[ix, iz] = true;
                    count++;
                    first = (ix, iz);
                }
            }

            if (count == 0 || _ways.Any(way => !isFree[way.X, way.Z]))
            {
                return false;
            }

            var open = new Queue<(int X, int Z)>([first]);
            isFree[first.X, first.Z] = false;

            while (open.TryDequeue(out var at))
            {
                count--;

                foreach (var (nx, nz) in new[] { (at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1) })
                {
                    if (nx >= 0 && nz >= 0 && nx < _w && nz < _d && isFree[nx, nz])
                    {
                        isFree[nx, nz] = false;
                        open.Enqueue((nx, nz));
                    }
                }
            }

            return count == 0;
        }
    }
}
