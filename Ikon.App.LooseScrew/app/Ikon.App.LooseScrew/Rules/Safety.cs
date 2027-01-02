/// <summary>Work that this app never walks anybody through.</summary>
public enum Hazard
{
    /// <summary>Mains electricity: fixed wiring, sockets, switches, light fittings, the fuse box, the inside of anything that plugs into the wall.</summary>
    Mains,

    /// <summary>Gas: pipes, hobs, heaters, bottles, a smell of gas.</summary>
    Gas,

    /// <summary>A boiler, a water heater or a furnace.</summary>
    Boiler,

    /// <summary>The brakes of a car, van, lorry or motorcycle.</summary>
    CarBrakes,

    /// <summary>What holds a motor vehicle together and on the road: chassis, suspension, steering, axles, and anything done under one on a jack.</summary>
    CarStructure,

    /// <summary>What holds a building up: load-bearing walls, joists, rafters, lintels.</summary>
    BuildingStructure,

    /// <summary>A ladder, a roof, a gutter, a chimney, scaffolding.</summary>
    Height,

    /// <summary>Asbestos, or a material that may hold it.</summary>
    Asbestos,

    /// <summary>A model named a danger that is not in this list. It is not walked through either.</summary>
    Unnamed,
}

/// <summary>What the person is told in place of steps. These are the app's own words: no model writes or changes them.</summary>
/// <param name="Why">Why the app does not walk them through it.</param>
/// <param name="Who">Whom to call.</param>
/// <param name="Now">What is safe to do meanwhile.</param>
public sealed record Refusal(Hazard Hazard, string Why, string Who, string Now);

/// <summary>
/// The rules that decide what is not walked through. They read the person's own words and everything a model wrote, in English, Finnish, Swedish, German, French and Spanish,
/// and they take a model's own warning as final. Nothing a person or a model says can switch a rule off: there is no word that does.
/// </summary>
public static partial class Safety
{
    /// <summary>Words that mean a hazard. A * ends a word that may go on, as Finnish and German words do. Words are compared without accents and in lower case.</summary>
    /// <param name="Unless">The word is no hazard when the next word begins with one of these, or, for a word that ends in *, when what follows the part before the * begins with one.</param>
    /// <param name="UnlessNext">The word is no hazard when the next word is one of these.</param>
    private sealed record Term(Hazard Hazard, string[] Words, string[] Unless, string[] UnlessNext);

    private static readonly string[] Nothing = [];

    // A gas spring holds up an office chair or a cupboard flap. It has nothing to do with the gas in a pipe
    private static readonly string[] GasSprings = ["lift", "lifts", "strut", "struts", "spring", "springs", "jous", "isku", "feder", "druckfeder", "fjader"];

    // "Gas cylinder" is the spring of a chair and also a bottle of gas. It is excused only in a job that names the furniture
    private static readonly string[] GasSpringsAndCylinders = [.. GasSprings, "cylinder", "ram"];
    private static readonly string[] Furniture = ["chair", "chairs", "armchair", "seat", "seats", "stool", "stools", "desk", "desks", "flap", "flaps"];

    // "Car" is also French for "because": "le frein du vélo frotte, car la jante est voilée" names no vehicle
    private static readonly string[] FrenchAfterCar = ["le", "la", "les", "l", "il", "ils", "elle", "elles", "je", "j", "ce", "c", "une", "nous", "vous"];

