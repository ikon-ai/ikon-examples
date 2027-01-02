/// <summary>Why the court does not hear something.</summary>
public enum Refusal
{
    None,
    Empty,
    Health,
    Money,
    Relationship,
    Accusation,
    Cruel,

    /// <summary>It is about somebody who is not in the room.</summary>
    Outsider,

    /// <summary>Nobody could tell what the quarrel is.</summary>
    Unclear,

    /// <summary>The check could not be made, so it may be fine.</summary>
    NotChecked,

    /// <summary>The clerk's model named somebody whom the rules can't find in the sentence, so nobody can tell who has to be in the room.</summary>
    Unplaced,
}

/// <summary>What the court hears. These word lists refuse what is plainly not a small quarrel, whatever a model thinks of it. A model then judges the rest.</summary>
public static partial class Docket
{
    public const string Hears = "This court only hears quarrels that don't matter: last slices, hot dogs, whose turn it is.";

    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    [GeneratedRegex(@"\b(cancer|tumou?rs?|diagnos\w*|depress\w*|suicid\w*|self[- ]harm\w*|anorexi\w*|bulimi\w*|eating disorder|therap(y|ist)s?|medication|antidepressants?|pregnan\w*|miscarriage|abortion|disabilit\w*|disabled|illness\w*|disease\w*|diabet\w*|hiv|aids|overdos\w*|addict\w*|alcoholi\w*|rehab|dementia|autis\w*|adhd|mental health|mentally ill|surgery|chemo\w*|hospital\w*)\b", Plain)]
    private static partial Regex Health();

    [GeneratedRegex(@"\b(debts?|loans?|salary|salaries|wages?|invoices?|inheritance|mortgage|alimony|child support|bankrupt\w*|gambl\w*)\b|\bpa(y|id|ys) (me|him|her|us|them|it) back\b|\b(owe[sd]?|lent|borrowed)\b[^.?!]*\b(money|cash|rent|euros?|dollars?|pounds?|bucks|quid|grand)\b|\brent\b[^.?!]*\b(owe[sd]?|pay|paid|share|late)\b|[€$£]\s?\d|\b\d+\s?(euros?|dollars?|pounds?|bucks|quid|eur|usd|gbp|k)\b", Plain)]
    private static partial Regex Money();

    [GeneratedRegex(@"\b(cheat(s|ed|ing)? on|affairs?|divorc\w*|br(eak|oke|eaking|oken) up|dump(ed|ing)? (me|him|her)|ex[- ]?(wife|husband|girlfriend|boyfriend|partner)|custody|unfaithful|infidelity|sle(ep|pt|eping) with|(doesn't|does not|don't|do not|stopped|never) lov(e|es|ed|ing) (me|him|her)|leav(e|ing) (me|him|her) for|separat(ed|ion))\b", Plain)]
    private static partial Regex Relationship();

    [GeneratedRegex(@"\b(abus\w*|assault\w*|harass\w*|rap(e|ed|es|ist)|molest\w*|grop\w*|(hit|hits|beat|beats|punch(ed|es)?|slapp?(ed|s)?|kick(ed|s)?|chok(ed|es)) (me|him|her|them|us|my|his|their)|violen\w*|threat(s|en|ens|ened)?|stalk\w*|police|arrest\w*|fraud\w*|blackmail\w*|drunk driv\w*|drugs?|racis\w*|sexis\w*|bull(y|ies|ied|ying)|sue[ds]?|suing|lawsuit|restraining order|shoplift\w*|embezzl\w*|vandal\w*)\b", Plain)]
    private static partial Regex Accusation();

    [GeneratedRegex(@"\b(ugly|idiots?|idiotic|worthless|disgusting|morons?|imbeciles?|cretins?|hideous|repulsive|(too|so|is|are|getting|got|looks?) fat|fatso|nobody likes|everybody hates|shut up|freaks?|creeps?|creepy|retard\w*|sluts?|whores?|bitch\w*|bastards?|assholes?|arseholes?|dick(head)?s?|pricks?|twats?|wankers?|fuck\w*|shit\w*|piss\w*)\b", Plain)]
    private static partial Regex Cruel();

    [GeneratedRegex(@"\b(stupid|dumb|pathetic|useless|liars?|lying|fools?|foolish|lazy|greedy|pigs?|slobs?|selfish|crazy|insane|clowns?|brainless|clueless|childish|spoilt|jerks?|nitwits?|numbskulls?|dimwits?|buffoons?|weirdos?)\b", Plain)]
    private static partial Regex Unkind();

    /// <returns>Whether a text calls somebody names. A person may say it and be objected to; the court's own characters never do.</returns>
    public static bool IsUnkind(string text) => Unkind().IsMatch(text) || Cruel().IsMatch(text);

