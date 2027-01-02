/// <summary>A door in a wall. X and Z are its middle.</summary>
/// <param name="AlongX">The wall it is in runs from west to east.</param>
public sealed record Door(int Floor, float X, float Z, bool AlongX, DoorKind Kind, int From, int To)
{
    public Spot Spot => new(Floor, X, Z);
}

public sealed record Prop(string Kind, int Floor, float X, float Z, int Turn, float W, float D, int Room, string? Color);

public sealed record Light(int Floor, float X, float Z, float Reach, int Room, string Color);

public enum UseKind
{
    Goal,
    Item,
    Switch,
    Lock,
    Stairs,
    Lift,
    Hide,
    Leave,
}

/// <summary>Something the sneaker can use when they stand beside it.</summary>
/// <param name="Target">The door, room or item it is about.</param>
public sealed record Use(UseKind Kind, Spot Spot, int Target = 0, string Name = "");

/// <summary>A building as squares of one metre with walls between them. It answers what is in the way, who sees what, and how to walk.</summary>
public sealed class Plan
{
    public const int Cell = 5;

    /// <summary>Metres of garden around the house.</summary>
    public const int Garden = 5;

    public const float Radius = 0.27f;
    public const int Outside = -1;

    private const int Wall = 1;
    private const int Window = 2;
    private const int FirstDoor = 10;

    private readonly int[][] _rooms;
    private readonly Block[][] _blocks;

    // What is on the north and the west side of each square: 0, a wall, a window or a door
    private readonly int[][] _north;
    private readonly int[][] _west;
    private readonly List<Door> _doors = [];
    private readonly List<Prop> _props = [];
    private readonly List<Light> _lights = [];
    private readonly List<Use> _uses = [];

    public Plan(Blueprint blueprint)
    {
        Blueprint = blueprint;
        Floors = blueprint.Maps.Count;
        Width = blueprint.Maps[0][0].Length * Cell + Garden * 2;
        Depth = blueprint.Maps[0].Count * Cell + Garden * 2;
        _rooms = [.. Enumerable.Range(0, Floors).Select(LayRooms)];
        _blocks = [.. Enumerable.Range(0, Floors).Select(_ => new Block[Width * Depth])];
        _north = [.. Enumerable.Range(0, Floors).Select(_ => new int[Width * (Depth + 1)])];
        _west = [.. Enumerable.Range(0, Floors).Select(_ => new int[(Width + 1) * Depth])];

        for (var floor = 0; floor < Floors; floor++)
        {
            RaiseWalls(floor);
        }

        foreach (var door in blueprint.Doors)
        {
            Cut(door);
        }

        foreach (var placed in blueprint.Props)
        {
            Put(placed);
        }

        AddWaysUp();
        AddUses();
        Start = StartBeside();
        _uses.Add(new Use(UseKind.Leave, Start));
    }

    public Blueprint Blueprint { get; }
    public int Floors { get; }
    public int Width { get; }
    public int Depth { get; }
    public IReadOnlyList<Door> Doors => _doors;
    public IReadOnlyList<Prop> Props => _props;
    public IReadOnlyList<Light> Lights => _lights;
    public IReadOnlyList<Use> Uses => _uses;

    /// <summary>Beside the bicycle, where the job begins and ends.</summary>
    public Spot Start { get; }

    public Use Goal => _uses.First(u => u.Kind == UseKind.Goal);

    /// <summary>For the browser, which draws the building: the room of each square, and the walls.</summary>
    public (int[] Rooms, int[] North, int[] West) Squares(int floor) => (_rooms[floor], _north[floor], _west[floor]);

    public int RoomAt(Spot spot) => RoomAt(spot.Floor, (int)MathF.Floor(spot.X), (int)MathF.Floor(spot.Z));

    public string NameOf(int room) => room == Outside ? "the garden" : Blueprint.Rooms[room].Name;

    public Block BlockAt(int floor, int x, int z) => IsOnMap(x, z) ? _blocks[floor][z * Width + x] : Block.Tall;

    /// <summary>Whether somebody can stand on a square: upstairs there is no garden.</summary>
    public bool IsOpen(int floor, int x, int z) => IsOnMap(x, z) && (floor == 0 || RoomAt(floor, x, z) != Outside) && BlockAt(floor, x, z) == Block.None;