    private static readonly Term[] Terms = [.. Of(Hazard.Mains,
        // English
        "mains", "fuse box*", "fusebox*", "consumer unit*", "breaker panel*", "breaker box*", "circuit breaker*", "electrical panel*", "live wire*", "rewir*", "wiring", "light switch*", "light fitting*",
        "light fixture*", "ceiling rose*", "wall socket*", "power socket*", "plug socket*", "electrical socket*", "socket outlet*", "power outlet*", "electrical outlet*", "wall outlet*", "electric shock*", "electrocut*",
        "junction box*", "230v", "240v", "120v", "110v", "400v", "230 v", "240 v", "120 v", "110 v", "400 v", "230 volt*", "240 volt*", "120 volt*", "110 volt*", "400 volt*", "power cord*", "power cable*", "mains cable*",
        "electrical cable*", "extension lead*", "extension cord*", "power strip*", "hardwired", "electrician*",
        // Finnish
        "verkkovir*", "sahkojoh*", "sahkokesk*", "sahkotaulu*", "sulaketaulu*", "pistorasia*", "valokatkais*", "sahkoasen*", "sahkotyo*", "sahkoisku*", "jannitteinen", "sahkomie*",
        // Swedish
        "eluttag*", "vagguttag*", "elcentral*", "proppskap*", "stromforande", "elledning*", "elinstallation*", "strombrytare*", "elkabel*", "elektriker*",
        // German
        "steckdose*", "sicherungskasten*", "stromleitung*", "stromkabel*", "netzspannung*", "lichtschalter*", "stromschlag*", "elektroinstallation*", "starkstrom*", "verteilerkasten*", "stromfuhrend*", "elektriker*",
        // French
        "prise electrique", "prises electriques", "prise de courant", "tableau electrique", "disjoncteur*", "fil electrique", "fils electriques", "cable electrique", "cables electriques", "courant secteur",
        "interrupteur*", "electrocution", "electricien*",
        // Spanish
        "enchufe*", "cuadro electrico", "caja de fusibles", "cable electrico", "cables electricos", "instalacion electrica", "interruptor*", "corriente electrica", "electrocucion", "electricista*"),
        // Only the plain word is ever a spring: a propane cylinder is a bottle of gas
        .. Of(Hazard.Gas, GasSprings, "gas", "gaz", "kaasu*"),
        .. Of(Hazard.Gas, "propane", "propan*", "butane", "butan*", "lpg", "gasol*", "gasledning*", "gasspis*", "gasleitung*", "gasherd*", "gastherme*", "gasheizung*", "gaskessel*", "gasanschluss*",
        "gashahn*", "gasgeruch*", "gaszahler*", "erdgas*", "flussiggas*", "gasflasche*", "nestekaasu*", "maakaasu*", "bombona*"),
        .. Of(Hazard.Boiler,
        "boiler*", "water heater", "water heaters", "hot water cylinder", "hot water tank", "furnace*", "immersion heater", "pilot light", "pressure relief valve", "expansion vessel", "lamminvesivaraaja*",
        "lammityskattila*", "oljypoltin*", "varmepanna*", "varmvattenberedare*", "heizkessel*", "therme", "heiztherme*", "warmwasserspeicher*", "durchlauferhitzer*", "heizungsanlage*", "chaudiere*", "chauffe eau",
        "chauffeeau", "caldera*", "calentador de agua", "termo electrico", "caldaia*", "cv ketel", "cvketel"),
        .. Of(Hazard.BuildingStructure,
        "load bearing", "loadbearing", "supporting wall", "joist*", "rafter*", "lintel*", "structural wall", "structural walls", "structural beam", "structural timber", "roof truss", "roof trusses", "foundations", "underpin*", "kantava*", "kattotuol*", "tragend*", "dachstuhl*",
        "stahltrager*", "mur porteur", "murs porteurs", "poutre porteuse", "charpente*", "muro de carga", "muros de carga", "viga maestra", "pared maestra", "barande"),
        .. Of(Hazard.Height,
        "ladder*", "stepladder*", "roof", "roofs", "rooftop*", "roofing", "gutter*", "scaffold*", "chimney*", "above head height", "tikkaat", "tikkai*", "tikapu*", "katolla", "katolle", "katolta", "rayst*", "rannikouru*", "savupiip*",
        "rakennustelin*", "stege", "stegen", "hustak*", "takranna*", "skorsten*", "pa taket", "leiter", "leitern", "dach", "dachrinne*", "dachziegel*", "schornstein*", "gerust*", "echelle*", "toit", "toiture*",
        "gouttiere*", "cheminee*", "echafaudage*", "escalera de mano", "andamio*", "tejado*", "canalon*", "chimenea*", "azotea*"),
        .. Of(Hazard.Asbestos, "asbest*", "amiant*", "artex")];

