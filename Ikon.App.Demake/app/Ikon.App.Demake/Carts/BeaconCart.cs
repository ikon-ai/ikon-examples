namespace Ikon.App.Demake;

/// <summary>
/// THE LAST BEACON. An overhead adventure on the Lantern Coast: six towns, one
/// world with no loading between its parts, houses you can walk into, and a story
/// in seven tasks. The townspeople answer in their own words through ASK, the console's language model, while
/// every fact they give comes from this file.
///
/// The whole coast is one 200x200 map, built from a fixed seed.
/// </summary>
public sealed class BeaconCart : Cart
{
    private const int WorldW = 200;
    private const int WorldH = 200;
    private const int Cell = 16;

    /// <summary>The play window: everything below it belongs to the panel.</summary>
    private const int ViewH = 138;
    private const int ViewW = 384;
    private const int PanelY = 142;

    private const int WalkSpeed = 2;

    /// <summary>
    /// The adventurer collides on a small box at the feet, not on the whole
    /// sprite. He is two tiles tall and the alleys between cottages are one
    /// tile wide — a body-sized box cannot enter its own home town.
    /// </summary>
    private const int FeetW = 10;
    private const int FeetH = 8;

    /// <summary>One in-game day in ticks: four minutes of wall clock.</summary>
    private const int DayTicks = 60 * 60 * 4;

    /// <summary>The raider who carries the stolen lens is the third one you beat.</summary>
    private const int RaidersBeforeLens = 3;

    /// <summary>First byte of a save, so an empty or older one is ignored.</summary>
    private const byte SaveMark = 0x4D;

    private const int RoomW = 22;
    private const int RoomH = 8;

    /// <summary>The message box's pale paper, #C7DCD0.</summary>
    private const byte Parchment = 40;

    private enum Terrain : byte
    {
        Grass,
        Meadow,
        Road,
        Cobble,
        Sand,
        Water,
        Deep,
        Shore,
        Wood,
        Pine,
        Rock,
        Peak,
        Marsh,
        Wall,
        Roof,
        Door,
        Window,
        Floor,
        Bridge,
        Rubble,
        Table,
        Bed,
        Hearth,
        Counter,
        Keg,
        Rug,
        Void,
    }

    private enum Phase
    {
        Title,
        Roaming,
        Talking,
        Ended,
    }

    private enum Role
    {
        Villager,
        Innkeeper,
        Quest,
    }

    /// <summary>
    /// The seven tasks, in order. The story is written here and in
    /// <see cref="Beat"/>. ASK only words the small talk, and never decides the next step.
    /// </summary>
    private enum Quest
    {
        Lens,
        Chart,
        Truth,
        Apprentice,
        Oil,
        Bell,
        Home,
        Lit,
    }

    private enum Item
    {
        Lens,
        Chart,
        Shell,
        Oil,
        Lantern,
        Flame,
    }

    private sealed class Home
    {
        public int X;
        public int Y;
        public int W;
        public int H;
        public int DoorX;
        public int DoorY;
        public string Town = "";
        public Role Kind;

        /// <summary>Where this house's room sits on the indoor plane.</summary>
        public int RoomX;
        public int RoomY;
    }

    /// <summary>
    /// What walks the roads, in the order it appears. The score decides how far down
    /// the list the game goes, so a player who fights a lot meets worse.
    /// </summary>
    private enum Beast
    {
        Rogue,
        Brute,
        Skeleton,
        Wraith,
    }

    private sealed class Foe
    {
        public Beast Kind;
        public int X;
        public int Y;
        public int Hurt;
        public int Cool;
        public int Wander;
        public bool Alive;
    }

    private sealed class Folk
    {
        public string Name = "";
        public Role Kind;
        public int X;
        public int Y;
        public int Home = -1;
        public string Persona = "";

        /// <summary>Who this is in the tale, for the quest chain to recognise.</summary>
        public string Part = "";
    }

    private sealed class Place
    {
        public string Name = "";
        public int X;
        public int Y;
        public bool Town;
    }

    private static readonly (int Dx, int Dy)[] Compass = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    // Everyone who walks is the same tile with other colours in its bank.
    // Slot order follows the bank string ".K7946P": 2 is hair, 3 is skin, 4 is
    // the tunic, 5 the legs, 6 the highlight. The hero's
    // tunic is red because a grey figure on green grass is hard to see.
    private static readonly byte[] HeroWear = [0, 20, 12, 9, 19, 12, 8, 51];
    private static readonly byte[] VillagerWear = [0, 7, 12, 44, 10, 2, 44, 51];
    private static readonly byte[] InnWear = [0, 7, 12, 26, 10, 2, 29, 51];
    private static readonly byte[] RogueWear = [0, 7, 12, 21, 10, 2, 21, 51];
    private static readonly byte[] BruteWear = [0, 7, 12, 37, 36, 2, 36, 51];
    private static readonly byte[] BoneWear = [0, 7, 5, 2, 1, 3, 1, 51];

    private readonly ushort[] _world = new ushort[WorldW * WorldH];
    private readonly byte[] _terrain = new byte[WorldW * WorldH];

    // Interiors live on their own plane: walking through a door switches the
    // level rather than lifting a lid, so a cottage can be a room with a bed
    // and a hearth instead of a four-cell footprint.
    private readonly ushort[] _indoors = new ushort[WorldW * WorldH];
    private readonly byte[] _inner = new byte[WorldW * WorldH];
    private readonly ushort[] _tiles = new ushort[27];

    /// <summary>
    /// Extra cuts of a synthesised material, when one tile is not enough. A
    /// single tile laid across a field is seamless but still periodic, and the
    /// eye finds that grid instantly — several seeds of the same graph, chosen
    /// by position, is what a hand-drawn tileset achieves with variant tiles.
    /// </summary>
    private readonly ushort[]?[] _cuts = new ushort[27][];




    /// <summary>
    /// The roof piece set, indexed by (top edge, bottom edge, column). The old
    /// roof was ONE tile with grass baked into its own margin, so a four-wide
    /// building drew as four separate red squares; a roof only reads as a roof
    /// when the field runs edge to edge and the ridge and eaves sit where the
    /// building actually ends.
    /// </summary>
    private readonly ushort[] _roof = new ushort[27];

    private const int EdgeNone = 0;
    private const int EdgeRidge = 1;
    private const int EdgeEave = 2;
    private readonly List<Place> _places = [];
    private readonly List<Home> _homes = [];
    private readonly List<Folk> _folk = [];
    private readonly List<string> _known = ["RUMORS"];
    private readonly Foe[] _foes = new Foe[10];

    private readonly int _terrainBank;
    private readonly int _waterBank;
    private readonly int _woodBank;
    private readonly int _stoneBank;
    private readonly int _townBank;
    private int _charBank;
    private int _heroTile;

    private uint _gen = 0x1F123BB5;

    private Phase _phase = Phase.Title;
    private int _phaseTick;
    private int _clock = DayTicks * 9 / 24;
    private int _heroX;
    private int _heroY;
    private int _facing = 1;
    private int _face;
    private int _step;
    private int _cameraX;
    private int _cameraY;
    private int _candle = 100;
    private int _gold = 30;
    private int _food = 3;
    private string _message = "";
    private int _messageTick;
    private string _where = "";
    private int _inside = -1;
    private int _speaking = -1;
    private int _topic;
    private bool _asked;
    private string _fallback = "";

    /// <summary>The story line being told, and when it started; empty while ASK is talking.</summary>
    private string _told = "";
    private int _toldAt;
    private int _score;
    private int _hurtTick;
    private int _swing;
    private int _deaths;
    private Quest _quest;
    private int _items;
    private int _raidersFelled;

    private const string TerrainGlyphs = ".bacDCYO9jZfe";
    private const string WaterGlyphs = ".rqpon98b";
    private const string StoneGlyphs = ".765u2e0";

    public BeaconCart()
    {
        // Terrain, water, woodland, stone, town and the people each have a bank.
        _terrainBank = AddBank(TerrainGlyphs);
        _waterBank = AddBank(WaterGlyphs);
        _woodBank = AddBank(".jibZfCB");
        _stoneBank = AddBank(StoneGlyphs);
        _townBank = AddBank(".LKJC432tO");
        // Everyone who walks shares one bank, and its colours are changed between
        // groups of sprites.

        BuildTiles();
        BuildCoast();
        BuildRooms();
        ValidateCoast();
    }

    public override string Id => "beacon";

    public override string Title => "THE LAST BEACON";


    public override string Blurb => "THE BEACON IS DARK. WALK THE COAST AND BRING BACK THE FLAME.";

    public override int TileSize => Cell;

    /// <summary>
    /// The water system is not tiles. Layer 0 is the REGION map — the world's
    /// one logical truth about where the sea is, never drawn. Layers 1..3 are
    /// SURFACE layers: deep, water and shore materials evaluated at every
    /// world coordinate, each bounded by its region mask, so the coastline is
    /// smooth between cell centres and the picture and the physics cannot
    /// disagree — they read the same byte.
    /// </summary>

    public override LayerSpec[] Layers =>
    [
        LayerSpec.Region(_region),
        // The masks NEST: each layer covers its own regions and every region
        // above it, so covers are ordered and a boundary pixel can never slip
        // between all of them. The seams at three-region corners were exactly
        // that slip.
        LayerSpec.Surface(_deepFill),
        LayerSpec.Surface(_waterFill, maskLayer: 0,
            maskSet: (1 << RegionWater) | (1 << RegionShore) | (1 << RegionLand)),
        LayerSpec.Surface(_shoreFill, maskLayer: 0, maskSet: (1 << RegionShore) | (1 << RegionLand)),
        // Land's base is a masked surface too — region zero — so the coast's
        // two masks are exact complements and partition every pixel. Half-open
        // corners between a smooth mask and square tiles cannot exist.
        LayerSpec.Surface(_grassFill, maskLayer: 0, maskSet: 1 << RegionLand),
        LayerSpec.Tiles(_world),
        LayerSpec.Tiles(_indoors),
    ];

    private const int RegionLand = 0;
    private const int RegionDeep = 1;
    private const int RegionWater = 2;
    private const int RegionShore = 3;

    private readonly ushort[] _region = new ushort[WorldW * WorldH];
    private ushort _deepFill;
    private ushort _waterFill;
    private ushort _shoreFill;
    private ushort _grassFill;
    private ushort _lampFill;
    private int _groundBank;
    private byte[] _groundDay = [];
    private byte[] _groundNight = [];

    public override int MapWidth => WorldW;

    public override int MapHeight => WorldH;

    public override void Init(Chip chip)
    {
        var start = _places.Find(p => p.Name == "SALTMERE");
        _heroX = start!.X * Cell + Cell / 2;
        _heroY = start.Y * Cell + Cell / 2;
        CentreCamera();
    }