    /// <summary>Middle of a square in a room, counted from the room's north-west corner.</summary>
    public Spot Inside(int floor, char room, int x, int z)
    {
        var (left, top, _, _) = AreaOf(IndexOf(floor, room));
        return new Spot(floor, left + x + 0.5f, top + z + 0.5f);
    }

    /// <summary>The squares of a room: the first in each direction, and how many.</summary>
    public (int X, int Z, int W, int D) AreaOf(int room)
    {
        var floor = Blueprint.Rooms[room].Floor;
        var squares = Enumerable.Range(0, Width * Depth).Where(i => _rooms[floor][i] == room).ToArray();
        var (left, right) = (squares.Min(i => i % Width), squares.Max(i => i % Width));
        var (top, bottom) = (squares[0] / Width, squares[^1] / Width);
        return (left, top, right - left + 1, bottom - top + 1);
    }

    public int IndexOf(int floor, char letter)
    {
        for (var i = 0; i < Blueprint.Rooms.Count; i++)
        {
            if (Blueprint.Rooms[i].Floor == floor && Blueprint.Rooms[i].Letter == letter)
            {
                return i;
            }
        }

        return Outside;
    }

    /// <summary>Whether a straight line passes no wall, no closed door and nothing tall.</summary>
    /// <param name="isOpen">Whether a door, by its number, lets the line through.</param>
    public bool Sees(Spot from, Spot to, Func<int, bool> isOpen) => from.Floor == to.Floor && Travel(from, to, isOpen, Block.Tall);

    /// <summary>Whether somebody can go straight from one spot to another.</summary>
    public bool Walks(Spot from, Spot to, Func<int, bool> isOpen) => from.Floor == to.Floor && Travel(from, to, isOpen, Block.Low);

    /// <summary>The squares to walk through, or null when there is no way. The first one is after the start.</summary>
    /// <param name="throughLocks">Guards have keys.</param>
    public IReadOnlyList<Spot>? WayTo(Spot from, Spot to, bool throughLocks)
    {
        var floor = from.Floor;
        var (start, goal) = (SquareOf(from), SquareOf(to));

        if (from.Floor != to.Floor || start < 0 || goal < 0)
        {
            return null;
        }

        var before = new int[Width * Depth];
        Array.Fill(before, -1);
        before[start] = start;
        var queue = new Queue<int>([start]);

        while (queue.Count > 0 && before[goal] < 0)
        {
            var at = queue.Dequeue();

            foreach (var next in StepsFrom(floor, at, throughLocks))
            {
                if (before[next] < 0)
                {
                    before[next] = at;
                    queue.Enqueue(next);
                }
            }
        }

        if (before[goal] < 0)
        {
            return null;
        }

        var way = new List<Spot>();

        for (var at = goal; at != start; at = before[at])
        {
            way.Add(MiddleOf(floor, at));
        }

        way.Reverse();
        return Straighten(from, way);
    }

    /// <summary>The squares beside one that can be walked to, and never through a corner.</summary>
    public IEnumerable<int> StepsFrom(int floor, int square, bool throughLocks)
    {
        var (x, z) = (square % Width, square / Width);

        if (Opens(EdgeNorth(floor, x, z)) && IsOpen(floor, x, z - 1))
        {
            yield return square - Width;
        }

        if (Opens(EdgeNorth(floor, x, z + 1)) && IsOpen(floor, x, z + 1))
        {
            yield return square + Width;
        }

        if (Opens(EdgeWest(floor, x, z)) && IsOpen(floor, x - 1, z))
        {
            yield return square - 1;
        }

        if (Opens(EdgeWest(floor, x + 1, z)) && IsOpen(floor, x + 1, z))
        {
            yield return square + 1;
        }

        bool Opens(int edge) => edge == 0 || edge >= FirstDoor && (throughLocks || _doors[edge - FirstDoor].Kind != DoorKind.Locked);
    }

    /// <summary>The number of the door between two squares beside each other, or -1.</summary>
    public int DoorBetween(int floor, int a, int b)
    {
        var (low, high) = (Math.Min(a, b), Math.Max(a, b));
        var edge = high - low == 1 ? EdgeWest(floor, high % Width, high / Width) : EdgeNorth(floor, high % Width, high / Width);
        return edge - FirstDoor;
    }

    public int SquareOf(Spot spot) => IsOnMap((int)MathF.Floor(spot.X), (int)MathF.Floor(spot.Z)) ? (int)MathF.Floor(spot.Z) * Width + (int)MathF.Floor(spot.X) : -1;