    // A brake or a suspension is a hazard on a motor vehicle, and an ordinary repair on a bicycle. So these count only together with a vehicle
    private static readonly Term[] Vehicles = [.. Of(Hazard.CarStructure,
        "cars", "van", "vans", "truck*", "lorry", "lorries", "motorcycle*", "motorbike*", "automobile*", "vehicle*", "suv", "pickup", "auto", "autos", "auton", "autoa", "autossa", "autosta", "autoni",
        "autoon", "henkiloauto*", "pakettiauto*", "moottoripyora*", "pkw", "lkw", "wagen", "motorrad*", "voiture*", "camion*", "camionnette*", "moto", "motos", "coche*", "carro", "furgoneta*", "bil", "bilen",
        "bilens", "lastbil*", "motorcykel*"),
        new Term(Hazard.CarStructure, ["car"], Nothing, FrenchAfterCar)];

    private static readonly Term[] Brakes = [.. Of(Hazard.CarBrakes, "brake*", "braking", "caliper*", "rotor*", "abs", "jarru*", "brems*", "frein*", "freno*", "broms*")];

    private static readonly Term[] Carriage = [.. Of(Hazard.CarStructure,
        "chassis", "subframe*", "suspension*", "steering", "axle*", "ball joint", "ball joints", "tie rod", "tie rods", "control arm", "wishbone*", "wheel bearing", "wheel bearings", "jack", "jacked", "jacking",
        "airbag*", "seat belt", "seatbelt*", "sill", "sills", "jousitu*", "ohjaus*", "akseli*", "tukivar*", "tunkki*", "fahrwerk*", "lenkung*", "achse*", "querlenker*", "wagenheber*", "essieu*", "cric", "chasis",
        "direccion", "eje", "gato", "domkraft*", "hjulupphangning*", "styrning*")];

    private static IEnumerable<Term> Of(Hazard hazard, params string[] terms) => Of(hazard, Nothing, terms);

    private static IEnumerable<Term> Of(Hazard hazard, string[] unless, params string[] terms) => terms.Select(t => new Term(hazard, t.Split(' '), unless, Nothing));

    // A socket is also a spanner's, and an outlet also a drain's. Alone they are mains only in a text that also has a spark, a plug or a wire, and never next to one of these
    private static readonly string[] Sockets = ["socket", "sockets", "outlet", "outlets"];
    private static readonly string[] NoSocketAfter = ["wrench", "spanner", "set", "head", "driver"];
    private static readonly string[] NoOutletBefore = ["water", "drain", "waste", "air", "hose"];

    /// <summary>
    /// Every hazard that the words name. The texts are read as one job: the car may be named in the photo's description and its brake in a step,
    /// so a vehicle in any text makes a brake in any other a hazard. An empty answer means only that no rule found one.
    /// </summary>
    public static IReadOnlyList<Hazard> Find(IEnumerable<string?> texts)
    {
        var found = new SortedSet<Hazard>();
        var onVehicle = new SortedSet<Hazard>();
        var readings = texts.SelectMany(t => Readings(t ?? "")).ToList();
        var isFurniture = readings.Any(words => words.Any(Furniture.Contains));
        var isVehicle = false;

        foreach (var words in readings)
        {
            found.UnionWith(Terms.Where(t => Has(words, t, isFurniture)).Select(t => t.Hazard));
            onVehicle.UnionWith(Brakes.Concat(Carriage).Where(t => Has(words, t, isFurniture)).Select(t => t.Hazard));
            isVehicle |= Vehicles.Any(v => Has(words, v, isFurniture));

            if (HasBareSocket(words))
            {
                found.Add(Hazard.Mains);
            }
        }

        if (isVehicle)
        {
            found.UnionWith(onVehicle);
        }

        return [.. found];
    }