    public override void Update(Chip chip)
    {
        _phaseTick++;

        if (_phase == Phase.Title)
        {
            for (var pad = 0; pad < Demake64.MaxPads; pad++)
            {
                if (_phaseTick > 20 && (chip.BtnP(pad, Pad.A) || chip.BtnP(pad, Pad.Start)))
                {
                    _phase = Phase.Roaming;
                    _phaseTick = 0;
                    Restore(chip);
                    CentreCamera();
                    chip.Say("THE LAST BEACON");
                }
            }

            return;
        }

        if (_phase == Phase.Ended)
        {
            return;
        }

        _clock++;

        if (_phase == Phase.Talking)
        {
            Converse(chip);
        }
        else
        {
            Roam(chip);
            Doors(chip);
            Greet(chip);
            if (_inside < 0)
            {
                Fight(chip);
            }

            Hunger(chip);
            Inn(chip);
        }

        FollowCamera();
        Report();

        if (_messageTick > 0)
        {
            _messageTick--;
        }
    }

    public override void Draw(Chip chip)
    {
        if (_phase == Phase.Title)
        {
            DrawTitle(chip);
            return;
        }

        if (_phase == Phase.Ended)
        {
            DrawEnding(chip);
            return;
        }

        chip.Cls(Ink.Night);
        Daylight(chip);
        if (_inside >= 0)
        {
            chip.Layer(6, _cameraX, _cameraY);
        }
        else
        {
            for (var layer = 1; layer <= 5; layer++)
            {
                chip.Layer(layer, _cameraX, _cameraY);
            }
        }
        Shutter(chip);
        DrawFolk(chip);
        DrawFoes(chip);
        DrawHero(chip);
        if (_inside < 0)
        {
            Lamps(chip);
        }
        DrawPanel(chip);
    }

    /// <summary>
    /// Every tile of the world. The ground is synthesised from formulas, the people
    /// and furniture are painted tiles, and the rest is typed in below.
    /// </summary>
    private void BuildTiles()
    {
        // The ground materials are synthesised, not drawn. Each is a periodic field
        // put through one of this bank's ramps, so the tiles join without a seam.
        // Exactly the fifteen colours the ground surfaces name between them,
        // and it is full to the last slot.
        const string groundGlyphs = ".jZfqp2e07CoYSPO";
        var groundBank = AddBank(groundGlyphs);
        var buildBank = AddBank(".O37BQ4YKC6L5J2Z");

        // Low frequency, low contrast, and a ramp that stops short of the
        // brightest greens. The palette retune pushed this row hard — slot 'c'
        // is #A3EB37 — and a four-slot ramp reaching it at contrast 1.5 made a
        // meadow read as static. Grass is a base other things sit on; it should
        // be the quietest thing on screen.
        Weave(Terrain.Grass, groundBank, "grass");
        _grassFill = Material(groundBank, SurfaceCorpus.Listing("grass"));

        Weave(Terrain.Road, groundBank, "road");

        Weave(Terrain.Sand, groundBank, "sand");

        _waterFill = Material(groundBank, SurfaceCorpus.Listing("water"));

        // Lamplight: a warm radial glow breathing on its own clock, drawn
        // additively over whatever the night has dimmed — ground, walls and
        // folk alike, which is the one thing a carved underlay could never
        // light.
        var lampShades = Ink.Ramp("#F5A623", 3);
        var lampBank = AddBank("." + lampShades);
        _lampFill = Material(lampBank,
            "t\nmul 1.3\nfrac\nsub 0.5\nabs\nmul 0.3\nst v0\n"
            + "rad\nmul 2\nmul -1\nadd 0.8\nadd v0\n"
            + $"ramp .{lampShades} dither 0.25 probes 1\n");

        // The ground bank after dark: every slot dimmed and cooled from its
        // day colour, computed rather than hand-listed so the retune cannot
        // strand it. The surfaces read this bank too, so the coast and the
        // meadows fall into the same night as the tiles.
        _groundBank = groundBank;
        _groundDay = DaySlots(groundGlyphs);
        _groundNight = NightSlots(groundGlyphs);

        // The open sea: the same swell, slower and wider, held down in the
        // darkest two blues so the eye reads depth rather than texture.
        _deepFill = Material(groundBank, SurfaceCorpus.Listing("deep"));

        // The whole coast in ONE tile, and the gradient runs ACROSS it: deep
        // water at the western edge, through the shallows and a line of surf,
        // over wet and dry sand, to the first grass at the east.
        //
        // The hand-drawn tile this replaces had exactly the same beach painted
        // top to bottom while the coast runs north to south, so every shore
        // tile was a beach turned ninety degrees — which is why a row of them
        // read as a plank and a column of rows read as a ladder.
        //
        // The waterline is ragged by MIXING noise into the gradient rather than
        // warping it. Warp moves coordinates, and `saw` wraps hard from one
        // back to zero at the tile edge, so a warp large enough to be worth
        // having would fling dry sand out into the deep water.
        _shoreFill = Material(groundBank, SurfaceCorpus.Listing("shore"));





        RoofTiles(buildBank);

        // Half-timbered daub: the posts are the tile's own first and last
        // columns, so butting two wall cells together frames a panel between
        // them instead of drawing two separate cabinets.
        var daub = Tex.Fbm(5, 23, octaves: 3).Contrast(0.5).Level(1, 0.3);
        var wall = daub.Bake(TileSize, "CYOO2", dither: 0.5);

        for (var y = 0; y < TileSize; y++)
        {
            wall[y] = '7' + wall[y][1..^1] + '7';
        }

        wall[0] = new string('7', TileSize);
        wall[TileSize - 1] = new string('7', TileSize);
        _tiles[(int)Terrain.Wall] = Raw(buildBank, wall);

        // A door is the case for the stencil. Where the frame stops and how
        // wide it reads at sixteen pixels are decisions, and no field decides
        // them — but four bevelled oak boards with the grain running down them
        // are exactly what a field is for, and drawing those by hand is what
        // made the old door sixteen strings that nobody wanted to touch. The
        // mask carries the geometry, the iron and the ring; the boards are a
        // five-line program woven behind it.
        // The oak ramps up into the gold rather than sitting in the browns: the
        // daub around it is already brown, and a door has to be findable from
        // across the square. One band and one ring — a second band and a
        // heavier frame turned it into a dark slab with no wood showing at all.
        Inlay(Terrain.Door, buildBank, [('~', """
            x
            mul 4
            frac
            mul 0.4
            add 0.5
            st v0
            fbm 4 seed 17 oct 2
            mul 0.35
            add 0.65
            mul v0
            ramp 7CYO dither 0.4
            """)],
            "77777777",
            "7~~~~~~7",
            "7~~~~~~7",
            "76666667",
            "7~~~~~~7",
            "7~~~~4~7",
            "7~~~~~~7",
            "77777777");

        _tiles[(int)Terrain.Hearth] = Art(buildBank, "hearth");

        _charBank = AddBank(".K7946P");

        _heroTile = Art(_charBank, "hero");

        // The three folk follow the hero on the sheet — their ids are
        // hero+1..hero+3, so the declarations must stay in this order.
        Art(_charBank, "folk-elder");

        Art(_charBank, "folk-woman");

        Art(_charBank, "folk-hand");


        // Flowers, not blotches. This was eight-by-eight art speckled with the
        // two brightest greens, and doubling to sixteen turned every speck into
        // a 2x2 block — the meadow read as acid confetti over the whole map.
        // Sparse Worley centres at ONE probe keep the flecks flower-sized: two
        // probes average a sub-pixel core away entirely, the same box filter
        // that erases a star.
        Weave(Terrain.Meadow, _terrainBank, "meadow");


        // A canopy woven straight onto grass: the base tone, foliage clumps
        // sharpened until the crown's edge breaks into leaves, and a disc that
        // says where the crown is. The old trees were drawn in the TEAL row
        // while the ground was yellow-green, so a wood read as mint blobs on
        // acid — same shape problem as a bad silhouette, but in hue.
        Weave(Terrain.Wood, _woodBank, "wood");
        // Pine: a tighter, denser crown from the same program. At sixteen
        // pixels a species is a size and a density, not a botany lesson.
        Weave(Terrain.Pine, _woodBank, "pine");
        Weave(Terrain.Rock, _stoneBank, "rock");
        Weave(Terrain.Marsh, _woodBank, "marsh");
        Weave(Terrain.Cobble, _stoneBank, "cobble");
        Weave(Terrain.Peak, _stoneBank, "peak");

        _tiles[(int)Terrain.Window] = Art(_townBank, "window");

        Weave(Terrain.Floor, _terrainBank, "floor");

        _tiles[(int)Terrain.Bridge] = Tile(_terrainBank,
            "CCCCCCCC",
            "CYYYYYYC",
            "CYYYYYYC",
            "CCCCCCCC",
            "CYYYYYYC",
            "CYYYYYYC",
            "CCCCCCCC",
            "CYYYYYYC");

        _tiles[(int)Terrain.Table] = Art(_terrainBank, "table");

        _tiles[(int)Terrain.Bed] = Art(_townBank, "bed");

        _tiles[(int)Terrain.Counter] = Art(_terrainBank, "counter");

        _tiles[(int)Terrain.Keg] = Art(_terrainBank, "keg");

        _tiles[(int)Terrain.Rug] = Art(_townBank, "rug");

        // The dark a room sits in: everything beyond its walls is unlit stone.
        Weave(Terrain.Void, _stoneBank, "void");

        Weave(Terrain.Rubble, _stoneBank, "rubble");
    }

    /// <summary>Art already at cart size — what the art pipeline hands back.</summary>
    private ushort Raw(int bank, params string[] rows) => (ushort)AddTile(bank, rows);

    /// <summary>
    /// Bake the shingle field once and cut every edge combination from it. The
    /// courses come from a sawtooth crossed with a running bond — dark where
    /// each tab is overlapped by the one above, lightening down its face.
    /// </summary>
    private void RoofTiles(int bank)
    {
        var shingle = Tex.Saw(0, 4)
            .Level(0.72, 0.26)
            .Blend(Tex.Bricks(2, 4, mortar: 0.09), TexBlend.Mul)
            .Blend(Tex.Fbm(6, 19), TexBlend.Mix, 0.16);

        var field = shingle.Bake(TileSize, "7LJQ", dither: 0.35);

        for (var top = 0; top < 3; top++)
        {
            for (var bottom = 0; bottom < 3; bottom++)
            {
                for (var col = 0; col < 3; col++)
                {
                    _roof[RoofIndex(top, bottom, col)] = Raw(bank, RoofPiece(field, top, bottom, col));
                }
            }
        }
    }

    private static int RoofIndex(int top, int bottom, int col) => (top * 3 + bottom) * 3 + col;