    public Spot MiddleOf(int floor, int square) => new(floor, square % Width + 0.5f, square / Width + 0.5f);

    /// <summary>How light it is somewhere, 0 to 1.</summary>
    /// <param name="isLit">Whether the lamps of a room, by its number, are on.</param>
    public float LightAt(Spot spot, Func<int, bool> isLit, Func<int, bool> isOpen)
    {
        // Moonlight outside is weaker than any lamp, and inside there is hardly any
        var light = RoomAt(spot) == Outside ? 0.16f : 0.06f;

        foreach (var lamp in _lights)
        {
            var from = new Spot(lamp.Floor, lamp.X, lamp.Z);

            if (lamp.Floor == spot.Floor && isLit(lamp.Room) && from.To(spot) < lamp.Reach && Sees(from, spot, isOpen))
            {
                var near = 1 - from.To(spot) / lamp.Reach;
                light += near * (2 - near);
            }
        }

        return Math.Min(1, light);
    }

    /// <summary>An open square that is as near as possible to another. Of equals it is the southern one, where the prop hides nobody from the camera.</summary>
    public Spot NearestOpen(Spot spot)
    {
        var best = spot;
        var bestFar = float.MaxValue;

        for (var i = 0; i < Width * Depth; i++)
        {
            var middle = MiddleOf(spot.Floor, i);

            if (IsOpen(spot.Floor, i % Width, i / Width) && RoomAt(middle) == RoomAt(spot) && middle.To(spot) <= bestFar + 0.001f)
            {
                (best, bestFar) = (middle, middle.To(spot));
            }
        }

        return best;
    }

    private bool IsOnMap(int x, int z) => x >= 0 && z >= 0 && x < Width && z < Depth;

    private int RoomAt(int floor, int x, int z) => IsOnMap(x, z) ? _rooms[floor][z * Width + x] : Outside;

    private int EdgeNorth(int floor, int x, int z) => x < 0 || x >= Width || z <= 0 || z >= Depth ? Wall : _north[floor][z * Width + x];

    private int EdgeWest(int floor, int x, int z) => z < 0 || z >= Depth || x <= 0 || x >= Width ? Wall : _west[floor][z * (Width + 1) + x];

    private int[] LayRooms(int floor)
    {
        var rooms = new int[Width * Depth];
        Array.Fill(rooms, Outside);
        var map = Blueprint.Maps[floor];

        for (var z = 0; z < map.Count * Cell; z++)
        {
            for (var x = 0; x < map[0].Length * Cell; x++)
            {
                rooms[(z + Garden) * Width + x + Garden] = IndexOf(floor, map[z / Cell][x / Cell]);
            }
        }

        return rooms;
    }

    private void RaiseWalls(int floor)
    {
        for (var z = 1; z < Depth; z++)
        {
            for (var x = 1; x < Width; x++)
            {
                var (here, north, west) = (RoomAt(floor, x, z), RoomAt(floor, x, z - 1), RoomAt(floor, x - 1, z));

                // Two windows to a cell, away from the corners
                var isPane = (x - Garden) % Cell is 1 or 3;
                var isPaneDown = (z - Garden) % Cell is 1 or 3;
                _north[floor][z * Width + x] = here == north ? 0 : (here == Outside || north == Outside) && isPane ? Window : Wall;
                _west[floor][z * (Width + 1) + x] = here == west ? 0 : (here == Outside || west == Outside) && isPaneDown ? Window : Wall;
            }
        }
    }

