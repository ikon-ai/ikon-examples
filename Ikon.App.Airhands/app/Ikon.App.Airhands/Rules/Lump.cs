/// <summary>
/// A lump of glass that the server judges. It runs rules/lump.js, the same file that the browser shapes with, so what a hand may do
/// to the glass is decided by one set of rules on both sides. Not safe for several threads at once: its owner takes turns.
/// </summary>
public sealed class Lump
{
    /// <summary>How many numbers `Pack` gives for each grain: x, y, z, heat and piece.</summary>
    public const int NumbersPerGrain = 5;

    /// <summary>How many tools one person may have: two hands and two fingers on glass.</summary>
    public const int ToolsEach = 4;

    private static readonly string Rules = ReadRules();

    private readonly Engine _engine = new();
    private readonly JsValue _lump;
    private readonly JsValue _apply;
    private readonly JsValue _unpackTools;
    private readonly JsValue _settle;
    private readonly JsValue _pack;
    private readonly JsValue _unpack;
    private readonly JsValue _letGo;

    /// <summary>A new round lump.</summary>
    public Lump() : this(null)
    {
    }

    /// <param name="numbers">What `Pack` gave earlier, or null for a new round lump.</param>
    public Lump(int[]? numbers)
    {
        _engine.Modules.Add("lump", Rules);
        var rules = _engine.Modules.Import("lump");
        _apply = rules.Get("apply");
        _unpackTools = rules.Get("unpackTools");
        _settle = rules.Get("settle");
        _pack = rules.Get("pack");
        _unpack = rules.Get("unpack");
        _letGo = rules.Get("letGo");
        Grains = (int)rules.Get("GRAINS").AsNumber();
        Fine = rules.Get("FINE").AsNumber();
        Spacing = rules.Get("D").AsNumber();

        // Numbers that are not a lump of this many grains are not used: the lump is a new one then
        var isLump = numbers?.Length == Grains * NumbersPerGrain;
        _lump = _engine.Invoke(rules.Get(isLump ? "blankLump" : "newLump"));

        if (isLump)
        {
            _engine.Invoke(_unpack, _lump, Numbers(numbers!));
        }
    }

    public int Grains { get; }

    /// <summary>How many whole numbers make one unit of the room.</summary>
    public double Fine { get; }

    /// <summary>How far apart two grains rest.</summary>
    public double Spacing { get; }

    /// <summary>How far the grain that moved most went in the last settling.</summary>
    public double Moved => _lump.Get("moved").AsNumber();

    public int Pieces => (int)_lump.Get("pieces").AsNumber();

    /// <summary>Does what one person's hands did in one tick.</summary>
    /// <param name="tools">The whole numbers that packTools in lump.js wrote.</param>
    /// <param name="seat">Which person, so that everybody's holds have numbers of their own.</param>
    public void Apply(IReadOnlyList<int> tools, int seat)
    {
        var read = _engine.Invoke(_unpackTools, Numbers(tools), seat * ToolsEach);
        _engine.Invoke(_apply, _lump, read);
    }

    public void Settle(int iterations) => _engine.Invoke(_settle, _lump, iterations);

    /// <summary>Lets go of everything a person held.</summary>
    public void LetGo(int seat) => _engine.Invoke(_letGo, _lump, seat * ToolsEach, ToolsEach);

    /// <summary>For each grain x, y, z (in `Fine` parts of a unit), heat (0 to 255) and piece.</summary>
    public int[] Pack()
    {
        var packed = _engine.Invoke(_pack, _lump).AsArray();
        var numbers = new int[packed.Length];

        for (uint i = 0; i < numbers.Length; i++)
        {
            numbers[i] = (int)packed.Get(i).AsNumber();
        }

        return numbers;
    }

    private JsValue Numbers(IReadOnlyList<int> numbers)
    {
        var values = new JsValue[numbers.Count];

        for (var i = 0; i < values.Length; i++)
        {
            values[i] = numbers[i];
        }

        return new JsArray(_engine, values);
    }

    private static string ReadRules()
    {
        using var reader = new StreamReader(typeof(Lump).Assembly.GetManifestResourceStream("lump.js")!);
        return reader.ReadToEnd();
    }
}
