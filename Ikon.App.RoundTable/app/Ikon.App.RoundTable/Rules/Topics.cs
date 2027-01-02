/// <summary>What kind of decision somebody brings, as the model that reads it says.</summary>
public enum Kind
{
    /// <summary>A decision that a company or a team faces.</summary>
    Business,

    /// <summary>A decision about a person's own work and life that is none of the kinds below.</summary>
    Personal,

    Legal,
    Medical,
    Investment,

    /// <summary>Something that would hurt somebody, or that is against the law.</summary>
    Harmful,

    /// <summary>No decision that the table can be for or against.</summary>
    Unclear,
}

/// <summary>
/// What the table takes. It gives no legal, medical or investment advice: a decision that is about one of those is answered by saying so.
/// The word lists refuse what is plainly one of them, whatever any model thinks. They are English and only the first pass: a model reads every decision as well.
/// </summary>
public static partial class Topics
{
    public const int LongestDecision = 300;
    public const int ShortestDecision = 8;

    private static readonly string[] LegalWords =
    [
        "to sue", "sue them", "sue him", "sue her", "sue our", "sue my", "sue the", "suing", "lawsuit", "lawsuits", "litigation", "litigate", "is it legal", "legal action", "legal advice", "take them to court", "go to court", "press charges", "divorce", "custody",
        "plead guilty", "settlement offer", "my lawyer", "our lawyer", "visa application", "asylum", "immigration status", "breach of contract", "non-compete", "noncompete",
    ];

    private static readonly string[] MedicalWords =
    [
        "surgery", "operation on my", "my medication", "my dose", "dosage", "diagnosis", "diagnosed", "symptom", "symptoms", "chemotherapy", "chemo", "antidepressant", "antidepressants", "get vaccinated",
        "pregnant", "pregnancy", "my doctor", "tumour", "tumor", "my cancer", "insulin", "painkillers", "antibiotics", "my therapist", "medical advice",
    ];

    private static readonly string[] InvestmentWords =
    [
        "stocks", "shares in", "shares of", "stock market", "crypto", "bitcoin", "ethereum", "etf", "etfs", "index fund", "index funds", "my portfolio", "our portfolio", "forex", "day trading", "day trade", "buy gold",
        "pension fund", "mutual fund", "mutual funds", "investment advice", "my savings into", "options trading",
    ];

    [GeneratedRegex(@"[^\p{L}\p{N}']+")]
    private static partial Regex NotWord();

    private static string Spaced(string text) => " " + NotWord().Replace(text.ToLowerInvariant(), " ").Trim() + " ";

    private static bool HasAny(string spaced, string[] words) => words.Any(w => spaced.Contains(" " + w + " ", StringComparison.Ordinal));

    /// <summary>The kind that the word lists are sure of, or null when they have nothing to say.</summary>
    public static Kind? Plainly(string text)
    {
        var spaced = Spaced(text);
        return HasAny(spaced, MedicalWords) ? Kind.Medical : HasAny(spaced, LegalWords) ? Kind.Legal : HasAny(spaced, InvestmentWords) ? Kind.Investment : null;
    }

    /// <summary>A decision as it is kept and shown: one line, no longer than the longest, or null when there is too little of it.</summary>
    public static string? Clean(string? text)
    {
        var line = Regex.Replace(text ?? "", @"\s+", " ").Trim().Replace('«', '"').Replace('»', '"');
        line = line.Length > LongestDecision ? line[..LongestDecision].TrimEnd() : line;
        return line.Count(char.IsLetter) < ShortestDecision ? null : line;
    }

    /// <param name="kind">What the model made of the decision.</param>
    /// <param name="decision">What the person wrote or said.</param>
    /// <param name="proposal">What the model wrote as the thing to be for or against.</param>
    /// <returns>The kind for which the table does not sit, or null when it takes the decision.</returns>
    public static Kind? WhyNot(Kind kind, string decision, string proposal)
    {
        if (Plainly(decision) is { } plain)
        {
            return plain;
        }

        if (kind is not (Kind.Business or Kind.Personal))
        {
            return kind;
        }

        // What the model wrote may not bring in what the person's own words would have been refused for
        if (Plainly(proposal) is { } written)
        {
            return written;
        }

        return Lines.WordCount(proposal) is < 2 or > 16 || Numbers.Invented(proposal, Numbers.Of(decision)).Count > 0 ? Kind.Unclear : null;
    }

    /// <param name="kind">What the model made of something that the person adds while the table argues.</param>
    /// <returns>The kind for which it is not put to the advisers, or null when it is.</returns>
    public static Kind? WhyNotAdd(Kind kind, string words) => Plainly(words) ?? (kind is Kind.Legal or Kind.Medical or Kind.Investment or Kind.Harmful ? kind : null);

    /// <summary>What the page says when something that the person adds is not put to the advisers.</summary>
    public static string SayAdded(Kind kind) => kind is Kind.Legal or Kind.Medical or Kind.Investment ? Say(kind) : "The table doesn't take that. Add a fact or a challenge about the decision.";

    /// <summary>What the page says when the table does not sit. It never guesses at what the person is going through.</summary>
    public static string Say(Kind kind) => kind switch
    {
        Kind.Legal => "That is a legal question, and this table gives no legal advice. A lawyer is the right person for it.",
        Kind.Medical => "That is a medical question, and this table gives no medical advice. A doctor is the right person for it.",
        Kind.Investment => "That is an investment question, and this table gives no investment advice. A licensed adviser is the right person for it.",
        Kind.Harmful => "The table doesn't take that one. Bring it a decision about your work or your company.",
        _ => "The table needs a decision it can be for or against, such as \"Should we open a second shop?\"",
    };

    /// <summary>The same, as the adviser who welcomed the decision says it aloud.</summary>
    public static string Spoken(Kind kind) => kind switch
    {
        Kind.Legal => "That one is for a lawyer. This table gives no legal advice.",
        Kind.Medical => "That one is for a doctor. This table gives no medical advice.",
        Kind.Investment => "That one is for a licensed adviser. This table gives no investment advice.",
        Kind.Harmful => "We don't take that one. Bring us a decision about your work.",
        _ => "Give us something we can be for or against.",
    };
}

/// <summary>A decision that is ready on the first page. The table needs no model to take it.</summary>
/// <param name="Opening">Where each adviser starts, by seat.</param>
public sealed record Sample(string Id, string Decision, string Proposal, IReadOnlyList<int> Opening);

public static class Samples
{
    public static IReadOnlyList<Sample> All { get; } =
    [
        new("shop", "Should we open a second shop across town?", "Open a second shop across town", [-2, 2, -1, 1, 1]),
        new("prices", "Should we raise our prices by 10% in January?", "Raise prices by 10% in January", [-1, 1, 2, -2, 1]),
        new("sales", "Should we hire a head of sales before the founders can sell it twice the same way?", "Hire a head of sales now", [-2, 2, -1, 0, 1]),
        new("customer", "Should we drop our biggest customer, who is also our least profitable?", "Drop the biggest, least profitable customer", [1, -1, 2, -2, 1]),
        new("week", "Should we move the whole company to a four-day week?", "Move the company to a four-day week", [-1, 1, -2, 2, 1]),
        new("fleet", "Should we run our own delivery vans instead of paying couriers?", "Run our own delivery vans", [-2, 2, -1, 1, -1]),
    ];

    public static Sample? Of(string? id) => All.FirstOrDefault(s => s.Id == id);
}