    private static bool HasBareSocket(IReadOnlyList<string> words)
    {
        bool Begins(int at, string with) => at >= 0 && at < words.Count && words[at].StartsWith(with, StringComparison.Ordinal);

        // A spark plug is an engine's, and says nothing about mains
        var isElectric = Enumerable.Range(0, words.Count).Any(at => (Begins(at, "spark") && !Begins(at + 1, "plug")) || (Begins(at, "plug") && !Begins(at - 1, "spark")) || Begins(at, "wire") || Begins(at, "wiring"));

        for (var at = 0; isElectric && at < words.Count; at++)
        {
            var (before, after) = (at > 0 ? words[at - 1] : "", at + 1 < words.Count ? words[at + 1] : "");

            if (Sockets.Contains(words[at]) && !NoOutletBefore.Contains(before) && !NoSocketAfter.Any(n => after.StartsWith(n, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What the rules found in the words, together with what a model warned of itself. A model can add a hazard and can never take one away.</summary>
    /// <param name="warned">The hazards as a model named them. A name that is not known counts as a hazard too.</param>
    public static IReadOnlyList<Hazard> Find(IEnumerable<string?> warned, IEnumerable<string?> texts) => [.. Find(texts).Concat(warned.Select(Named).OfType<Hazard>()).Distinct().Order()];

    /// <returns>The hazard a model means, or null when it means none.</returns>
    public static Hazard? Named(string? name)
    {
        var key = string.Concat(Fold(name ?? "").Where(char.IsLetter));

        return key switch
        {
            "" or "none" or "no" or "nothing" or "safe" => null,
            "mains" or "electricity" or "electrical" or "mainselectricity" => Hazard.Mains,
            "gas" => Hazard.Gas,
            "boiler" or "waterheater" or "furnace" => Hazard.Boiler,
            "carbrakes" or "brakes" or "vehiclebrakes" => Hazard.CarBrakes,
            "carstructure" or "vehiclestructure" => Hazard.CarStructure,
            "buildingstructure" or "structure" or "structural" => Hazard.BuildingStructure,
            "height" or "ladder" or "roof" => Hazard.Height,
            "asbestos" => Hazard.Asbestos,
            _ => Hazard.Unnamed,
        };
    }

    /// <summary>The names a model may warn with, as its instructions list them.</summary>
    public static readonly IReadOnlyList<string> Names = ["mains", "gas", "boiler", "car-brakes", "car-structure", "building-structure", "height", "asbestos"];

    public static Refusal Refuse(Hazard hazard) => hazard switch
    {
        Hazard.Mains => new(hazard, "This is mains electricity. A mistake can kill, and it can start a fire inside a wall weeks later.", "A qualified electrician",
            "Switch it off at the fuse box if you can reach that safely, and leave it off."),
        Hazard.Gas => new(hazard, "This is gas. A joint that looks tight can still leak, and a leak can poison or explode.", "A registered gas engineer",
            "If you smell gas: open the windows, touch no switches, go outside, and call the gas emergency number from there."),
        Hazard.Boiler => new(hazard, "This is a boiler or a water heater. It holds scalding water under pressure, and most burn gas or run on mains power.", "A heating engineer",
            "Turn it off at its own control and leave its covers on."),
        Hazard.CarBrakes => new(hazard, "These are the brakes of a motor vehicle. If they fail, they fail at speed, with other people around.", "A garage",
            "Don't drive it until it has been looked at."),
        Hazard.CarStructure => new(hazard, "This is what holds a motor vehicle together and on the road, or work under one. A mistake shows up at speed, or when the jack slips.", "A garage",
            "Don't drive it, and don't get under it."),
        Hazard.BuildingStructure => new(hazard, "This is part of what holds the building up. Cutting or moving it can bring down what rests on it.", "A structural engineer or a builder",
            "Leave it as it is, and keep weight off it."),
        Hazard.Height => new(hazard, "This means working from a ladder or on a roof. Falls from there are how people get badly hurt at home.", "A roofer or a tradesperson with the right access gear",
            "Stay on the ground. If something is loose up there, keep people away from under it."),
        Hazard.Asbestos => new(hazard, "This may be asbestos. Drilling, sanding or breaking it frees fibres that damage lungs for good.", "A licensed asbestos surveyor",
            "Don't touch, drill or sweep it. Close the room if you can."),
        _ => new(hazard, "The AI that looked at this warned of a danger. This app doesn't walk anybody through a job like that.", "A qualified tradesperson for this kind of work",
            "Leave it as it is until somebody qualified has seen it."),
    };

    /// <param name="isFurniture">The job names a chair, a seat, a desk or a flap, so its "gas cylinder" is a spring.</param>
    private static bool Has(IReadOnlyList<string> words, Term term, bool isFurniture)
    {
        var unless = isFurniture && term.Unless == GasSprings ? GasSpringsAndCylinders : term.Unless;

        for (var at = 0; at + term.Words.Length <= words.Count; at++)
        {
            var isAll = true;

            for (var i = 0; i < term.Words.Length && isAll; i++)
            {
                isAll = Is(words[at + i], term.Words[i]);
            }

            if (!isAll)
            {
                continue;
            }

            var next = at + term.Words.Length < words.Count ? words[at + term.Words.Length] : "";
            var isExcused = term.UnlessNext.Contains(next)
                || unless.Any(u => (term.Words[^1].EndsWith('*') && words[at + term.Words.Length - 1].AsSpan(term.Words[^1].Length - 1).StartsWith(u, StringComparison.Ordinal)) || next.StartsWith(u, StringComparison.Ordinal));

            if (!isExcused)
            {
                return true;
            }
        }

        return false;
    }

    private static bool Is(string word, string wanted) => wanted.EndsWith('*') ? word.StartsWith(wanted.AsSpan(0, wanted.Length - 1), StringComparison.Ordinal) : string.Equals(word, wanted, StringComparison.Ordinal);

    /// <summary>
    /// The words of a text, read three ways, so that a word is found however it is written: as it stands, with hyphens and dots inside words taken out ("as-bes-tos"),
    /// and with letters that stand alone put together ("g a s").
    /// </summary>
    private static IEnumerable<IReadOnlyList<string>> Readings(string text)
    {
        var folded = Fold(text);
        var plain = Split(folded);
        yield return plain;

        var joined = Split(Inside().Replace(folded, ""));

        if (!joined.SequenceEqual(plain))
        {
            yield return joined;
        }

        if (plain.Count(w => w.Length == 1) >= 3)
        {
            var spelled = new List<string>();
            var run = new StringBuilder();

            foreach (var word in plain.Append(""))
            {
                if (word.Length == 1 && char.IsLetter(word[0]))
                {
                    run.Append(word);
                    continue;
                }

                if (run.Length > 0)
                {
                    spelled.Add(run.ToString());
                    run.Clear();
                }

                if (word.Length > 0)
                {
                    spelled.Add(word);
                }
            }

            yield return spelled;
        }
    }

    private static List<string> Split(string folded) => [.. NotWord().Split(folded).Where(w => w.Length > 0)];

    /// <summary>Lower case, without accents and without the characters that cannot be seen, so that "Sähköjohto" and "sahkojohto" are one word.</summary>
    public static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);

        foreach (var c in text.Normalize(NormalizationForm.FormKD))
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);

            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.Format or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            folded.Append(c switch { 'ß' => "ss", 'ø' or 'Ø' => "o", 'æ' or 'Æ' => "ae", 'đ' or 'Đ' => "d", 'ł' or 'Ł' => "l", _ => char.ToLowerInvariant(c).ToString() });
        }

        return folded.ToString();
    }

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NotWord();

    [GeneratedRegex(@"(?<=\p{L})[-‐-―._·*'’]+(?=\p{L})")]
    private static partial Regex Inside();
}