    private void Cut(DoorPlan plan)
    {
        var (floor, from, to) = (plan.Floor, IndexOf(plan.Floor, plan.From), IndexOf(plan.Floor, plan.To));

        // Edges between the two rooms, along the longer of the walls that they share
        var along = new List<(int X, int Z)>();
        var down = new List<(int X, int Z)>();

        for (var z = 1; z < Depth; z++)
        {
            for (var x = 1; x < Width; x++)
            {
                var here = RoomAt(floor, x, z);

                if (Joins(here, RoomAt(floor, x, z - 1)))
                {
                    along.Add((x, z));
                }

                if (Joins(here, RoomAt(floor, x - 1, z)))
                {
                    down.Add((x, z));
                }
            }
        }

        // Against the garden there can be walls on several sides: At below 0 means the one further north or west
        var isAlong = along.Count >= down.Count;
        var all = isAlong ? along : down;

        if (all.Count == 0)
        {
            throw new InvalidDataException($"{plan.From} and {plan.To} on floor {floor} share no wall");
        }

        var line = isAlong ? all.GroupBy(e => e.Z).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().OrderBy(e => e.X).ToList() : all.GroupBy(e => e.X).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().OrderBy(e => e.Z).ToList();
        var width = plan.Kind == DoorKind.Arch ? 2 : 1;
        var first = Math.Clamp((int)MathF.Round(plan.At * line.Count - width / 2f), 1, Math.Max(1, line.Count - width - 1));
        var number = _doors.Count + FirstDoor;

        for (var i = first; i < first + width; i++)
        {
            var (x, z) = line[i];

            if (isAlong)
            {
                _north[floor][z * Width + x] = number;
            }
            else
            {
                _west[floor][z * (Width + 1) + x] = number;
            }
        }

        var middle = first + width / 2f;
        _doors.Add(isAlong
            ? new Door(floor, line[0].X + middle, line[0].Z, true, plan.Kind, from, to)
            : new Door(floor, line[0].X, line[0].Z + middle, false, plan.Kind, from, to));

        bool Joins(int a, int b) => a != b && (a == from && b == to || a == to && b == from);
    }

    private void Put(Placed placed)
    {
        var form = Catalog.Of(placed.Kind);
        var room = IndexOf(placed.Floor, placed.Room);
        var (left, top) = room == Outside ? (0, 0) : (AreaOf(room).X, AreaOf(room).Z);
        var (w, d) = placed.Turn % 2 == 0 ? (form.W, form.D) : (form.D, form.W);
        var (x, z) = (left + placed.X, top + placed.Z);

        if (form.Block != Block.None)
        {
            for (var i = 0; i < w * d; i++)
            {
                if (IsOnMap(x + i % w, z + i / w))
                {
                    _blocks[placed.Floor][(z + i / w) * Width + x + i % w] = form.Block;
                }
            }
        }

        var prop = new Prop(placed.Kind, placed.Floor, x + w / 2f, z + d / 2f, placed.Turn, w, d, room, placed.Color);
        _props.Add(prop);

        if (form.Light > 0)
        {
            _lights.Add(new Light(placed.Floor, prop.X, prop.Z, form.Light, room, room == Outside ? "#FFC48A" : Blueprint.Rooms[room].LampColor));
        }

        if (form.Hides)
        {
            _uses.Add(new Use(UseKind.Hide, new Spot(placed.Floor, prop.X, prop.Z), _props.Count - 1));
        }
    }

    /// <summary>The stairs and the lift, which are at the same place on every floor.</summary>
    private void AddWaysUp()
    {
        foreach (var way in new[] { Blueprint.Stairs, Blueprint.Lift })
        {
            for (var floor = 0; way != null && floor < Floors && Floors > 1; floor++)
            {
                var spot = Inside(way.Floor, way.Room, way.X, way.Z) with { Floor = floor };
                _blocks[floor][SquareOf(spot)] = Catalog.Of(way.Kind).Block;
                _props.Add(new Prop(way.Kind, floor, spot.X, spot.Z, way.Turn, 1, 1, RoomAt(spot), null));
                _uses.Add(new Use(way == Blueprint.Lift ? UseKind.Lift : UseKind.Stairs, spot));
            }
        }
    }

    private void AddUses()
    {
        var goal = Blueprint.Goal;
        _uses.Add(new Use(UseKind.Goal, Inside(goal.Floor, goal.Room, goal.X, goal.Z)));

        foreach (var item in Blueprint.Items)
        {
            _uses.Add(new Use(UseKind.Item, Inside(item.Floor, item.Room, item.X, item.Z), Name: item.Kind));
        }

        for (var i = 0; i < _doors.Count; i++)
        {
            if (_doors[i].Kind == DoorKind.Locked)
            {
                _uses.Add(new Use(UseKind.Lock, _doors[i].Spot, i));
            }
        }

        // A switch is on the wall beside the first door of each room that has lamps
        for (var room = 0; room < Blueprint.Rooms.Count; room++)
        {
            if (_lights.Any(l => l.Room == room) && SwitchOf(room) is { } spot)
            {
                _uses.Add(new Use(UseKind.Switch, spot, room));
            }
        }
    }

