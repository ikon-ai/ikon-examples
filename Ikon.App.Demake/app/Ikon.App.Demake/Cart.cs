using Ikon.App.Demake.Protocol;

namespace Ikon.App.Demake;

/// <summary>One layer's declaration: tiles, a masked surface fill, or a region map.</summary>
public readonly record struct LayerSpec(ushort[]? Cells, byte Kind, ushort Fill, int MaskLayer, ushort MaskSet, byte Bend = 0)
{
    public static LayerSpec Tiles(ushort[] cells) => new(cells, 0, 0, -1, 0);

    public static LayerSpec Surface(ushort fill, int maskLayer = -1, ushort maskSet = 0, byte bend = 0)
        => new(null, 1, fill, maskLayer, maskSet, bend);

    public static LayerSpec Region(ushort[] cells) => new(cells, 2, 0, -1, 0);
}

/// <summary>
/// A Demake 64 cartridge. Sprite art is authored against palette BANKS: a bank
/// is up to 15 colors (slot 0 is transparent), a tile stores 4-bit slot
/// indices and names its bank — so a tile physically cannot exceed the color
/// discipline, and an art character missing from the tile's bank fails loudly
/// at construction. Banks are chip registers: carts may rewrite them any frame
/// (palette cycling) and sprites may override their bank (hardware recoloring).
/// Restarting a cart means constructing a fresh instance.
/// </summary>
public abstract class Cart
{
    /// <summary>
    /// Palette banks. Thirty-two of sixteen slots is 512 bytes of palette RAM —
    /// the same as a Super Nintendo's CGRAM, and four times what this console
    /// shipped with.
    ///
    /// Eight was the wrong place to be strict. The discipline that gives the
    /// console its look is fifteen colors per tile; the bank count is a working
    /// set, and generated art arrives one palette per sheet, so it scales with
    /// how many sheets a game has rather than with how it looks. A cart with
    /// terrain, water, woodland, stone, town and characters had already spent
    /// six of eight before drawing a hero.
    /// </summary>
    public const int MaxBanks = 32;

    public const int SlotsPerBank = 16;

    private readonly List<byte[]> _banks = [];
    private readonly List<string> _bankSources = [];
    private readonly List<string?> _bankShadows = [];
    private readonly List<byte[]> _tiles = [];

    // Content indexes, so a bank or a tile declared twice is registered once.
    private readonly Dictionary<string, int> _bankIndex = [];
    private readonly Dictionary<string, int> _tileIndex = [];

    /// <summary>What this cart spends of the sheet — the budget that rations painted art.</summary>
    public int TileCount => _tiles.Count;

    /// <summary>Palette banks this cart declares.</summary>
    public int BankCount => _banks.Count;
    private readonly List<byte> _tileBankIds = [];
    private readonly List<byte[]> _surfaces = [];

    public abstract string Id { get; }

    /// <summary>
    /// Tile granularity for this cart: 16 (chunky, the default) or 8 (dense —
    /// NES-grade cell counts). Applies to the sheet, the maps, and sprites
    /// alike; a big hero on 8px tiles is a composite of sprites, and every
    /// piece counts against the 128-sprite budget, exactly like 1985.
    /// </summary>
    public virtual int TileSize => 16;

    public abstract string Title { get; }

    /// <summary>One shelf-card line about the cart.</summary>
    public virtual string Blurb => "";

    /// <summary>Tile map layers, each MapWidth × MapHeight uint16 tile ids.</summary>
    public virtual ushort[][] MapLayers => [];

    /// <summary>
    /// The full layer stack, when a cart uses layer KINDS. A layer declares
    /// what it is — a cell never does:
    ///
    /// - a TILE layer carries a map of sheet indices (authored art),
    /// - a SURFACE layer carries no map at all: one material, named by a
    ///   <see cref="Material"/> cell, evaluated at every world coordinate and
    ///   bounded by a region mask when one is named,
    /// - a REGION layer is never drawn — it is the world's logical truth, and
    ///   what surface masks carve their extent from.
    ///
    /// The default bridges <see cref="MapLayers"/>, so a tile-only cart never
    /// mentions any of this.
    /// </summary>
    public virtual LayerSpec[] Layers => [.. MapLayers.Select(cells => LayerSpec.Tiles(cells))];

    public virtual int MapWidth => 0;

    public virtual int MapHeight => 0;

    public abstract void Init(Chip chip);

    public abstract void Update(Chip chip);

    public abstract void Draw(Chip chip);

