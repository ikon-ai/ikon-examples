/// <summary>What people call the gods.</summary>
public static class Names
{
    /// <summary>The names that gods have until they choose one: the colours of their light, in the order of GOD_COLORS in colors.ts.</summary>
    public static readonly string[] Colors = ["Amber", "Teal", "Rose", "Violet", "Lime", "Cobalt", "Coral", "Mint"];

    // The words of the sentences that the rules write, in Acts, Life, Vows, Prayers, Beliefs and Cards. A new sentence there adds its words here
    private const string RuleWords =
        """
        about across again air all always an and answer answered are as ask asked asking asleep at ate away back be because bed before bench berries boat
        brings brought bucket building builds built but by call came can carried caught celebrated chopping chops cliff cloud clouds cold could cross danced
        dances dancing day did dinner do doesn don done down dropped else empty enough even everybody everywhere eye falling far feel fell fetch few field
        finished fire first fish fishing flew flowers fly follow followed follows fond food for friend friends from full gathers getting goes going got ground
        guard hands happened harvest has have having head heavy her here hiding high hill him hit hold house how hung in into is isn it its join just keeps
        kept land lantern leave lifted likes listen lit little long look looked looking looks loud love loves made make may me mean missed more most moved my
        name need new night no nobody not nothing now of off on one only or others out over past people picked picking pie piled piles planted plants playing
        please possible rain rained request resting rock room said same sang sat say sea secret see seed seeds sheep shoes shrine singing sings sit sits sky
        small so somebody something sorry stand stands star stars still stones stood stopped such sure take takes talk talked talking tells thanks that the
        them then there they things think thinks this threw through thrown tie times to today told tomorrow tower tree trees twice two unsure up us voice
        walked walks wants was watches way we well went were what when who whole why will with wonders wood words work worked working world would yet you your
        """;

    private static readonly Regex Word = new(@"[\p{L}\p{N}]+");

    /// <summary>Every word that the world writes by itself: the rules' sentences, the ready lines and who lives there.</summary>
    private static readonly HashSet<string> Ordinary =
    [
        .. new[] { RuleWords }
            .Concat(Lines.Keys.Select(k => Lines.Words(k)!))
            .Concat(Cast.All.SelectMany(c => new[] { c.Name, c.Short }))
            .Concat(Enum.GetValues<Sign>().Select(s => Beliefs.Ready(new Happening(0, 0, s, "", "", 0, 0))).SelectMany(r => new[] { r.Name, r.Saying }))
            .SelectMany(text => Word.Matches(text).Select(w => w.Value.ToLowerInvariant())),
    ];

    /// <summary>
    /// Whether a name can't be told apart from the world's own words. A new name is put in the place of the old one wherever it is written,
    /// so somebody called "the" who takes another name would rewrite what everybody remembers.
    /// </summary>
    public static bool IsOrdinaryWord(string name) =>
        name.Trim().Length < 2 || Word.Matches(name).All(w => w.Value.All(char.IsDigit) || Ordinary.Contains(w.Value.ToLowerInvariant()));

    /// <summary>People speak of the god by the new name from now on, also about earlier days.</summary>
    /// <param name="name">A name that has been checked, or empty for the colour of their light. An ordinary word counts as empty.</param>
    public static void Rename(World world, string key, string name)
    {
        if (world.GodOf(key) is not { } god)
        {
            return;
        }

        name = name.Length > 0 && !IsOrdinaryWord(name) ? name : Colors[god.Color];
        world.Gods[world.Gods.IndexOf(god)] = god with { Name = name };
        Say(world, god.Name, name);
    }

    /// <summary>Takes away the names in a world from before names were checked.</summary>
    public static void DropUnchecked(World world)
    {
        foreach (var god in world.Gods.Where(g => g.Since == default).ToList())
        {
            Rename(world, god.Key, "");
            world.Gods = [.. world.Gods.Select(g => g.Key == god.Key ? g with { Since = DateTimeOffset.UnixEpoch } : g)];
        }
    }

    /// <summary>Puts another name in the place of one, everywhere in a world. A sentence that began with the old name begins with a capital letter again.</summary>
    /// <param name="isAnyCase">Also where it is written in other letter case, for a name that has to go for good.</param>
    public static void Say(World world, string old, string name, bool isAnyCase = false)
    {
        // One letter names nobody, and it is a word of its own in too many sentences
        if (old.Length < 2 || old == name)
        {
            return;
        }

        // The rules begin sentences with the name, so "mia" is also written "Mia"
        var written = isAnyCase || Life.Capital(old) == old ? Regex.Escape(old) : $"(?:{Regex.Escape(old)}|{Regex.Escape(Life.Capital(old))})";
        var word = new Regex($@"(?<![\p{{L}}\p{{N}}]){written}(?![\p{{L}}\p{{N}}])", isAnyCase ? RegexOptions.IgnoreCase | RegexOptions.CultureInvariant : RegexOptions.None);
        string New(string text) => word.Replace(text, found => found.Index == 0 || (found.Value != old && !isAnyCase) ? Life.Capital(name) : name);
        world.Story = [.. world.Story.Select(h => h with { Text = New(h.Text) })];
        world.Beliefs = [.. world.Beliefs.Select(b => b with { Name = New(b.Name), Saying = New(b.Saying), Because = New(b.Because) })];

        if (world.Prayer is { } prayer)
        {
            prayer.Words = New(prayer.Words);
        }

        foreach (var person in world.People)
        {
            person.Memories = [.. person.Memories.Select(m => m with { Text = New(m.Text) })];
            person.Thinks = person.Thinks.ToDictionary(t => t.Key, t => New(t.Value));
            person.Vow = person.Vow is { } vow ? vow with { Because = New(vow.Because) } : null;
        }
    }
}