    private static string[] RoofPiece(string[] field, int top, int bottom, int col)
    {
        var art = (string[])field.Clone();
        var size = art.Length;

        if (top == EdgeRidge)
        {
            art[0] = new string('K', size);
            art[1] = new string('J', size);
            art[2] = new string('7', size);
        }
        else if (top == EdgeEave)
        {
            art[0] = new string('7', size);
            art[1] = new string('L', size);
        }

        if (bottom == EdgeRidge)
        {
            art[size - 1] = new string('K', size);
            art[size - 2] = new string('J', size);
            art[size - 3] = new string('7', size);
        }
        else if (bottom == EdgeEave)
        {
            art[size - 2] = new string('L', size);
            art[size - 1] = new string('7', size);
        }

        if (col != 1)
        {
            for (var y = 0; y < size; y++)
            {
                art[y] = col == 0 ? '7' + art[y][1..] : art[y][..(size - 1)] + '7';
            }
        }

        return art;
    }

    /// <summary>
    /// Point a terrain at a material the CONSOLE weaves.
    ///
    /// Nothing is baked. A cell asks for the surface at its own world
    /// coordinate, so no two cells of grass are alike and a coastline curves
    /// because the field curves — not because a hash happened to place the
    /// right cut. Sixteen programs cover a two-hundred-square world; the sheet
    /// that used to hold four samples of each material held nothing else.
    /// </summary>
    private void Weave(Terrain terrain, int bank, string surface)
    {
        _tiles[(int)terrain] = Material(bank, SurfaceCorpus.Listing(surface));
        _cuts[(int)terrain] = null;
    }

    /// <summary>
    /// A tile whose shape is drawn and whose surface is woven — the mask names
    /// where each material shows, and everything else in it is painted.
    ///
    /// The mask is authored at half the tile because that is the ratio that
    /// pays: a silhouette is legible in eight rows and a surface is not, so the
    /// shape stays something a person or a model can read at a glance while the
    /// detail underneath it stays a program.
    /// </summary>
    private void Inlay(Terrain terrain, int bank, (char Mark, string Listing)[] planes, params string[] mask)
    {
        var compiled = planes.Select(p => (p.Mark, Surface.Compile(p.Listing))).ToArray();
        _tiles[(int)terrain] = Raw(bank, Surface.Stencil(TileSize, mask, compiled));
    }

    /// <summary>
    /// Tiles are authored eight across and doubled to sixteen on the way in.
    /// </summary>
    private ushort Tile(int bank, params string[] rows) => (ushort)AddTile(bank, Doubled(rows));

    private static string[] Doubled(string[] rows)
    {
        var doubled = new string[rows.Length * 2];

        for (var y = 0; y < rows.Length; y++)
        {
            var wide = string.Concat(rows[y].Select(c => $"{c}{c}"));
            doubled[y * 2] = wide;
            doubled[y * 2 + 1] = wide;
        }

        return doubled;
    }

    /// <summary>
    /// The coast, laid down in one pass: sea, mountains, river, forests, desert,
    /// then the roads and the six towns on top. Everything derives from a fixed
    /// seed, so the coast is the same on every boot and in every session — a
    /// cart is a place, not a roll of the dice.
    /// </summary>
    private void BuildCoast()
    {
        for (var y = 0; y < WorldH; y++)
        {
            for (var x = 0; x < WorldW; x++)
            {
                Set(x, y, Roll(9) == 0 ? Terrain.Meadow : Terrain.Grass);
            }
        }

        PaintSea();
        PaintMountains();
        PaintRiver();
        PaintForest(22, 40, 44, 34);
        PaintForest(120, 34, 42, 30);
        PaintForest(92, 52, 26, 20);
        PaintDesert(62, 122, 52, 32);
        PaintMarsh(150, 96, 18, 14);
        Lake(56, 62, 9);
        Lake(166, 158, 11);

        Road(30, 95, 96, 95);
        Road(96, 95, 96, 118);
        Road(96, 118, 158, 130);
        Road(30, 95, 30, 140);
        Road(30, 95, 46, 30);

        Town("SALTMERE", 24, 88, 9);
        Town("THORNBY", 90, 88, 6);
        Town("REEDHOLM", 152, 124, 8);
        Town("KELDER", 22, 134, 7);
        Town("HIGHFELL", 40, 22, 6);
        Town("ASHCOMBE", 104, 58, 5);

        Landmark("THE HALFWAY HOUSE", 72, 100);

        Landmark("GULL KEEP", 128, 76, "THE APPRENTICE",
            "You are the lampkeeper's young apprentice, held in Gull Keep by the Drowned Bell's voice. "
            + "Quick, talkative, very glad to see anyone at all.");

        Landmark("THE GLASS TOWER", 148, 26, "MOTHER ISOLDE",
            "You are Mother Isolde, a glassmaker who lives alone in a tower in the north. "
            + "Exact, amused, fond of people who listen.");

        Landmark("THE STANDING STONES", 176, 30);

        Landmark("THE SUNKEN CHAPEL", 86, 138, "THE DROWNED BELL",
            "You are the Drowned Bell, a very old voice in a chapel the sea once covered. "
            + "Slow, cold, lonely, and curious about light.");

        Landmark("THE BURNT FIELD", 66, 116);
    }

    /// <summary>
    /// The coast as a waterline rather than a band. The beach is ONE column,
    /// because the shore material carries the whole sea-to-grass crossing
    /// inside its sixteen pixels; a second column would start the crossing over
    /// and put deep water east of the sand.
    ///
    /// Two sines of periods that never come back into step give coves and
    /// headlands. A per-row random used to stand in for that and could not: it
    /// moved the whole four-tile band by up to two cells between one row and
    /// the next, which is a staircase, not a coastline. It still draws its
    /// number — every later feature of the coast is laid out from the same
    /// stream, and skipping a roll here would move the mountains.
    /// </summary>
    private void PaintSea()
    {
        for (var y = 0; y < WorldH; y++)
        {
            // The SAME wander the coast field computes, to the coefficient. The
            // map only decides which cells the field owns; the field decides
            // what is water and what is sand inside them, so the two must agree
            // about where the sea roughly is or the band drifts off the coast.
            var line = 9 + (int)(Math.Sin(y * 0.0625 * Math.Tau) * 3 + Math.Sin(y * 0.15625 * Math.Tau) * 1.5);

            // Still drawn: every later feature of the coast is laid out from
            // this stream, and skipping a roll would move the mountains.
            Roll(11);

            // The drop-off wanders on its own, and crosses EIGHT cells as a
            // dither rather than a line. Held at a fixed offset from the beach
            // it ran exactly parallel to it; drawn as an edge, two blues that
            // far apart read as a wall; and mixed over two cells, each deep one
            // read as a dark square, because at sixteen pixels a tile is far
            // too big to be a dither dot. Eight steps is the width at which the
            // eye stops counting squares and sees water getting deeper.
            var drop = line - 7 - (int)(Math.Sin(y / 9.1) * 1.5);

            for (var x = 0; x < line - 2; x++)
            {
                Set(x, y, drop + 4 - x > Scatter(x, y) ? Terrain.Deep : Terrain.Water);
            }

            // The band the coast field owns. Which pixel inside it is water,
            // surf, sand or grass is the FIELD's decision, made at each cell's
            // own world coordinate — so the waterline wanders and its curve
            // carries across every tile seam.
            for (var x = line - 2; x < line + 5; x++)
            {
                Set(x, y, Terrain.Shore);
            }
        }
    }