    private Spot? SwitchOf(int room)
    {
        var taken = _uses.Select(u => u.Spot).ToArray();

        foreach (var door in _doors.Where(d => d.From == room || d.To == room))
        {
            foreach (var side in new[] { 1, -1 })
            {
                foreach (var inward in new[] { 0.5f, -0.5f })
                {
                    var aside = door.Kind == DoorKind.Arch ? 1.5f : 1f;
                    var spot = door.AlongX ? new Spot(door.Floor, door.X + side * aside, door.Z + inward) : new Spot(door.Floor, door.X + inward, door.Z + side * aside);

                    if (RoomAt(spot) == room && IsOpen(spot.Floor, (int)spot.X, (int)spot.Z) && taken.All(t => t.Floor != spot.Floor || t.To(spot) > 0.9f))
                    {
                        return spot;
                    }
                }
            }
        }

        return null;
    }

    private Spot StartBeside()
    {
        // In the corner of the garden that is nearest to an unlocked door
        var way = _doors.Where(d => d.Floor == 0 && (d.From == Outside || d.To == Outside)).OrderBy(d => d.Kind == DoorKind.Locked).First();
        var corners = new[] { new Spot(0, 2.5f, Depth - 2.5f), new Spot(0, Width - 2.5f, Depth - 2.5f) };
        return corners.MinBy(c => c.To(way.Spot));
    }

    /// <summary>Goes from square to square along a line.</summary>
    private bool Travel(Spot from, Spot to, Func<int, bool> isOpen, Block stops)
    {
        var (x, z) = ((int)MathF.Floor(from.X), (int)MathF.Floor(from.Z));
        var (endX, endZ) = ((int)MathF.Floor(to.X), (int)MathF.Floor(to.Z));
        var (dx, dz) = (to.X - from.X, to.Z - from.Z);
        var (stepX, stepZ) = (MathF.Sign(dx), MathF.Sign(dz));
        var acrossX = dx == 0 ? float.MaxValue : MathF.Abs(1 / dx);
        var acrossZ = dz == 0 ? float.MaxValue : MathF.Abs(1 / dz);
        var nextX = dx == 0 ? float.MaxValue : (dx > 0 ? x + 1 - from.X : from.X - x) * acrossX;
        var nextZ = dz == 0 ? float.MaxValue : (dz > 0 ? z + 1 - from.Z : from.Z - z) * acrossZ;

        for (var guard = 0; (x != endX || z != endZ) && guard < 200; guard++)
        {
            int edge;

            if (nextX < nextZ)
            {
                edge = EdgeWest(from.Floor, stepX > 0 ? x + 1 : x, z);
                x += stepX;
                nextX += acrossX;
            }
            else
            {
                edge = EdgeNorth(from.Floor, x, stepZ > 0 ? z + 1 : z);
                z += stepZ;
                nextZ += acrossZ;
            }

            if (edge is Wall or Window || edge >= FirstDoor && _doors[edge - FirstDoor].Kind != DoorKind.Arch && !isOpen(edge - FirstDoor))
            {
                return false;
            }

            var block = BlockAt(from.Floor, x, z);

            // One sees the front of a tall thing, and light falls on it
            if (block >= stops && (stops == Block.Low || x != endX || z != endZ))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Leaves out the corners that a person would cut.</summary>
    private IReadOnlyList<Spot> Straighten(Spot from, List<Spot> way)
    {
        var straight = new List<Spot>();
        var at = from;

        for (var i = 0; i < way.Count;)
        {
            var far = i;

            while (far + 1 < way.Count && HasRoom(at, way[far + 1]))
            {
                far++;
            }

            at = way[far];
            straight.Add(at);
            i = far + 1;
        }

        return straight;
    }

    /// <summary>Whether a body fits along a line, with both shoulders.</summary>
    private bool HasRoom(Spot from, Spot to)
    {
        var far = from.To(to);

        if (far < 0.01f)
        {
            return true;
        }

        var (sideX, sideZ) = (-(to.Z - from.Z) / far * Radius, (to.X - from.X) / far * Radius);
        return Walks(from, to, _ => true)
            && Walks(new Spot(from.Floor, from.X + sideX, from.Z + sideZ), new Spot(from.Floor, to.X + sideX, to.Z + sideZ), _ => true)
            && Walks(new Spot(from.Floor, from.X - sideX, from.Z - sideZ), new Spot(from.Floor, to.X - sideX, to.Z - sideZ), _ => true);
    }
}