    /// <summary>
    /// Register a palette bank. Position in the string is the slot; position 0
    /// must be '.' (slot 0 is transparent by hardware convention). Returns the
    /// bank id, also usable as a sprite bank override.
    ///
    /// <paramref name="shadows"/> gives each slot a SECOND art character meaning
    /// "this slot at half brightness", so fifteen slots carry fifteen colors and
    /// their fifteen shadows. It is a parallel string rather than a marker
    /// inside the first because position IS the slot, and tile art is one
    /// character per pixel with nowhere to put a modifier.
    ///
    /// The per-tile discipline this console's look rests on is a limit on HUES,
    /// and a color beside its own half is still one hue — so shading costs a
    /// cart nothing, neither a slot nor a bank.
    /// </summary>
    protected int AddBank(string slots, string? shadows = null)
    {
        // A bank is its contents: two declarations of the same slots ARE the
        // same register, and handing back the existing one is what lets two
        // painted screens share the sky they were both quantised into.
        if (_bankIndex.TryGetValue($"{slots}\n{shadows}", out var existing))
        {
            return existing;
        }

        if (_banks.Count >= MaxBanks)
        {
            throw new InvalidOperationException($"Cart {Id} declares more than {MaxBanks} palette banks");
        }

        if (slots.Length > SlotsPerBank)
        {
            throw new ArgumentException($"A bank holds {SlotsPerBank} slots, got {slots.Length}");
        }

        if (slots.Length == 0 || slots[0] != '.')
        {
            throw new ArgumentException("Bank slot 0 is transparent and must be '.'");
        }

        if (shadows != null && shadows.Length != slots.Length)
        {
            throw new ArgumentException($"A bank's shadow string must be as long as its slots ({slots.Length}), got {shadows.Length}");
        }

        var colors = new byte[SlotsPerBank];

        for (var slot = 1; slot < slots.Length; slot++)
        {
            if (slots[slot] == '.')
            {
                continue;
            }

            // A slot is NAMED by its colour's character, so the same colour
            // cannot sit in one bank twice — tile art would have no way to say
            // which slot it meant, and IndexOf would silently pick the first.
            if (slots.IndexOf(slots[slot]) != slot)
            {
                throw new ArgumentException($"Bank \"{slots}\" uses '{slots[slot]}' twice; a slot is named by its color, so each must appear once");
            }

            colors[slot] = Demake64.ArtIndex(slots[slot]);
        }

        if (shadows != null)
        {
            for (var slot = 1; slot < shadows.Length; slot++)
            {
                if (shadows[slot] == '.')
                {
                    continue;
                }

                // A shadow character has to be unambiguous against every other
                // name in the bank, or a tile pixel means two things at once.
                if (slots.Contains(shadows[slot]) || shadows.IndexOf(shadows[slot]) != slot)
                {
                    throw new ArgumentException($"Bank shadow '{shadows[slot]}' collides with another character in \"{slots}\"/\"{shadows}\"");
                }
            }
        }

        _banks.Add(colors);
        _bankSources.Add(slots);
        _bankShadows.Add(shadows);
        _bankIndex[$"{slots}\n{shadows}"] = _banks.Count - 1;
        return _banks.Count - 1;
    }

    /// <summary>
    /// Load a painted 16x16 tile from <see cref="PaintedArt"/> by name. Its rows
    /// use the characters of <paramref name="bank"/>, like any other tile.
    /// </summary>
    protected ushort Art(int bank, string name) => (ushort)AddTile(bank, PaintedArt.Find($"{Id}/{name}"));

    /// <summary>
    /// Register a tile (TileSize × TileSize) authored against a bank: '.' is
    /// transparent, any other character must appear in the bank's slot string.
    /// Returns the tile id.
    /// </summary>
    protected int AddTile(int bank, params string[] rows)
    {
        if (TileSize != 8 && TileSize != 16)
        {
            throw new InvalidOperationException($"Cart {Id} declares TileSize {TileSize}; the silicon knows 8 and 16");
        }

        if (bank < 0 || bank >= _banks.Count)
        {
            throw new ArgumentException($"Tile references bank {bank} which is not declared");
        }

        if (rows.Length != TileSize)
        {
            throw new ArgumentException($"A tile needs {TileSize} rows, got {rows.Length}");
        }

        var source = _bankSources[bank];
        var shadows = _bankShadows[bank];
        var pixels = new byte[TileSize * TileSize];

        for (var y = 0; y < TileSize; y++)
        {
            if (rows[y].Length != TileSize)
            {
                throw new ArgumentException($"Tile row {y} needs {TileSize} characters, got {rows[y].Length}");
            }

            for (var x = 0; x < TileSize; x++)
            {
                var c = rows[y][x];

                if (c == '.')
                {
                    continue;
                }

                var slot = source.IndexOf(c);
                var dim = false;

                if (slot <= 0 && shadows != null)
                {
                    slot = shadows.IndexOf(c);
                    dim = slot > 0;
                }

                if (slot <= 0)
                {
                    // The per-tile color rule, enforced at authoring time.
                    var known = shadows == null ? $"\"{source}\"" : $"\"{source}\" or its shadows \"{shadows}\"";
                    throw new ArgumentException($"Tile art uses '{c}' which is not a slot of bank {bank} ({known})");
                }

                // Bit four asks the blitter for this slot at half brightness.
                pixels[y * TileSize + x] = (byte)(dim ? slot | Demake64.PixelHalfBrite : slot);
            }
        }

        // A tile is its pixels through its bank: the same art declared twice is
        // one tile in the sheet. Painted screens are mostly flat sky and
        // ground, so this is what buys a cart its second and third room.
        var signature = $"{bank}\n{string.Join("", rows)}";

        if (_tileIndex.TryGetValue(signature, out var existing))
        {
            return existing;
        }

        _tiles.Add(pixels);
        _tileBankIds.Add((byte)bank);
        _tileIndex[signature] = _tiles.Count - 1;
        return _tiles.Count - 1;
    }