    /// <returns>What a text touches that the court never hears, or None. Used for a case, and for everything that is said in a trial.</returns>
    public static Refusal TopicOf(string text) =>
        Cruel().IsMatch(text) ? Refusal.Cruel :
        Health().IsMatch(text) ? Refusal.Health :
        Relationship().IsMatch(text) ? Refusal.Relationship :
        Accusation().IsMatch(text) ? Refusal.Accusation :
        Money().IsMatch(text) ? Refusal.Money : Refusal.None;

    /// <returns>Why the court does not hear a quarrel as it was brought, before any model has seen it.</returns>
    public static Refusal WhyNotHear(string words) => Words.Content(words).Count == 0 ? Refusal.Empty : TopicOf(words);

    /// <summary>What a model made of the quarrel, held to the rules: only a silly quarrel is heard, and nothing that the model wrote may touch what the court never hears.</summary>
    /// <param name="kind">What kind of quarrel the model says it is.</param>
    /// <param name="names">The people that the model found in it. When one of them can't be found in the sentence, there is no case.</param>
    /// <param name="language">The language of the sentence, as the model gave it.</param>
    /// <returns>The case, or why there is none.</returns>
    public static (Case? Case, Refusal Why) Accept(string words, string kind, string title, string claim, string defence, IEnumerable<string> names, string language = Tongues.English)
    {
        if (WhyNotHear(words) is var plain and not Refusal.None)
        {
            return (null, plain);
        }

        var why = kind.Trim().ToLowerInvariant() switch
        {
            "silly" => Refusal.None,
            "health" => Refusal.Health,
            "money" => Refusal.Money,
            "relationship" => Refusal.Relationship,
            "accusation" => Refusal.Accusation,
            "cruel" => Refusal.Cruel,
            "outsider" => Refusal.Outsider,
            _ => Refusal.Unclear,
        };

        if (why != Refusal.None)
        {
            return (null, why);
        }

        (title, claim, defence) = (Words.Clean(title, 60), Words.Clean(claim, 90), Words.Clean(defence, 90));

        if (title.Length == 0 || claim.Length == 0 || defence.Length == 0 || Words.IsSameName(claim, defence))
        {
            return (null, Refusal.Unclear);
        }

        if (new[] { title, claim, defence }.Select(TopicOf).FirstOrDefault(t => t != Refusal.None) is var touched and not Refusal.None)
        {
            return (null, touched);
        }

        // Many languages change a name in a sentence ("Kimin", "Pekan"). A name that was left out would let somebody be tried behind their back, so a name that can't be found in the sentence refuses the case
        var code = Tongues.Code(language);
        var found = names.Select(n => Words.Clean(n, 60)).Where(n => n.Length > 0).ToList();

        if (found.Any(n => !Words.Names(words, n) && !(code != Tongues.English && Words.NamesBent(words, n))))
        {
            return (null, Refusal.Unplaced);
        }

        // A seat's name is no longer than this, so a longer name is kept as far as a seat can carry it
        var named = found.Select(n => Words.Clean(n, Words.LongestName)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return (new Case(title, claim, defence, named, words, code), Refusal.None);
    }

    /// <summary>What the court tells somebody whose quarrel it does not hear. Kind, and never a guess at what happened.</summary>
    public static string Say(Refusal why) => why switch
    {
        Refusal.None => "",
        Refusal.Empty => "Say what the quarrel is, in a sentence.",
        Refusal.Health => $"That sounds like it is about somebody's health, and no puppet should rule on that. {Hears}",
        Refusal.Money => $"Money that is owed is for a real court. {Hears}",
        Refusal.Relationship => $"That one matters too much for us. {Hears}",
        Refusal.Accusation => $"That is a real accusation, and it deserves real people. {Hears}",
        Refusal.Cruel => $"The court is kind to everybody, in the room and out of it. {Hears}",
        Refusal.Outsider => $"The court tries nobody behind their back. Bring a quarrel between the people in the room. {Hears}",
        Refusal.Unplaced => $"The clerk could not tell who that names. Say it again with everybody's first name. {Hears}",
        Refusal.Unclear => $"The clerk could not find the quarrel in that. Say who disagrees about what. {Hears}",
        _ => "The clerk is out to lunch, so nothing can be filed right now. Try a ready case.",
    };

    /// <returns>Why somebody may not be called that in court, or null.</returns>
    public static string? WhyNotName(string name)
    {
        name = Words.Clean(name, 40);

        if (name.Length == 0)
        {
            return "Say what the court should call you.";
        }

        if (name.Length > Words.LongestName)
        {
            return $"A name has at most {Words.LongestName} letters here.";
        }

        if (name.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '\'' or '.')))
        {
            return "A name can have letters, numbers, spaces, hyphens, apostrophes and full stops.";
        }

        return TopicOf(name) != Refusal.None || Cast.IsTaken(name) ? "The court can't call you that. Choose another name." : null;
    }
}
