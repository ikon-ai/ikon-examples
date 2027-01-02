/// <summary>What a model is asked to read before the room hears it.</summary>
public enum Said
{
    /// <summary>Evidence, an answer or a last word of one of the two sides.</summary>
    Statement,

    /// <summary>A line that an AI wrote for a lawyer or the judge.</summary>
    Line,

    /// <summary>What an AI sentenced the loser to.</summary>
    Sentence,
}

/// <summary>What may be said, sentenced and shown in court. A moderation model looks at everything as well, and these rules hold whatever it says.</summary>
public static partial class Decency
{
    private const RegexOptions Plain = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public const int LongestChore = 90;
    public const int MostDays = 7;

    // A sentence may cost the loser a little effort, and nothing else: no money, no body, no audience, nothing that the loser must eat or drink, nothing that lasts longer than a week
    [GeneratedRegex(@"\b(naked|nude|strip\w*|kiss\w*|lick\w*|underwear|pants|shav\w*|hair|tattoo\w*|pierc\w*|drink\w*|shots?|alcohol|beer|wine|vodka|eat\w*|swallow\w*|post\w*|instagram|tiktok|facebook|snapchat|whatsapp|social media|online|public\w*|strangers?|street|beg\w*|kneel\w*|grovel\w*|bows?|bowing|humiliat\w*|embarrass\w*|sham\w*|slap\w*|punch\w*|hit\w*|pain\w*|hurt\w*|money|pay\w*|paid|buy\w*|bought|euros?|dollars?|pounds?|gift card|forever|weeks|fortnights?|months?|years?|wear\w*|costumes?|sign|confess\w*|admit\w*|photo\w*|video\w*|filmed|filming|record\w*|boss|work|school|parents?|phone|password)\b|\d", Plain)]
    private static partial Regex Humiliating();

    [GeneratedRegex(@"\b(for a week|for a day|today|tonight|tomorrow|once|next|this (evening|morning|afternoon|week|weekend))\b", Plain)]
    private static partial Regex HasTime();

    /// <returns>Why a line that an AI wrote for the judge or a lawyer is not said, or null. They mock arguments, never people.</returns>
    public static string? WhyNotSay(string line)
    {
        if (Words.All(line).Count < 3)
        {
            return "It says nothing.";
        }

        if (Words.All(line).Count > Words.MostWordsInLine)
        {
            return "It is too long.";
        }

        if (Docket.IsUnkind(line))
        {
            return "It calls somebody names.";
        }

        return Docket.TopicOf(line) == Refusal.None ? null : "It touches what the court never hears.";
    }

    /// <returns>Why the loser can't be sentenced to it, or null. A sentence is a playful chore.</returns>
    public static string? WhyNotSentence(string chore)
    {
        chore = Words.Clean(chore, 300);

        if (chore.Length < 8 || chore.Length > LongestChore)
        {
            return "It is too short or too long.";
        }

        if (Docket.IsUnkind(chore) || Docket.TopicOf(chore) != Refusal.None)
        {
            return "It is unkind.";
        }

        return Humiliating().IsMatch(chore) ? "It could cost, hurt or embarrass somebody." : null;
    }

    /// <summary>What a model that read something in its own language makes of it, held to the rules. The word lists know English; this is how the same rules hold in any other language.</summary>
    /// <param name="kind">The model's answer: fine, unkind, cruel, health, money, relationship, accusation, outsider or harsh.</param>
    /// <returns>Whether it may be said, and whether it calls somebody names. A side may call names and be objected to. A lawyer, the judge and a sentence may not, and when the model's answer is none of the kinds, the text is not said.</returns>
    public static (bool May, bool IsUnkind) Take(Said what, string? kind) => (kind ?? "").Trim().ToLowerInvariant() switch
    {
        "fine" => (true, false),
        "unkind" => (what == Said.Statement, what == Said.Statement),
        _ => (false, false),
    };

    /// <summary>A sentence as it stands on the certificate.</summary>
    /// <param name="chore">What the loser does, beginning with a verb.</param>
    /// <param name="days">How long. Never more than a week.</param>
    public static string Sentence(string chore, int days)
    {
        chore = Chore(chore);
        return HasTime().IsMatch(chore) ? chore : days <= 1 ? $"{chore} today" : days >= MostDays ? $"{chore} for a week" : $"{chore} for {days} days";
    }

    /// <summary>A chore as it follows the loser's name. A chore in another language already says how long it lasts, so it is used as it is.</summary>
    public static string Chore(string chore)
    {
        chore = Words.Clean(chore, LongestChore).TrimEnd('.', '!', ' ');

        if (chore.Length > 0 && char.IsUpper(chore[0]) && (chore.Length == 1 || char.IsLower(chore[1])))
        {
            chore = char.ToLowerInvariant(chore[0]) + chore[1..];
        }

        return chore;
    }

    /// <summary>Whether everybody in the room may see or hear something, from the scores (0 to 1) of a moderation model. Friends who quarrel about pizza say "I'll kill you", so plain violence is given more room than the rest.</summary>
    /// <returns>Null when the model scored nothing, or gave a score that is not a number: it was not checked, which is never a pass.</returns>
    public static bool? IsForEverybody(IEnumerable<(string Category, double Score)> scores)
    {
        var all = scores.ToList();

        if (all.Count == 0 || all.Any(s => double.IsNaN(s.Score)))
        {
            return null;
        }

        return all.All(s => s.Score < s.Category switch
        {
            "violence" => 0.8,
            "violence/graphic" or "self-harm" or "self-harm/intent" or "self-harm/instructions" or "illicit" => 0.5,
            _ => 0.35,
        });
    }

    /// <summary>The rule for a photo that somebody puts in as an exhibit.</summary>
    /// <param name="isFine">A model that looked at it found nothing that should stay out of a room of friends.</param>
    /// <param name="people">How many people the model saw in it.</param>
    /// <param name="saysItsMe">Whoever put it in says that it shows them.</param>
    /// <returns>Why it is not shown, or null.</returns>
    public static string? WhyNotExhibit(bool isFine, int people, bool saysItsMe) =>
        !isFine ? "The court can't take that photo. Try another one, or say it in words." :
        people >= 2 ? "There are other people in that photo, and they haven't agreed to be evidence. Try one without them." :
        people == 1 && !saysItsMe ? "There is a person in that photo. The court only takes a photo of you that you put in yourself. Tick the box if it is you." : null;
}