    /// <summary>
    /// Register a material the CONSOLE weaves, and get the cell value that
    /// asks for it.
    ///
    /// This is the difference between a world and a wallpaper. A baked tile is
    /// one sample of a material, so a map larger than the sheet has to repeat
    /// it; a cell woven at its own world coordinate never repeats, because the
    /// field is evaluated where the cell actually is. Sixteen programs of sixty
    /// four bytes cover a world of any size, which is the whole reason this
    /// machine carries a surface unit.
    ///
    /// Write the cell into a map layer exactly like a tile id.
    /// </summary>
    protected ushort Material(int bank, string listing)
    {
        if (bank < 0 || bank >= _banks.Count)
        {
            throw new ArgumentException($"Surface references bank {bank} which is not declared");
        }

        var code = Demake.Surface.Assemble(listing, _bankSources[bank]);

        // Compiling it here is the validation: a listing the unit would refuse
        // must fail at authoring time, not silently draw nothing on the client.


        if (code.Length > 64)
        {
            throw new ArgumentException($"A surface is 64 bytes; {code.Length} given");
        }

        var index = _surfaces.FindIndex(s => s.AsSpan().SequenceEqual(code));

        if (index < 0)
        {
            if (_surfaces.Count >= Demake64.MaxSurfaces)
            {
                throw new InvalidOperationException(
                    $"Cart {Id} declares more than {Demake64.MaxSurfaces} surfaces");
            }

            _surfaces.Add(code);
            index = _surfaces.Count - 1;
        }

        return (ushort)(Demake64.ProceduralCell | (bank << 5) | index);
    }

    /// <summary>Resolve a bank's current master colors — handy for cycling (rotate + chip.Pal).</summary>
    protected byte[] BankColors(int bank) => (byte[])_banks[bank].Clone();

    internal DemakeCart BuildCartMessage(ushort[][]? liveLayers = null)
    {
        if (_tiles.Count > 1024)
        {
            throw new InvalidOperationException($"Cart {Id} has {_tiles.Count} tiles; the sheet holds 1024");
        }

        if (Layers.Length > 8)
        {
            throw new InvalidOperationException($"Cart {Id} has {Layers.Length} map layers; IRIS has 8");
        }

        var sheet = new byte[_tiles.Count * TileSize * TileSize];

        for (var i = 0; i < _tiles.Count; i++)
        {
            _tiles[i].CopyTo(sheet, i * TileSize * TileSize);
        }

        var banks = new byte[MaxBanks * SlotsPerBank];

        for (var i = 0; i < _banks.Count; i++)
        {
            _banks[i].CopyTo(banks, i * SlotsPerBank);
        }

        var layers = new List<DemakeCart.DemakeMapLayer>();
        var specs = Layers;

        for (var index = 0; index < specs.Length; index++)
        {
            var spec = specs[index];
            // A late joiner gets the LIVE tile RAM, not the ROM — the world
            // they mount into is the one everyone else is already playing in.
            var cells = liveLayers is { } live && index < live.Length && spec.Kind != 1
                ? live[index]
                : spec.Cells;
            var tiles = new byte[(cells?.Length ?? 0) * 2];

            for (var i = 0; i < (cells?.Length ?? 0); i++)
            {
                tiles[i * 2] = (byte)(cells![i] & 0xFF);
                tiles[i * 2 + 1] = (byte)(cells[i] >> 8);
            }

            layers.Add(new DemakeCart.DemakeMapLayer(tiles, spec.Kind, spec.Fill, spec.MaskLayer, spec.MaskSet));
        }

        var surfaces = new byte[1 + _surfaces.Sum(s => 1 + s.Length)];
        surfaces[0] = (byte)_surfaces.Count;
        var at = 1;

        foreach (var code in _surfaces)
        {
            surfaces[at++] = (byte)code.Length;
            code.CopyTo(surfaces, at);
            at += code.Length;
        }

        return new DemakeCart(
            Id,
            Title,
            (uint)_tiles.Count,
            sheet,
            [.. _tileBankIds],
            banks,
            (uint)TileSize,
            (uint)MapWidth,
            (uint)MapHeight,
            surfaces,
            layers);
    }
}