    /// <summary>
    /// A cell's dither threshold, 0 to 7. It is a hash rather than a roll
    /// because every feature of the coast after this one is laid out from the
    /// same stream, and spending a variable count of numbers per row would move
    /// the mountains.
    /// </summary>
    private static int Scatter(int x, int y)
    {
        var h = (x * 374761393) ^ (y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177;
        return (h >> 16) & 7;
    }

    private void PaintMountains()
    {
        for (var x = 0; x < WorldW; x++)
        {
            var ridge = 10 + (int)(Math.Sin(x / 9.0) * 4) + (int)Roll(3);

            for (var y = 0; y < ridge; y++)
            {
                Set(x, y, y < ridge - 4 ? Terrain.Peak : Terrain.Rock);
            }
        }

        for (var y = 14; y < WorldH; y++)
        {
            var ridge = WorldW - 12 + (int)(Math.Cos(y / 13.0) * 4) + (int)Roll(3);

            for (var x = ridge; x < WorldW; x++)
            {
                Set(x, y, x > ridge + 4 ? Terrain.Peak : Terrain.Rock);
            }
        }
    }

    private void PaintRiver()
    {
        var x = 118;

        for (var y = 14; y < WorldH - 10; y++)
        {
            x += (int)Roll(3) - 1;
            x = Math.Clamp(x, 62, 148);

            for (var w = 0; w < 3; w++)
            {
                Set(x + w, y, Terrain.Water);
            }

            // Fords, so the player can cross to the east of the coast.
            if (y is 40 or 41 or 70 or 71 or 150 or 151)
            {
                for (var w = 0; w < 3; w++)
                {
                    Set(x + w, y, Terrain.Bridge);
                }
            }
        }
    }

    private void PaintForest(int x0, int y0, int w, int h)
    {
        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                // Canopy thins toward the edge so a wood has a ragged outline,
                // and stays under half density so it is always walkable —
                // Treela hides in one with no road leading to it.
                var edge = Math.Min(Math.Min(x - x0, x0 + w - 1 - x), Math.Min(y - y0, y0 + h - 1 - y));
                var density = Math.Min(46u, 14u + (uint)edge * 9u);

                if (Roll(100) >= density)
                {
                    continue;
                }

                if (At(x, y) is Terrain.Grass or Terrain.Meadow)
                {
                    Set(x, y, Roll(4) == 0 ? Terrain.Pine : Terrain.Wood);
                }
            }
        }
    }

    private void PaintDesert(int x0, int y0, int w, int h)
    {
        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                // An ellipse with a noisy rim, so the desert has a coastline
                // rather than a border.
                var nx = (x - x0 - w / 2) * 2.0 / w;
                var ny = (y - y0 - h / 2) * 2.0 / h;
                var reach = nx * nx + ny * ny;

                if (reach > 1.0 - Roll(24) / 100.0)
                {
                    continue;
                }

                if (At(x, y) is Terrain.Grass or Terrain.Meadow or Terrain.Wood or Terrain.Pine)
                {
                    Set(x, y, Terrain.Sand);
                }
            }
        }
    }

    private void Lake(int cx, int cy, int r)
    {
        for (var y = cy - r; y <= cy + r; y++)
        {
            for (var x = cx - r; x <= cx + r; x++)
            {
                var reach = (x - cx) * (x - cx) + (y - cy) * (y - cy);

                if (reach > r * r - (int)Roll(3) * r)
                {
                    continue;
                }

                if (Walkable(At(x, y)))
                {
                    Set(x, y, reach < r * r / 3 ? Terrain.Deep : Terrain.Water);
                }
            }
        }
    }

    private void PaintMarsh(int x0, int y0, int w, int h)
    {
        // A solid heart with a ragged rim. Scattering cells uniformly made a
        // checkerboard of the bog — dark woven marsh against bright grass
        // shows every hole the scatter leaves.
        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                var nx = (x - (x0 + w / 2.0)) / (w / 2.0);
                var ny = (y - (y0 + h / 2.0)) / (h / 2.0);

                if (At(x, y) is Terrain.Grass or Terrain.Meadow
                    && nx * nx + ny * ny < 0.55 + Roll(4) * 0.15)
                {
                    Set(x, y, Terrain.Marsh);
                }
            }
        }
    }

    /// <summary>
    /// Roads run as an L. They are laid over terrain and under towns, so a road
    /// always arrives at a gate, and they bridge whatever water they meet.
    /// </summary>
    private void Road(int x0, int y0, int x1, int y1)
    {
        var x = x0;
        var y = y0;

        while (x != x1)
        {
            x += Math.Sign(x1 - x);
            Pave(x, y);
        }

        while (y != y1)
        {
            y += Math.Sign(y1 - y);
            Pave(x, y);
        }
    }

    private void Pave(int x, int y)
    {
        for (var w = 0; w < 2; w++)
        {
            var here = At(x, y + w);

            if (here is Terrain.Water or Terrain.Deep)
            {
                Set(x, y + w, Terrain.Bridge);
                continue;
            }

            if (here == Terrain.Peak)
            {
                continue;
            }

            Set(x, y + w, Terrain.Road);
        }
    }

    /// <summary>
    /// A town is a ring of cottages around a cobbled square. Every building is
    /// solid but for its door, and the door faces the square so the way in
    /// reads at a glance. The heart is cleared last: an adventurer must never
    /// wake inside a wall.
    /// </summary>
    private void Town(string name, int x0, int y0, int houses)
    {
        // A town is a crossroads with cottages facing the street, not a paved
        // yard: the ground stays the coast's own grass between them.
        for (var x = x0; x < x0 + 18; x++)
        {
            for (var y = y0 + 5; y < y0 + 8; y++)
            {
                Cobble(x, y);
            }
        }

        for (var y = y0; y < y0 + 14; y++)
        {
            for (var x = x0 + 8; x < x0 + 11; x++)
            {
                Cobble(x, y);
            }
        }

        var placed = 0;

        for (var i = 0; i < 6 && placed < houses; i++)
        {
            var top = i < 3;
            var bx = x0 + 1 + i % 3 * 6;
            var by = top ? y0 + 1 : y0 + 9;

            if (bx + 4 > x0 + 8 && bx < x0 + 11)
            {
                continue;
            }

            if (Building(bx, by, 4, 4, doorAtTop: !top))
            {
                placed++;
            }
        }

        Populate(name, x0, y0);
        _places.Add(new Place { Name = name, X = x0 + 9, Y = y0 + 6, Town = true });
    }

    /// <summary>
    /// Every town gets an inn and a handful of villagers. The inn is the first
    /// cottage on the square, because the inn is where a story
    /// starts, where it is saved, and where the rumours are.
    /// </summary>
    private void Populate(string town, int x0, int y0)
    {
        var mine = _homes.FindAll(h => h.Town.Length == 0);

        for (var i = 0; i < mine.Count; i++)
        {
            var home = mine[i];
            home.Town = town;
            var part = Casting(town, i);
            home.Kind = part.Length > 0 ? Role.Quest : i == 0 ? Role.Innkeeper : Role.Villager;

            if (part.Length > 0)
            {
                _folk.Add(new Folk
                {
                    Name = part,
                    Kind = Role.Quest,
                    X = home.X + home.W / 2,
                    Y = home.Y + (home.DoorY == home.Y ? 1 : home.H - 2),
                    Home = _homes.IndexOf(home),
                    Part = part,
                    Persona = Persona(part),
                });

                continue;
            }

            _folk.Add(new Folk
            {
                Name = home.Kind == Role.Innkeeper ? $"THE INNKEEPER OF {town}" : VillagerName(town, i),
                Kind = home.Kind,
                X = home.X + home.W / 2,
                Y = home.Y + (home.DoorY == home.Y ? 1 : home.H - 2),
                Home = _homes.IndexOf(home),
                Persona = home.Kind == Role.Innkeeper
                    ? $"You keep the inn at {town} on the Lantern Coast. Warm, gossipy, "
                        + "always working. You sell lodging for 10 gold and a meal for 10 gold, and you trade in rumours."
                    : $"You are a farmhand of {town} on the Lantern Coast. Plain-spoken, wary of strangers, "
                        + "worried about the raiders on the roads and the beacon that has gone dark.",
            });
        }
    }

    /// <summary>Who, if anyone, of the tale lives in this house.</summary>
    private static string Casting(string town, int index) => (town, index) switch
    {
        ("SALTMERE", 1) => "THE LAMPKEEPER",
        ("SALTMERE", 2) => "HARBOURMASTER OSLEN",
        ("REEDHOLM", 1) => "MARSHWIFE UNNA",
        ("THORNBY", 1) => "THE MILLER OF THORNBY",
        ("KELDER", 1) => "CORRIE THE DIVER",
        ("HIGHFELL", 1) => "OLD PELL",
        _ => ""
    };

    private static string Persona(string part) => part switch
    {
        "THE LAMPKEEPER" => "You are the lampkeeper of Saltmere, who tends a beacon that has gone dark. "
            + "Tired, kind, counting the nights.",
        "HARBOURMASTER OSLEN" => "You are Oslen, harbourmaster of Saltmere. You gave the beacon's flame away "
            + "for calm seas and have told nobody. Pompous, frightened, not a bad man.",
        "MARSHWIFE UNNA" => "You are Unna of Reedholm, who keeps old charts and older grudges. "
            + "Sharp, funny, never surprised.",
        "THE MILLER OF THORNBY" => "You are the miller of Thornby. You hear a voice from Gull Keep at dusk and "
            + "would rather not. Nervous, honest, dusty.",
        "CORRIE THE DIVER" => "You are Corrie of Kelder, a diver who rowed the harbourmaster to the Drowned "
            + "Bell and regrets it. Blunt, sad, brave.",
        "OLD PELL" => "You are Old Pell of Highfell, who sells lamp oil and complains about the price of "
            + "everything. Grumpy and generous.",
        _ => "You live on the Lantern Coast, where the beacon has gone dark."
    };

    private static string VillagerName(string town, int index) => index switch
    {
        1 => $"A FARMHAND OF {town}",
        2 => $"AN OLD MAN OF {town}",
        3 => "A WOMAN AT THE WELL",
        _ => $"A TRADESMAN OF {town}"
    };

    private void Cobble(int x, int y)
    {
        if (At(x, y) is not (Terrain.Deep or Terrain.Peak or Terrain.Water))
        {
            Set(x, y, Terrain.Cobble);
        }
    }

    /// <summary>
    /// A cottage is a red roof with one wall showing and a door in it.
    /// </summary>
    private bool Building(int x0, int y0, int w, int h, bool doorAtTop = false)
    {
        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                if (!InWorld(x, y) || !Walkable(At(x, y)) || At(x, y) == Terrain.Cobble && y != y0 && y != y0 + h - 1)
                {
                    if (!InWorld(x, y) || !Walkable(At(x, y)))
                    {
                        return false;
                    }
                }
            }
        }

        var face = doorAtTop ? y0 : y0 + h - 1;

        for (var y = y0; y < y0 + h; y++)
        {
            for (var x = x0; x < x0 + w; x++)
            {
                if (y == face)
                {
                    Set(x, y, Terrain.Wall);
                    continue;
                }

                // The ridge caps the edge furthest from the face and the eaves
                // overhang the one that meets it, so the pitch reads the right
                // way round whichever side the door is on.
                var top = EdgeNone;
                var bottom = EdgeNone;

                if (doorAtTop)
                {
                    top = y == y0 + 1 ? EdgeEave : top;
                    bottom = y == y0 + h - 1 ? EdgeRidge : bottom;
                }
                else
                {
                    top = y == y0 ? EdgeRidge : top;
                    bottom = y == y0 + h - 2 ? EdgeEave : bottom;
                }

                var col = w == 1 || x != x0 && x != x0 + w - 1 ? 1 : x == x0 ? 0 : 2;
                SetPiece(x, y, Terrain.Roof, _roof[RoofIndex(top, bottom, col)]);
            }
        }

        Set(x0 + w / 2, face, Terrain.Door);

        _homes.Add(new Home
        {
            X = x0,
            Y = y0,
            W = w,
            H = h,
            DoorX = x0 + w / 2,
            DoorY = face,
        });

        return true;
    }

    /// <summary>
    /// A landmark is a building like any other — walls, a door, a roof that
    /// lifts — so the tower, the temple and the ruins are places you walk into
    /// rather than captions on the map.
    /// </summary>
    private void Landmark(string name, int x, int y, string part = "", string persona = "")
    {
        for (var dy = 0; dy < 5; dy++)
        {
            for (var dx = 0; dx < 5; dx++)
            {
                Set(x + dx, y + dy, Terrain.Cobble);
            }
        }

        Building(x, y, 5, 4);
        _places.Add(new Place { Name = name, X = x + 2, Y = y + 5 });

        if (part.Length == 0)
        {
            return;
        }

        var home = _homes[^1];
        home.Town = name;
        home.Kind = Role.Quest;

        _folk.Add(new Folk
        {
            Name = part,
            Kind = Role.Quest,
            X = home.X + 2,
            Y = home.Y + 1,
            Home = _homes.Count - 1,
            Part = part,
            Persona = persona,
        });
    }

    /// <summary>
    /// Authored data checked where it is written: a coast whose towns sit in
    /// the sea, or whose start is inside a wall, must never reach the shelf.
    /// </summary>
    private void ValidateCoast()
    {
        var start = _places.Find(p => p.Name == "SALTMERE")
            ?? throw new InvalidOperationException("The coast has no Saltmere to start in");

        foreach (var place in _places)
        {
            if (!InWorld(place.X, place.Y))
            {
                throw new InvalidOperationException($"{place.Name} lies outside the coast");
            }

            if (place.Town && !Walkable(At(place.X, place.Y)))
            {
                throw new InvalidOperationException($"{place.Name} has no walkable square at its heart");
            }
        }

        var towns = _places.FindAll(p => p.Town).Count;

        if (towns != 6)
        {
            throw new InvalidOperationException($"The coast has {towns} towns; it should have six");
        }

        foreach (var town in _places.FindAll(p => p.Town))
        {
            if (!Reaches(start.X, start.Y, town))
            {
                throw new InvalidOperationException($"No way leads from Saltmere to {town.Name}");
            }
        }
    }

    /// <summary>Flood the walkable kingdom from a point and look for a place.</summary>
    private bool Reaches(int x0, int y0, Place goal)
    {
        var seen = new bool[WorldW * WorldH];
        var queue = new int[WorldW * WorldH];
        var head = 0;
        var tail = 0;

        queue[tail++] = y0 * WorldW + x0;
        seen[y0 * WorldW + x0] = true;

        while (head < tail)
        {
            var cell = queue[head++];
            var x = cell % WorldW;
            var y = cell / WorldW;

            if (x == goal.X && y == goal.Y)
            {
                return true;
            }

            foreach (var (dx, dy) in Compass)
            {
                var nx = x + dx;
                var ny = y + dy;

                if (!InWorld(nx, ny) || seen[ny * WorldW + nx] || !Walkable(At(nx, ny)))
                {
                    continue;
                }

                seen[ny * WorldW + nx] = true;
                queue[tail++] = ny * WorldW + nx;
            }
        }

        return false;
    }

    private void Roam(Chip chip)
    {
        var dx = 0;
        var dy = 0;

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.Btn(pad, Pad.Left))
            {
                dx = -1;
            }
            else if (chip.Btn(pad, Pad.Right))
            {
                dx = 1;
            }

            if (chip.Btn(pad, Pad.Up))
            {
                dy = -1;
            }
            else if (chip.Btn(pad, Pad.Down))
            {
                dy = 1;
            }
        }

        // No diagonal walking, because corridors between cottages are one cell wide.
        if (dx != 0 && dy != 0)
        {
            dy = 0;
        }

        if (dx != 0)
        {
            _facing = dx;
            _face = dx > 0 ? 2 : 3;
        }
        else if (dy != 0)
        {
            _face = dy > 0 ? 0 : 1;
        }

        if (dx == 0 && dy == 0)
        {
            return;
        }

        if (dx != 0 && Fits(_heroX + dx * WalkSpeed, _heroY))
        {
            _heroX += dx * WalkSpeed;
        }

        if (dy != 0 && Fits(_heroX, _heroY + dy * WalkSpeed))
        {
            _heroY += dy * WalkSpeed;
        }

        _step++;
    }

    /// <summary>
    /// A door is a level change. Step on it and the world swaps to the indoor
    /// plane, the camera locks to that room, and the folk who live there are
    /// standing in it; step on the mat by the door and you are outside again,
    /// on the threshold you came in by.
    /// </summary>
    private void Doors(Chip chip)
    {
        var cx = _heroX / Cell;
        var cy = _heroY / Cell;

        if (_inside >= 0)
        {
            var room = _homes[_inside];

            if (At(cx, cy) == Terrain.Door)
            {
                _heroX = room.DoorX * Cell + Cell / 2;
                _heroY = (room.DoorY + 1) * Cell + Cell / 2;
                _inside = -1;
                _speaking = -1;
                _phase = Phase.Roaming;
                CentreCamera();
                Say("YOU STEP BACK INTO THE OPEN.");
            }

            return;
        }

        for (var i = 0; i < _homes.Count; i++)
        {
            var home = _homes[i];

            if (cx != home.DoorX || cy != home.DoorY)
            {
                continue;
            }

            _inside = i;
            _heroX = (home.RoomX + RoomW / 2) * Cell + Cell / 2;
            _heroY = (home.RoomY + RoomH - 2) * Cell + Cell / 2;
            CentreCamera();

            Say(home.Kind switch
            {
                Role.Innkeeper => $"THE INN AT {home.Town}.",
                Role.Quest => $"{home.Town}.",
                _ => "A COTTAGE, WARM AND LOW."
            });

            chip.Pulse(3, 300, 70, duty: 1);
            return;
        }
    }

    /// <summary>
    /// One room per house on the indoor plane, laid out in a grid well away
    /// from the coast's own tiles. An inn gets a counter and kegs, a hall
    /// gets a rug and a long table, a cottage gets a bed and a hearth.
    /// </summary>
    private void BuildRooms()
    {
        // Unlit stone everywhere, so a room is an island of lamplight and the
        // next house along is never visible past this one's walls.
        for (var i = 0; i < _inner.Length; i++)
        {
            _inner[i] = (byte)Terrain.Void;
            _indoors[i] = _tiles[(int)Terrain.Void];
        }

        for (var i = 0; i < _homes.Count; i++)
        {
            var home = _homes[i];
            home.RoomX = 3 + i % 6 * (RoomW + 6);
            home.RoomY = 3 + i / 6 * (RoomH + 6);
            Furnish(home);
        }

        foreach (var folk in _folk)
        {
            if (folk.Home < 0)
            {
                continue;
            }

            var home = _homes[folk.Home];
            folk.X = home.RoomX + RoomW / 2;
            folk.Y = home.RoomY + 3;
        }
    }

    private void Furnish(Home home)
    {
        var x0 = home.RoomX;
        var y0 = home.RoomY;

        for (var y = 0; y < RoomH; y++)
        {
            for (var x = 0; x < RoomW; x++)
            {
                var edge = x == 0 || y == 0 || x == RoomW - 1 || y == RoomH - 1;
                SetRoom(x0 + x, y0 + y, edge ? Terrain.Wall : Terrain.Floor);
            }
        }

        // The way out, and a mat of cobble in front of it.
        SetRoom(x0 + RoomW / 2, y0 + RoomH - 1, Terrain.Door);
        SetRoom(x0 + 1, y0 + 1, Terrain.Hearth);

        switch (home.Kind)
        {
            case Role.Innkeeper:
                for (var x = 3; x < RoomW - 3; x++)
                {
                    SetRoom(x0 + x, y0 + 2, Terrain.Counter);
                }

                SetRoom(x0 + RoomW - 2, y0 + 1, Terrain.Keg);
                SetRoom(x0 + RoomW - 2, y0 + 2, Terrain.Keg);
                SetRoom(x0 + 3, y0 + 5, Terrain.Table);
                SetRoom(x0 + 4, y0 + 5, Terrain.Table);
                SetRoom(x0 + RoomW - 4, y0 + 5, Terrain.Table);
                break;

            case Role.Quest:
                for (var x = RoomW / 2 - 1; x <= RoomW / 2 + 1; x++)
                {
                    SetRoom(x0 + x, y0 + RoomH - 3, Terrain.Rug);
                    SetRoom(x0 + x, y0 + RoomH - 4, Terrain.Rug);
                }

                SetRoom(x0 + 2, y0 + 2, Terrain.Table);
                SetRoom(x0 + RoomW - 3, y0 + 2, Terrain.Table);
                break;

            default:
                SetRoom(x0 + RoomW - 3, y0 + 1, Terrain.Bed);
                SetRoom(x0 + RoomW - 2, y0 + 1, Terrain.Bed);
                SetRoom(x0 + 3, y0 + 4, Terrain.Table);
                break;
        }
    }

    /// <summary>A knows a face when they are within arm's reach of it.</summary>
    private void Greet(Chip chip)
    {
        var near = NearestFolk();

        if (near < 0)
        {
            return;
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (!chip.BtnP(pad, Pad.A))
            {
                continue;
            }

            _speaking = near;
            _topic = 0;
            _asked = false;
            _told = "";
            _phase = Phase.Talking;
            chip.Persona(_folk[near].Persona);
            return;
        }
    }

    private int NearestFolk()
    {
        for (var i = 0; i < _folk.Count; i++)
        {
            var folk = _folk[i];

            if (Math.Abs(folk.X - _heroX / Cell) <= 1 && Math.Abs(folk.Y - _heroY / Cell) <= 1)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The talk menu: pick a subject you know about and hear what
    /// this person has to say. ASK speaks the words in character; the topics,
    /// and everything the game turns on, stay authored here.
    /// </summary>
    private void Converse(Chip chip)
    {
        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.BtnP(pad, Pad.B))
            {
                _phase = Phase.Roaming;
                _speaking = -1;
                return;
            }

            if (chip.BtnP(pad, Pad.Up))
            {
                _topic = (_topic + _known.Count - 1) % _known.Count;
            }

            if (chip.BtnP(pad, Pad.Down))
            {
                _topic = (_topic + 1) % _known.Count;
            }

            if (chip.BtnP(pad, Pad.A) && _told.Length > (_clock - _toldAt) * 2)
            {
                // The first press shows the rest of the line, so nobody skips it by accident
                _toldAt = _clock - _told.Length;
            }
            else if (chip.BtnP(pad, Pad.A) && chip.Ask is AskStatus.Idle or AskStatus.Done or AskStatus.Failed)
            {
                Ask(chip);
            }
        }
    }

    private void Ask(Chip chip)
    {
        var folk = _folk[_speaking];
        var subject = _known[_topic];
        _asked = true;
        _fallback = folk.Kind == Role.Innkeeper
            ? "AYE, TRAVELLER. THE ALE IS THIN AND THE ROADS ARE WORSE."
            : "I KNOW LITTLE OF THAT, STRANGER.";

        var beat = folk.Kind == Role.Quest ? Beat(chip, folk) : "";

        if (beat.Length > 0)
        {
            // The story's own lines are shown as written. A language model could
            // lose the one fact the player needs.
            _told = beat;
            _toldAt = _clock;
            return;
        }

        _told = "";
        chip.Persona(folk.Persona);
        chip.Query($"A wandering adventurer asks you about {subject}. It is {Hour().ToLowerInvariant()} in "
            + $"{(_where.Length > 0 ? _where : "the open country")}. Answer in one or two sentences, in character.");
    }

    /// <summary>
    /// The story itself: what each person says at each step, and what changes when
    /// they say it. Everything else a person says comes from ASK.
    /// </summary>
    private string Beat(Chip chip, Folk folk)
    {
        switch (folk.Part, _quest)
        {
            case ("THE LAMPKEEPER", Quest.Lens) when !Carrying(Item.Lens):
                Learn("THE LENS");
                return "The beacon has been dark for nine nights, and the tide climbs higher each one. "
                    + "Raiders on the roads stole its lens. Strike them down until one drops it, and bring it to me.";

            case ("THE LAMPKEEPER", Quest.Lens):
                Drop(Item.Lens);
                _gold += 120;
                Advance(chip, Quest.Chart, "THE CHART");
                return "The lens, and not a scratch on it. Take a hundred and twenty gold. It needs a flame no "
                    + "tinder gives. Ask Harbourmaster Oslen here in Saltmere what became of the old one.";

            case ("HARBOURMASTER OSLEN", Quest.Chart) when !Carrying(Item.Chart):
                return "The flame went out on my watch, and I would rather you heard no more of it. If you must "
                    + "know, Marshwife Unna in Reedholm keeps the chart of where it came from.";

            case ("MARSHWIFE UNNA", Quest.Chart) when !Carrying(Item.Chart):
                Take(Item.Chart);
                return "Oslen sent you? Then he is frightened at last. Here is the chart. Make him read it aloud, "
                    + "because he knows what is written on the back.";

            case ("HARBOURMASTER OSLEN", Quest.Chart):
                Drop(Item.Chart);
                _gold += 80;
                Advance(chip, Quest.Truth, "THE BARGAIN");
                return "It says I sold the flame to the Drowned Bell for calm seas. It is true. A diver named "
                    + "Corrie rowed me there. Take eighty gold and find her in Kelder.";

            case ("CORRIE THE DIVER", Quest.Truth):
                Take(Item.Shell);
                Advance(chip, Quest.Apprentice, "THE APPRENTICE");
                return "I rowed him out, and I have not slept well since. The bell took the flame, and it took the "
                    + "lampkeeper's apprentice too. Take this shell. The miller in Thornby heard him calling.";

            case ("THE MILLER OF THORNBY", Quest.Apprentice):
                Learn("GULL KEEP");
                return "A boy's voice, every dusk, from Gull Keep, north and east of here. Nobody goes. "
                    + "The door is not even locked.";

            case ("THE APPRENTICE", Quest.Apprentice):
                Advance(chip, Quest.Oil, "THE BELL");
                return "You came! The bell cannot hold you if you carry light. Mother Isolde in the glass tower, "
                    + "far to the north, knows how to make a light that burns under water.";

            case ("MOTHER ISOLDE", Quest.Oil) when !Carrying(Item.Oil):
                Learn("LAMP OIL");
                return "First bring me whale-lamp oil. Old Pell sells it in Highfell for twenty-five gold, and "
                    + "grumbles about it for nothing.";

            case ("OLD PELL", Quest.Oil) when _gold >= 25 && !Carrying(Item.Oil):
                _gold -= 25;
                Take(Item.Oil);
                return "Twenty-five gold, and that is robbery, because it is worth thirty. Keep the stopper in.";

            case ("OLD PELL", Quest.Oil) when !Carrying(Item.Oil):
                return "Twenty-five gold for the oil. I can see from here that you do not have it.";

            case ("MOTHER ISOLDE", Quest.Oil):
                Drop(Item.Oil);
                Take(Item.Lantern);
                _score += 5000;
                Advance(chip, Quest.Bell, "THE LANTERN");
                return "There, a lantern that burns under water. The Drowned Bell lies in the sunken chapel, in the "
                    + "sands to the south. Hold the light up and ask for the flame back.";

            case ("THE DROWNED BELL", Quest.Bell) when Carrying(Item.Lantern):
                Take(Item.Flame);
                _score += 12800;
                Advance(chip, Quest.Home, "THE FLAME");
                chip.Say("THE BELL IS SILENT");
                return "So much light, in so small a hand. I had forgotten. Take the flame home, and tell the "
                    + "harbourmaster that the sea forgives him, this once.";

            case ("THE DROWNED BELL", _):
                _candle = Math.Max(1, _candle - 30);
                return "You came down here in the dark. How brave, and how very cold you are.";

            case ("THE LAMPKEEPER", Quest.Home):
                Drop(Item.Flame);
                _score += 12800;
                Advance(chip, Quest.Lit, "");
                chip.Say("THE BEACON IS LIT");
                return "Stand back. There. Look at the water, it is already turning.";

            default:
                return "";
        }
    }

    private void Advance(Chip chip, Quest next, string keyword)
    {
        _quest = next;
        chip.Pulse(2, 720, 90, duty: 2);
        Learn(keyword);

        if (next == Quest.Lit)
        {
            _phase = Phase.Ended;
            _phaseTick = 0;
        }
    }

    private void Learn(string keyword)
    {
        if (keyword.Length > 0 && !_known.Contains(keyword))
        {
            _known.Add(keyword);
            Say($"YOU HAVE LEARNED OF {keyword}.");
        }
    }

    private bool Carrying(Item item) => (_items & 1 << (int)item) != 0;

    private void Take(Item item) => _items |= 1 << (int)item;

    private void Drop(Item item) => _items &= ~(1 << (int)item);

    /// <summary>
    /// The roads belong to raiders. Foes are kept near the adventurer
    /// and retired behind him, so the coast feels populated without ever
    /// paying for more than a handful of them.
    /// </summary>
    private void Fight(Chip chip)
    {
        Restock();

        if (_swing > 0)
        {
            _swing--;
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.BtnP(pad, Pad.A) && NearestFolk() < 0 && _swing == 0)
            {
                Strike(chip);
            }
        }

        foreach (var foe in _foes)
        {
            if (foe is not { Alive: true })
            {
                continue;
            }

            Hunt(chip, foe);
        }

        if (_hurtTick > 0)
        {
            _hurtTick--;
        }
    }

    private void Restock()
    {
        // More of them, and worse of them, the higher the score climbs.
        var wanted = 3 + Math.Min(5, _score / 1200);

        for (var i = 0; i < _foes.Length; i++)
        {
            var foe = _foes[i];

            if (foe is { Alive: true })
            {
                var away = Math.Abs(foe.X - _heroX) + Math.Abs(foe.Y - _heroY);

                if (away > 460)
                {
                    foe.Alive = false;
                }

                continue;
            }

            if (Count() >= wanted || _inside >= 0 || _where.Length > 0)
            {
                continue;
            }

            var angle = Roll(360) * Math.PI / 180.0;
            var range = 150 + (int)Roll(90);
            var px = _heroX + (int)(Math.Cos(angle) * range);
            var py = _heroY + (int)(Math.Sin(angle) * range);

            if (!Fits(px, py))
            {
                continue;
            }

            _foes[i] = new Foe
            {
                Kind = Pick(),
                X = px,
                Y = py,
                Alive = true,
                Wander = (int)Roll(4),
            };
        }
    }

    private int Count()
    {
        var live = 0;

        foreach (var foe in _foes)
        {
            if (foe is { Alive: true })
            {
                live++;
            }
        }

        return live;
    }

    /// <summary>Skeletons and then wraiths only start walking once the score earns them.</summary>
    private Beast Pick()
    {
        var top = _score switch
        {
            < 1500 => 2,
            < 4000 => 3,
            _ => 4
        };

        return (Beast)Roll((uint)top);
    }

    private void Hunt(Chip chip, Foe foe)
    {
        var dx = _heroX - foe.X;
        var dy = _heroY - foe.Y;
        var away = Math.Abs(dx) + Math.Abs(dy);
        var speed = foe.Kind == Beast.Wraith ? 1 : 1;

        if (away < 130)
        {
            var stepX = Math.Abs(dx) > Math.Abs(dy) ? Math.Sign(dx) * speed : 0;
            var stepY = stepX == 0 ? Math.Sign(dy) * speed : 0;

            if (Fits(foe.X + stepX, foe.Y + stepY))
            {
                foe.X += stepX;
                foe.Y += stepY;
            }
            else if (Fits(foe.X, foe.Y + Math.Sign(dy) * speed))
            {
                foe.Y += Math.Sign(dy) * speed;
            }
        }
        else if (Roll(40) == 0)
        {
            foe.Wander = (int)Roll(4);
        }
        else
        {
            var (wx, wy) = Compass[foe.Wander];

            if (Fits(foe.X + wx, foe.Y + wy))
            {
                foe.X += wx;
                foe.Y += wy;
            }
        }

        if (foe.Cool > 0)
        {
            foe.Cool--;
            return;
        }

        if (away >= 12 || _hurtTick > 0)
        {
            return;
        }

        foe.Cool = 45;
        _candle -= foe.Kind switch
        {
            Beast.Rogue => 6,
            Beast.Brute => 9,
            Beast.Skeleton => 11,
            _ => 14
        };
        _hurtTick = 24;
        chip.Pulse(0, 180, 120, duty: 0);
        Say("YOU ARE STRUCK!");

        if (_candle <= 0)
        {
            Die(chip);
        }
    }

    private void Strike(Chip chip)
    {
        _swing = 14;
        chip.Pulse(1, 420, 90, duty: 1);

        foreach (var foe in _foes)
        {
            if (foe is not { Alive: true })
            {
                continue;
            }

            var dx = foe.X - _heroX;
            var dy = foe.Y - _heroY;

            if (Math.Abs(dx) > 16 || Math.Abs(dy) > 14 || dx * _facing < -6)
            {
                continue;
            }

            foe.Hurt++;

            if (foe.Hurt < Stamina(foe.Kind))
            {
                continue;
            }

            foe.Alive = false;
            _score += foe.Kind switch
            {
                Beast.Rogue => 200,
                Beast.Brute => 300,
                Beast.Skeleton => 400,
                _ => 500
            };

            Loot(chip, foe);
            return;
        }
    }

    private static int Stamina(Beast kind) => kind switch
    {
        Beast.Rogue => 1,
        Beast.Brute => 2,
        Beast.Skeleton => 2,
        _ => 5
    };

    /// <summary>
    /// The undead carry nothing — which is why a careful player leaves them
    /// alone and a greedy one starves.
    /// </summary>
    private void Loot(Chip chip, Foe foe)
    {
        chip.Pulse(2, 660, 90, duty: 2);

        if (foe.Kind is Beast.Skeleton or Beast.Wraith)
        {
            Say("IT CRUMBLES, AND LEAVES NOTHING.");
            return;
        }

        _raidersFelled++;

        if (_quest == Quest.Lens && !Carrying(Item.Lens) && _raidersFelled >= RaidersBeforeLens)
        {
            Take(Item.Lens);
            Say("THE BEACON'S LENS! TAKE IT TO THE LAMPKEEPER.");
            return;
        }

        if (Roll(3) == 0 && _food < 9)
        {
            _food++;
            Say("YOU TAKE ITS PROVISIONS.");
            return;
        }

        var purse = 6 + (int)Roll(4);
        _gold += purse;
        Say($"YOU TAKE {purse} GOLD.");
    }

    /// <summary>The candle burns down on its own; food is what slows it.</summary>
    private void Hunger(Chip chip)
    {
        if (_clock % 300 != 0)
        {
            return;
        }

        if (_food > 0 && _candle < 100)
        {
            _food--;
            _candle = Math.Min(100, _candle + 6);
            return;
        }

        if (_food == 0)
        {
            _candle--;

            if (_candle <= 0)
            {
                Die(chip);
            }
        }
    }

    private void Die(Chip chip)
    {
        _deaths++;
        _candle = 40;
        _food = Math.Max(1, _food);
        _gold = Math.Max(0, _gold - 20);
        chip.Say("THE FLAME GOES OUT");
        Say("THE FLAME GOES OUT. YOU WAKE IN SALTMERE, POORER.");

        var home = _places.Find(p => p.Name == "SALTMERE");
        _heroX = home!.X * Cell + Cell / 2;
        _heroY = home.Y * Cell + Cell / 2;

        foreach (var foe in _foes)
        {
            if (foe != null)
            {
                foe.Alive = false;
            }
        }

        CentreCamera();
    }

    /// <summary>
    /// An inn is the only place the tale is written down. Lodging costs ten
    /// gold, restores the candle whole, and lets you sleep until midday. It
    /// is the only save in the game.
    /// </summary>
    private void Inn(Chip chip)
    {
        if (_inside < 0 || _homes[_inside].Kind != Role.Innkeeper)
        {
            return;
        }

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (chip.BtnP(pad, Pad.Start) && _gold >= 10)
            {
                _gold -= 10;
                _candle = 100;
                _clock = _clock / DayTicks * DayTicks + DayTicks * 12 / 24 + DayTicks;
                Store(chip);
                chip.Say("YOU SLEEP UNTIL MIDDAY");
                Say("YOU LODGE FOR THE NIGHT. THE TALE IS WRITTEN DOWN.");
            }
            else if (chip.BtnP(pad, Pad.Start))
            {
                Say("THE INNKEEPER SHAKES HIS HEAD. TEN GOLD FOR A BED.");
            }

            if (chip.BtnP(pad, Pad.B) && _gold >= 10 && _food < 9)
            {
                _gold -= 10;
                _food++;
                Say("BREAD, CHEESE AND A SKIN OF ALE.");
            }
        }
    }

    private void Store(Chip chip)
    {
        var save = new byte[Demake64.SaveBytes];
        save[0] = SaveMark;
        // You sleep indoors, on a map of its own, and wake on the doorstep.
        save[1] = (byte)_homes[_inside].DoorX;
        save[2] = (byte)(_homes[_inside].DoorY + 1);
        save[3] = (byte)Math.Clamp(_candle, 0, 100);
        save[4] = (byte)Math.Min(_gold, 255);
        save[5] = (byte)(_gold >> 8);
        save[6] = (byte)_food;
        save[7] = (byte)Math.Min(_score / 100, 255);
        save[8] = (byte)_quest;
        save[9] = (byte)_deaths;
        save[10] = (byte)_items;
        chip.Save(0, save);
    }

    private void Restore(Chip chip)
    {
        var save = chip.Load(0);

        if (save[0] != SaveMark)
        {
            return;
        }

        _heroX = save[1] * Cell + Cell / 2;
        _heroY = save[2] * Cell + Cell / 2;
        _candle = Math.Clamp((int)save[3], 1, 100);
        _gold = save[4] | save[5] << 8;
        _food = Math.Min((int)save[6], 9);
        _score = save[7] * 100;
        _deaths = save[9];
        _quest = (Quest)Math.Min(save[8], (byte)Quest.Lit);
        _items = save[10];
        Say("THE TALE RESUMES WHERE YOU LEFT IT.");
    }

    private bool Fits(int px, int py)
    {
        var left = (px - FeetW / 2) / Cell;
        var right = (px + FeetW / 2) / Cell;
        var top = (py - FeetH / 2) / Cell;
        var bottom = (py + FeetH / 2) / Cell;

        return Walkable(At(left, top)) && Walkable(At(right, top))
            && Walkable(At(left, bottom)) && Walkable(At(right, bottom));
    }

    private void Report()
    {
        var here = "";

        foreach (var place in _places)
        {
            var near = Math.Abs(_heroX / Cell - place.X) + Math.Abs(_heroY / Cell - place.Y);

            if (near < (place.Town ? 11 : 6))
            {
                here = place.Name;
                break;
            }
        }

        if (here == _where)
        {
            return;
        }

        _where = here;

        if (here.Length > 0)
        {
            Say($"YOU COME UPON {here}.");
        }
    }

    private void Say(string text)
    {
        _message = text;
        _messageTick = 240;
    }

    private void CentreCamera()
    {
        var (x, y) = CameraTarget();
        _cameraX = x;
        _cameraY = y;
    }

    private (int X, int Y) CameraTarget()
    {
        if (_inside >= 0)
        {
            var room = _homes[_inside];
            return (room.RoomX * Cell + RoomW * Cell / 2 - ViewW / 2,
                room.RoomY * Cell + RoomH * Cell / 2 - ViewH / 2);
        }

        return (ClampCamera(_heroX - ViewW / 2, WorldW, ViewW),
            ClampCamera(_heroY - ViewH / 2, WorldH, ViewH));
    }

    private void FollowCamera()
    {
        var (targetX, targetY) = CameraTarget();
        _cameraX += Math.Sign(targetX - _cameraX) * Math.Min(3, Math.Abs(targetX - _cameraX));
        _cameraY += Math.Sign(targetY - _cameraY) * Math.Min(3, Math.Abs(targetY - _cameraY));
    }

    private static int ClampCamera(int value, int cells, int view) =>
        Math.Clamp(value, 0, Math.Max(0, cells * Cell - view));

    /// <summary>
    /// After dark, every door within sight hangs a lantern and the hero
    /// carries one: warm additive glows breathing over whatever the night
    /// palettes have dimmed — ground, walls and folk alike.
    /// </summary>
    private void Lamps(Chip chip)
    {
        var hour = Hour24();

        if (hour is >= 7 and < 18)
        {
            return;
        }

        chip.SprS(_lampFill, _heroX - _cameraX - 22, _heroY - _cameraY - 22, 44, 0, Blend.Add);

        foreach (var home in _homes
            .Where(h =>
            {
                var dx = h.DoorX * Cell + Cell / 2 - (_cameraX + Demake64.Width / 2);
                var dy = h.DoorY * Cell + Cell / 2 - (_cameraY + ViewH / 2);
                return Math.Abs(dx) < Demake64.Width / 2 + 40 && Math.Abs(dy) < ViewH / 2 + 40;
            })
            .Take(14))
        {
            chip.SprS(_lampFill,
                home.DoorX * Cell + Cell / 2 - _cameraX - 18,
                home.DoorY * Cell + Cell / 2 - _cameraY - 18, 36,
                home.DoorX * 5 % 26, Blend.Add);
        }
    }

    /// <summary>The bank's own glyphs as palette indexes — its daylight self.</summary>
    private static byte[] DaySlots(string glyphs) =>
        [.. glyphs.Select(g => (byte)Math.Max(0, Demake64.ArtCharset.IndexOf(g)))];

    /// <summary>
    /// The bank's glyphs dimmed and cooled for night, snapped back to the
    /// palette. Slot zero stays transparent.
    /// </summary>
    private static byte[] NightSlots(string glyphs) =>
        [.. glyphs.Select((g, i) =>
        {
            if (i == 0)
            {
                return (byte)0;
            }

            var hex = Demake64.PaletteHex[Demake64.ArtCharset.IndexOf(g)];
            var at = hex[0] == '#' ? 1 : 0;
            var r = Convert.ToInt32(hex.Substring(at, 2), 16);
            var gc = Convert.ToInt32(hex.Substring(at + 2, 2), 16);
            var b = Convert.ToInt32(hex.Substring(at + 4, 2), 16);
            return Ink.Of($"#{(int)(r * 0.30):X2}{(int)(gc * 0.34):X2}{Math.Min(255, (int)(b * 0.55) + 24):X2}");
        })];

    /// <summary>
    /// The kingdom changes colour with the hour rather than dimming: the banks
    /// are rewritten every frame, so dusk and
    /// dawn arrive slowly.
    /// </summary>
    private void Daylight(Chip chip)
    {
        var hour = Hour24();

        // PAL writes persist, so day must be RESTATED — without this, the
        // morning after the first night kept the night's colours for good.
        if (hour is >= 7 and < 18)
        {
            chip.Pal(_terrainBank, DaySlots(TerrainGlyphs));
            chip.Pal(_waterBank, DaySlots(WaterGlyphs));
            chip.Pal(_stoneBank, DaySlots(StoneGlyphs));
            chip.Pal(_groundBank, _groundDay);
            return;
        }

        var dusk = hour is 5 or 6 or 18 or 19;

        if (dusk)
        {
            chip.Pal(_terrainBank, [0, 37, 36, 34, 34, 12, 11, 10, 9]);
            chip.Pal(_waterBank, [0, 53, 52, 51, 50, 37, 4]);
            chip.Pal(_groundBank, _groundDay);
            return;
        }

        chip.Pal(_terrainBank, [0, 45, 37, 36, 36, 7, 12, 11, 10]);
        chip.Pal(_waterBank, [0, 7, 53, 52, 52, 44, 6]);
        chip.Pal(_stoneBank, [0, 7, 6, 5, 4, 6, 5, 4]);
        chip.Pal(_groundBank, _groundNight);
    }

    private void DrawHero(Chip chip)
    {
        // The hero draws AFTER the folk and the foes, and every one of those
        // rewrites this bank on its way past. Without claiming it back the
        // adventurer wore the clothes of whoever was drawn last.
        chip.Pal(_charBank, HeroWear);

        var sx = _heroX - _cameraX - 8;
        var sy = _heroY - _cameraY - 20;
        var bob = _step / 8 % 2 == 1 ? 1 : 0;

        // The sheet carries four facings, so walking north shows a back rather
        // than the same face turned around.
        if (_hurtTick / 3 % 2 == 0)
        {
            chip.Spr(_heroTile + _face, sx, sy - bob);
        }

        if (_swing > 8)
        {
            chip.Rect(sx + (_facing > 0 ? 18 : -10), sy + 18, 10, 4, Ink.Silver);
        }
    }

    /// <summary>
    /// Indoors, mask everything outside this room. The indoor plane holds every
    /// room in the coast side by side and the view is wider than any one of
    /// them, so without this you see the neighbours' furniture through the wall.
    /// </summary>
    private void Shutter(Chip chip)
    {
        if (_inside < 0)
        {
            return;
        }

        var room = _homes[_inside];
        var left = room.RoomX * Cell - _cameraX;
        var top = room.RoomY * Cell - _cameraY;
        var right = left + RoomW * Cell;
        var bottom = top + RoomH * Cell;

        chip.Rect(0, 0, Math.Max(0, left), ViewH, Ink.Night);
        chip.Rect(right, 0, Math.Max(0, Demake64.Width - right), ViewH, Ink.Night);
        chip.Rect(0, 0, Demake64.Width, Math.Max(0, top), Ink.Night);
        chip.Rect(0, bottom, Demake64.Width, Math.Max(0, ViewH - bottom), Ink.Night);
    }

    private void DrawFolk(Chip chip)
    {
        foreach (var folk in _folk)
        {
            // Indoors people only show once the roof is off.
            if (folk.Home != _inside)
            {
                continue;
            }

            var sx = folk.X * Cell - _cameraX;
            var sy = folk.Y * Cell - _cameraY;

            if (sx < -16 || sy < -16 || sx > Demake64.Width || sy > ViewH)
            {
                continue;
            }

            chip.Pal(_charBank, folk.Kind == Role.Innkeeper ? InnWear : VillagerWear);
            chip.Spr(_heroTile, sx, sy - 4);
        }
    }

    private void DrawFoes(Chip chip)
    {
        foreach (var foe in _foes)
        {
            if (foe is not { Alive: true })
            {
                continue;
            }

            var sx = foe.X - _cameraX - 8;
            var sy = foe.Y - _cameraY - 20;

            if (sx < -16 || sy < -16 || sx > Demake64.Width || sy > ViewH)
            {
                continue;
            }

            chip.Pal(_charBank, foe.Kind switch
            {
                Beast.Rogue => RogueWear,
                Beast.Brute => BruteWear,
                _ => BoneWear
            });

            chip.Spr(_heroTile, sx, sy);
        }
    }

    /// <summary>
    /// The panel: a parchment box for messages and talk, the next task and what you
    /// carry below it, and the candle at the far right.
    /// </summary>
    private void DrawPanel(Chip chip)
    {
        chip.Rect(0, ViewH, Demake64.Width, Demake64.Height - ViewH, Ink.Night);

        // Parchment.
        chip.Rect(4, PanelY - 2, 376, 35, Ink.Slate);
        chip.Rect(5, PanelY - 1, 374, 33, Parchment);

        if (_phase == Phase.Talking)
        {
            DrawTalk(chip);
        }
        else
        {
            chip.PrintSmall(_messageTick > 0 ? _message : "THE LANTERN COAST", 10, PanelY + 4, Ink.Night);
            chip.PrintSmall(Hour(), 10, PanelY + 14, Ink.Slate);
            chip.PrintSmall($"GOLD {_gold}   FOOD {_food}   SCORE {_score}", 10, PanelY + 22, Ink.Slate);
        }

        DrawTask(chip);
        DrawCandle(chip);
    }

    /// <summary>What to do next, and what you carry.</summary>
    private void DrawTask(Chip chip)
    {
        const int barY = 178;
        chip.Rect(0, barY, Demake64.Width, Demake64.Height - barY, Ink.Slate);
        chip.PrintSmall(Task(), 10, barY + 9, Ink.Cream);

        var x = 10;

        foreach (var item in Enum.GetValues<Item>())
        {
            if (Carrying(item))
            {
                var name = item.ToString().ToUpperInvariant();
                chip.PrintSmall(name, x, barY + 22, Ink.Sun);
                x += (name.Length + 3) * 4;
            }
        }
    }

    private string Task() => _quest switch
    {
        Quest.Lens when Carrying(Item.Lens) => "TAKE THE LENS TO THE LAMPKEEPER IN SALTMERE",
        Quest.Lens => "BEAT THE RAIDERS ON THE ROADS UNTIL ONE DROPS THE LENS",
        Quest.Chart when Carrying(Item.Chart) => "TAKE THE CHART TO THE HARBOURMASTER IN SALTMERE",
        Quest.Chart => "GET THE CHART FROM UNNA IN REEDHOLM, FAR TO THE SOUTH EAST",
        Quest.Truth => "FIND CORRIE THE DIVER IN KELDER, SOUTH OF SALTMERE",
        Quest.Apprentice => "FIND THE APPRENTICE IN GULL KEEP, NORTH EAST OF THORNBY",
        Quest.Oil when Carrying(Item.Oil) => "TAKE THE OIL TO MOTHER ISOLDE IN THE GLASS TOWER",
        Quest.Oil => "BUY LAMP OIL FROM OLD PELL IN HIGHFELL, FAR TO THE NORTH",
        Quest.Bell => "TAKE THE LANTERN TO THE SUNKEN CHAPEL IN THE SOUTHERN SANDS",
        Quest.Home => "BRING THE FLAME HOME TO THE LAMPKEEPER IN SALTMERE",
        _ => "THE BEACON IS LIT. THE ROADS ARE YOURS"
    };

    /// <summary>
    /// The talk panel: who you are facing, what they are saying as it arrives
    /// down the line, and the subjects you know to ask about.
    /// </summary>
    private void DrawTalk(Chip chip)
    {
        var folk = _folk[_speaking];
        chip.PrintSmall(folk.Name, 10, PanelY + 2, Ink.Night);
        chip.PrintSmall(_known[_topic], 372 - _known[_topic].Length * 4, PanelY + 2, Ink.Teal);

        var said = !_asked ? "UP AND DOWN PICK A SUBJECT. A ASKS, B LEAVES."
            : _told.Length > 0 ? _told[..Math.Min(_told.Length, (_clock - _toldAt) * 2)]
            : chip.Ask switch
            {
                AskStatus.Busy => "",
                AskStatus.Failed => _fallback,
                _ => chip.Reply,
            };

        var line = 0;
        var at = 0;

        while (at < said.Length && line < 3)
        {
            var take = Math.Min(90, said.Length - at);

            if (at + take < said.Length)
            {
                var space = said.LastIndexOf(' ', at + take - 1, take);

                if (space > at)
                {
                    take = space - at + 1;
                }
            }

            chip.PrintSmall(said.Substring(at, take).Trim(), 10, PanelY + 10 + line * 7, Ink.Night);
            at += take;
            line++;
        }
    }

    /// <summary>
    /// Health is a candle burning down at the edge of the play window, with
    /// no bar and no number.
    /// </summary>
    private void DrawCandle(Chip chip)
    {
        const int x = 352;
        const int floor = Demake64.Height - 6;
        var height = 6 + Math.Clamp(_candle, 0, 100) * 24 / 100;

        chip.Rect(x - 6, floor, 20, 5, Ink.Tan);
        chip.Rect(x - 4, floor - 1, 16, 2, Ink.Sand);
        chip.Rect(x, floor - height, 8, height, Ink.Paper);
        chip.Rect(x, floor - height, 2, height, Ink.White);

        if (_candle <= 0)
        {
            return;
        }

        var flicker = _clock / 6 % 2;
        chip.Rect(x + 3, floor - height - 4 - flicker, 2, 4 + flicker, Ink.Sun);
        chip.Rect(x + 2, floor - height - 6 - flicker, 4, 3, Ink.Amber);
        chip.Rect(x + 3, floor - height - 8, 2, 2, Ink.Cream);
    }

    private int Hour24() => _clock % DayTicks * 24 / DayTicks;

    private string Hour() => Hour24() switch
    {
        < 5 => "NIGHT",
        < 8 => "DAWN",
        < 12 => "MORNING",
        < 15 => "MIDDAY",
        < 18 => "AFTERNOON",
        < 21 => "DUSK",
        _ => "NIGHT"
    };

    private void DrawEnding(Chip chip)
    {
        chip.Cls(Ink.Night);
        chip.Copper(((byte)60, Ink.Night), ((byte)8, Ink.Slate), ((byte)6, Ink.Brown), ((byte)142, Ink.Night));

        chip.PrintCentered("THE BEACON IS LIT", 34, Ink.Gold);
        chip.PrintSmallCentered("ITS LIGHT CROSSES THE WATER, AND THE TIDE TURNS.", 56, Ink.Cream);
        chip.PrintSmallCentered("THE APPRENTICE SLEEPS IN HIS OWN BED TONIGHT.", 78, Ink.Silver);
        chip.PrintSmallCentered("THE HARBOURMASTER HAS TOLD EVERYONE THE TRUTH,", 88, Ink.Silver);
        chip.PrintSmallCentered("AND NOBODY HAS THROWN HIM IN THE HARBOUR YET.", 98, Ink.Silver);
        chip.PrintSmallCentered("THE COAST HAS ITS LANTERN AGAIN.", 118, Ink.Sun);

        chip.PrintSmallCentered($"SCORE {_score}   GOLD {_gold}   DEATHS {_deaths}", 148, Ink.Sky);
        chip.PrintSmallCentered("PRESS START TO WALK THE COAST AGAIN", 176, Ink.Grey);

        for (var pad = 0; pad < Demake64.MaxPads; pad++)
        {
            if (_phaseTick > 120 && chip.BtnP(pad, Pad.Start))
            {
                _phase = Phase.Roaming;
            }
        }
    }

    private void DrawTitle(Chip chip)
    {
        chip.Cls(Ink.Night);
        chip.Copper(((byte)72, Ink.Night), ((byte)10, Ink.Slate), ((byte)8, Ink.Brown), ((byte)126, Ink.Night));

        chip.PrintCentered("THE LAST BEACON", 44, Ink.Gold);
        chip.PrintSmallCentered("THE LANTERN COAST", 62, Ink.Sand);
        chip.PrintSmallCentered("THE BEACON HAS BEEN DARK FOR NINE NIGHTS.", 96, Ink.Silver);
        chip.PrintSmallCentered("RAIDERS HOLD THE ROADS, AND THE TIDE", 106, Ink.Silver);
        chip.PrintSmallCentered("CLIMBS A LITTLE HIGHER EVERY EVENING.", 116, Ink.Silver);

        if (_phaseTick / 30 % 2 == 0)
        {
            chip.PrintSmallCentered("PRESS A TO TAKE THE ROAD", 152, Ink.Cream);
        }
    }

    private uint Roll(uint bound)
    {
        _gen = _gen * 1664525 + 1013904223;
        return (_gen >> 16) % bound;
    }

    private Terrain At(int x, int y)
    {
        if (!InWorld(x, y))
        {
            return Terrain.Peak;
        }

        return (Terrain)(_inside >= 0 ? _inner[y * WorldW + x] : _terrain[y * WorldW + x]);
    }

    private void Set(int x, int y, Terrain terrain)
    {
        if (!InWorld(x, y))
        {
            return;
        }

        _terrain[y * WorldW + x] = (byte)terrain;

        // The sea is not tiles. Its cells carry a REGION id and no tile at
        // all; the masked surface layers draw it, and the mask edge falls
        // between cell centres instead of on the grid.
        var region = terrain switch
        {
            Terrain.Deep => RegionDeep,
            Terrain.Water => RegionWater,
            Terrain.Shore => RegionShore,
            _ => 0,
        };
        _region[y * WorldW + x] = (ushort)region;
        _world[y * WorldW + x] = region == 0 && terrain != Terrain.Grass
            ? Cut(terrain, x, y)
            : (ushort)0xFFFF;
    }

    /// <summary>
    /// Paint a cell whose look is chosen by where it sits rather than by what
    /// it is — a roof's ridge and eaves. The terrain underneath is unchanged,
    /// so walkability and the roof-pop still read the same map they always did.
    /// </summary>
    private void SetPiece(int x, int y, Terrain terrain, ushort tile)
    {
        if (!InWorld(x, y))
        {
            return;
        }

        _terrain[y * WorldW + x] = (byte)terrain;
        _world[y * WorldW + x] = tile;
    }

    private void SetRoom(int x, int y, Terrain terrain)
    {
        if (!InWorld(x, y))
        {
            return;
        }

        _inner[y * WorldW + x] = (byte)terrain;
        _indoors[y * WorldW + x] = Cut(terrain, x, y);
    }

    /// <summary>
    /// Which cut of a material this cell gets. The mix has to be scattered
    /// rather than striped: anything as simple as (x + y) parity trades the
    /// 16-pixel grid for a 32-pixel checkerboard, which reads as worse.
    /// </summary>
    private ushort Cut(Terrain terrain, int x, int y)
    {
        var cuts = _cuts[(int)terrain];

        if (cuts == null)
        {
            return _tiles[(int)terrain];
        }

        // Its own place in the field's period, so the field reassembles.
        var period = (int)Math.Sqrt(cuts.Length);
        return cuts[(y % period + period) % period * period + (x % period + period) % period];
    }

    private static bool InWorld(int x, int y) => x >= 0 && y >= 0 && x < WorldW && y < WorldH;

    private static bool Walkable(Terrain terrain) => terrain
        is Terrain.Grass or Terrain.Meadow or Terrain.Road or Terrain.Cobble
        or Terrain.Sand or Terrain.Shore or Terrain.Bridge or Terrain.Floor
        or Terrain.Door or Terrain.Marsh or Terrain.Rubble;
}
