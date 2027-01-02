/// <summary>What kind of question a sentence is. An open one invites the other side to talk, a closed one can be answered in a word.</summary>
public enum Asking
{
    None,
    Open,
    Closed,
}

/// <summary>Whether somebody's words take the number that is on the table.</summary>
public enum Taking
{
    No,

    /// <summary>They may have meant it: "sounds good", or "deal" when no number was just named. The other side asks before anything is agreed.</summary>
    Maybe,

    Yes,
}

/// <summary>
/// Word rules for spoken English: what is a question and of which kind, what is a filler, what accepts an offer, what acknowledges the other side, what presses them.
/// The rules read the words and, where a recognizer wrote them, commas, full stops and question marks. No question is found by its mark alone unless it has three words.
/// </summary>
public static class Words
{
    // What invites an answer of more than a word. "How much", "how many", "how long" and the like ask for one figure and are closed
    private static readonly string[] OpenStarts = ["tell me", "walk me through", "talk me through", "describe", "explain", "help me understand"];
    private static readonly string[] HowClosed = ["much", "many", "long", "often", "soon", "far", "old", "big", "late", "quickly", "fast", "about"];

    private static readonly string[] Verbs =
    [
        "do", "does", "did", "is", "are", "was", "were", "can", "could", "will", "would", "should", "have", "has", "had", "may", "might", "shall",
        "don't", "doesn't", "didn't", "isn't", "aren't", "wasn't", "weren't", "can't", "couldn't", "won't", "wouldn't", "shouldn't", "haven't", "hasn't",
    ];

    private static readonly string[] Which = ["when", "where", "who", "which", "whose"];

    // After a verb that can open a question, one of these makes it a question and not a statement such as "is fine" or "can do"
    private static readonly string[] Subjects = ["you", "we", "i", "they", "it", "there", "that", "this", "he", "she", "your", "the", "our", "any", "anyone", "anything", "something", "someone", "these", "those", "my"];

    // Words in front of a question or an answer that are not part of it: "so, what would", "and can you", "okay, why"
    private static readonly string[] Leads = ["so", "and", "but", "okay", "ok", "well", "right", "now", "then", "also", "sorry", "please", "look", "listen", "alright", "yes", "no", "yeah", "hmm", "oh"];

    // In front of an acceptance these mean the same as it: "fine, deal", "all right, we have a deal"
    private static readonly string[] Nods = ["okay", "ok", "well", "right", "alright", "all", "yes", "yeah", "yep", "oh", "fine", "good", "great", "perfect", "sure", "so", "and", "then"];

    public static readonly IReadOnlyList<string> Fillers = ["um", "uh", "uhm", "umm", "er", "erm", "hmm", "you know", "i mean", "sort of", "kind of", "basically", "actually", "literally", "honestly"];

    // "What kind of", "that sort of" and "kind of you" are ordinary speech, and so is "do you know"
    private static readonly string[] BeforeKind = ["what", "which", "a", "this", "that", "the", "any", "some", "one", "every", "each", "another", "same"];
    private static readonly string[] AfterKind = ["you", "him", "her", "them", "us", "me"];
    private static readonly string[] BeforeYouKnow = ["do", "did", "don't", "didn't", "if", "would", "should", "to", "as", "let"];

    // Said as the whole sentence, these take the number on the table
    private static readonly string[] Strong =
    [
        "deal", "it's a deal", "it is a deal", "that's a deal", "we have a deal", "you have a deal", "you've got a deal", "you got a deal", "agreed", "i accept", "we accept", "i accept that", "we accept that",
        "i'll take it", "we'll take it", "i will take it", "we will take it", "i'll take that", "we'll take that", "let's shake on it", "let's shake on that",
    ];

    // Said as the whole sentence, these may take it, or may only be polite
    private static readonly string[] Weak =
    [
        "i agree", "we agree", "that works", "works for me", "works for us", "sounds good", "let's do it", "let's do that", "i can do that", "we can do that", "i can live with that", "we can live with that",
        "that's fine", "that is fine", "fine by me",
    ];

    // After an acceptance these change nothing: "deal then", "that works for me", "agreed, thank you"
    private static readonly string[] Tails = ["then", "to", "on", "at", "with", "that", "it", "for", "me", "us", "thanks", "thank", "you", "today", "now", "please", "too", "a", "thousand", "percent", "weeks", "people", "euros", "is"];

    // A sentence with one of these takes nothing
    private static readonly string[] Refusing = ["not", "no", "never", "cannot", "without", "unless", "if", "but", "only", "nobody", "nothing", "none", "neither", "nor"];

    // A sentence with one of these makes what was said before it depend on something
    private static readonly string[] Conditions = ["if", "unless", "but", "only", "provided", "except", "however", "assuming", "once", "when"];

    private static readonly string[] Yes = ["yes", "yeah", "yep", "yup", "sure", "correct", "right", "exactly", "absolutely", "agreed", "deal", "definitely", "indeed", "okay", "ok"];
    private static readonly string[] YesAround = ["we", "do", "i", "that's", "that", "is", "it", "fine", "good", "great", "please", "alright", "all", "then", "so", "oh", "well", "thanks", "thank", "you"];

    private static readonly string[] Acknowledging =
    [
        "i understand", "i hear you", "that makes sense", "makes sense", "fair enough", "that's fair", "fair point", "good point", "thank you", "thanks", "i appreciate", "appreciate that",
        "i'm sorry", "i am sorry", "sorry to hear", "sorry about", "you're right", "you are right", "i get that", "understood",
    ];

    private static readonly string[] Pressing =
    [
        "take it or leave it", "final offer", "last offer", "ridiculous", "nonsense", "waste of time", "wasting my time", "or else", "non-negotiable", "not negotiable", "absurd", "insulting", "you people",
    ];

    /// <summary>The words of a text, without numbers in digits and without marks.</summary>
    public static List<string> Of(string text) => [.. Figures.Tokens(text).Where(Figures.IsWord)];

    /// <summary>How many words somebody said. A number in digits counts as one word.</summary>
    public static int Count(string text) => Figures.Tokens(text).Count(t => char.IsLetterOrDigit(t[0]));

    /// <summary>The sentences of a text, each as its tokens. A full stop, a question mark or an exclamation mark ends one.</summary>
    public static List<List<string>> Sentences(string text)
    {
        var sentences = new List<List<string>>();
        var current = new List<string>();

        foreach (var token in Figures.Tokens(text))
        {
            if (token is "." or "!" or "?")
            {
                if (token == "?")
                {
                    current.Add(token);
                }

                if (current.Count > 0)
                {
                    sentences.Add(current);
                    current = [];
                }

                continue;
            }

            current.Add(token);
        }

        if (current.Count > 0)
        {
            sentences.Add(current);
        }

        return sentences;
    }

    /// <summary>The parts of a sentence between its commas, each as its words.</summary>
    private static List<List<string>> Clauses(IReadOnlyList<string> sentence)
    {
        var clauses = new List<List<string>>();
        var current = new List<string>();

        foreach (var token in sentence)
        {
            if (token is "," or ";" or ":")
            {
                clauses.Add(current);
                current = [];
            }
            else if (Figures.IsWord(token))
            {
                current.Add(token);
            }
        }

        clauses.Add(current);
        return [.. clauses.Where(c => c.Count > 0)];
    }

    /// <summary>Whether a word says no: "not", "never", "nobody", and every word that ends in "n't".</summary>
    public static bool IsNo(string word) => word is "not" or "no" or "never" or "cannot" or "without" or "nobody" or "nothing" or "none" or "neither" or "nor" || word.EndsWith("n't", StringComparison.Ordinal);

    /// <summary>What one sentence asks. A statement asks nothing, even with a question mark that a recognizer put after "okay".</summary>
    public static Asking Ask(IReadOnlyList<string> sentence)
    {
        var hasMark = sentence.Count > 0 && sentence[^1] == "?";
        var clauses = Clauses(sentence);

        // A clause after a comma can be the question: "I see, so what would work for you". Only the last clause has the sentence's mark
        for (var i = 0; i < clauses.Count; i++)
        {
            if (AskIn(clauses[i], hasMark && i == clauses.Count - 1) is var asked and not Asking.None)
            {
                return asked;
            }
        }

        // Anything else that ends in a question mark and has three words asks for a yes or a no: "you can do forty?"
        var words = sentence.Where(Figures.IsWord).ToList();
        return hasMark && words.Count - Lead(words) >= 3 ? Asking.Closed : Asking.None;
    }

    private static int Lead(List<string> words)
    {
        var start = 0;

        while (start < words.Count - 1 && Leads.Contains(words[start], StringComparer.Ordinal))
        {
            start++;
        }

        return start;
    }

    private static Asking AskIn(List<string> clause, bool hasMark)
    {
        var start = Lead(clause);

        if (clause.Count - start < 2)
        {
            return Asking.None;
        }

        var (first, second) = (clause[start], clause[start + 1]);
        var rest = string.Join(' ', clause.Skip(start));

        if (OpenStarts.Any(open => rest == open || rest.StartsWith(open + " ", StringComparison.Ordinal)))
        {
            return Asking.Open;
        }

        switch (first)
        {
            case "how":
                // "How nice of you" and "how we work is simple" ask nothing: a question has a verb after "how"
                return HowClosed.Contains(second, StringComparer.Ordinal) ? Asking.Closed : Verbs.Contains(second, StringComparer.Ordinal) || second == "come" || hasMark ? Asking.Open : Asking.None;

            case "what" or "why":
                if (hasMark)
                {
                    return Asking.Open;
                }

                // "What a mess" and "what I need is": a question word is followed by a verb or by the thing asked about
                if (second is "i" or "we" or "a" or "an")
                {
                    return Asking.None;
                }

                // "What matters to us is quality" states something. "What kind of boxes are you after" asks
                if (first == "what" && !Verbs.Contains(second, StringComparer.Ordinal))
                {
                    for (var i = start + 2; i < clause.Count - 1; i++)
                    {
                        if (clause[i] is "is" or "are" or "was" && !Subjects.Contains(clause[i + 1], StringComparer.Ordinal))
                        {
                            return Asking.None;
                        }
                    }
                }

                return Asking.Open;
        }

        if (Which.Contains(first, StringComparer.Ordinal))
        {
            // "When do you need them" asks. "When you order a thousand, we print in-house" does not: a verb has to follow, at once or after "who else" and "which day"
            var hasVerb = Verbs.Contains(second, StringComparer.Ordinal) || first != "when" && first != "where" && clause.Skip(start + 1).Take(3).Any(w => w == "else" || Verbs.Contains(w, StringComparer.Ordinal));
            return hasMark || hasVerb ? Asking.Closed : Asking.None;
        }

        return Verbs.Contains(first, StringComparer.Ordinal) && (hasMark || Subjects.Contains(second, StringComparer.Ordinal)) ? Asking.Closed : Asking.None;
    }

    /// <summary>How many open and how many closed questions a text has.</summary>
    public static (int Open, int Closed) Questions(string text)
    {
        var (open, closed) = (0, 0);

        foreach (var sentence in Sentences(text))
        {
            switch (Ask(sentence))
            {
                case Asking.Open:
                    open++;
                    break;
                case Asking.Closed:
                    closed++;
                    break;
            }
        }

        return (open, closed);
    }

    /// <summary>How many filler words and phrases a text has. "What kind of boxes", "kind of you" and "do you know" are none.</summary>
    public static int FillerCount(string text)
    {
        var words = Figures.Tokens(text).Where(t => char.IsLetterOrDigit(t[0])).ToList();
        var count = 0;

        for (var i = 0; i < words.Count; i++)
        {
            var two = i + 1 < words.Count ? $"{words[i]} {words[i + 1]}" : "";
            var before = i > 0 ? words[i - 1] : "";
            var after = i + 2 < words.Count ? words[i + 2] : "";

            if (two is "kind of" or "sort of")
            {
                count += BeforeKind.Contains(before, StringComparer.Ordinal) || AfterKind.Contains(after, StringComparer.Ordinal) ? 0 : 1;
                i++;
            }
            else if (two == "you know")
            {
                count += BeforeYouKnow.Contains(before, StringComparer.Ordinal) ? 0 : 1;
                i++;
            }
            else if (two == "i mean" || Fillers.Contains(words[i]))
            {
                count++;
                i += two == "i mean" ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>
    /// Whether the words take the number on the table. Only a sentence that is the acceptance and little else counts: "Deal", "Okay, we have a deal", "That works for me".
    /// "I'd like to reach a deal today", "I agree, that is frustrating" and "a great deal of money" take nothing, and neither does an acceptance that is followed by a condition or a question.
    /// </summary>
    public static Taking Takes(string text)
    {
        var sentences = Sentences(text);
        var taking = Taking.No;

        for (var i = 0; i < sentences.Count; i++)
        {
            // A number that is named with the acceptance is not part of its words: "that works, thirty-eight a thousand"
            var numbers = Figures.In(string.Join(' ', sentences[i]));
            var words = sentences[i].Where((t, at) => Figures.IsWord(t) && !numbers.Any(n => at >= n.Index && at < n.End)).ToList();
            var isAsked = Ask(sentences[i]) != Asking.None || sentences[i][^1] == "?";

            if (taking != Taking.No && (isAsked || words.Any(w => IsNo(w) || Conditions.Contains(w, StringComparer.Ordinal))))
            {
                // "Okay, deal. If you pay for the shipping." and "Sounds good. When do you need the boxes?"
                return Taking.No;
            }

            if (isAsked || words.Any(w => IsNo(w) || Refusing.Contains(w, StringComparer.Ordinal)))
            {
                continue;
            }

            var start = 0;

            while (start < words.Count - 1 && Nods.Contains(words[start], StringComparer.Ordinal))
            {
                start++;
            }

            var core = string.Join(' ', words.Skip(start));
            var found = Is(core, Strong) ? Taking.Yes : Is(core, Weak) ? Taking.Maybe : Taking.No;
            taking = found > taking ? found : taking;
        }

        return taking;
    }

    /// <summary>Whether the words take the offer for certain.</summary>
    public static bool Accepts(string text) => Takes(text) == Taking.Yes;

    // The sentence is the phrase, with at most three words after it that change nothing
    private static bool Is(string core, string[] phrases) => phrases.Any(p =>
        core == p || core.StartsWith(p + " ", StringComparison.Ordinal) && core[(p.Length + 1)..].Split(' ') is { Length: <= 3 } tail && tail.All(t => Tails.Contains(t, StringComparer.Ordinal)));

    /// <summary>Whether the words answer yes to "So we agree on 45?". "Yes", "we do", "that's right" and any acceptance do. "Yes, if", "no" and a question do not.</summary>
    public static bool SaysYes(string text)
    {
        var sentences = Sentences(text);

        if (sentences.Count == 0 || sentences.Any(s => s[^1] == "?" || Ask(s) != Asking.None || s.Any(w => IsNo(w) || Conditions.Contains(w, StringComparer.Ordinal))))
        {
            return false;
        }

        var first = sentences[0].Where(Figures.IsWord).ToList();
        return first.Count > 0 && first.Any(w => Yes.Contains(w, StringComparer.Ordinal)) && first.All(w => Yes.Contains(w, StringComparer.Ordinal) || YesAround.Contains(w, StringComparer.Ordinal)) || Takes(text) != Taking.No;
    }

    /// <summary>
    /// Whether a line of the other side sounds like an agreement, in any wording. It is held more strictly than a person's words: an acceptance anywhere in a sentence counts,
    /// because the other side may only sound agreed when it has agreed.
    /// </summary>
    public static bool SoundsAgreed(string text)
    {
        foreach (var sentence in Sentences(text))
        {
            var words = sentence.Where(Figures.IsWord).ToList();
            var joined = string.Join(' ', words);

            if (sentence[^1] != "?" && !words.Any(IsNo) && (Strong.Concat(Weak).Any(a => Has(joined, a)) || Has(joined, "shake on") || Has(joined, "agree") || Has(joined, "accept")) && !Has(joined, "deal of"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the words show that the other side was heard. "I don't think that's fair" and "what I see is a low number" do not.</summary>
    public static bool Acknowledges(string text)
    {
        foreach (var sentence in Sentences(text))
        {
            var words = sentence.Where(Figures.IsWord).ToList();
            var joined = string.Join(' ', words);

            if (words.Any(IsNo))
            {
                continue;
            }

            // "I see" acknowledges only by itself: "I see a low number" and "what I see is" say something else
            if (Acknowledging.Any(a => Has(joined, a)) || Clauses(sentence).Any(c => string.Join(' ', c.Skip(Lead(c))) is "i see" or "i see that" or "i see what you mean" or "i see your point"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether the words press or belittle the other side. A question ("is that your final offer?") and a denial ("this is not my final offer") do not.</summary>
    public static bool Presses(string text)
    {
        foreach (var sentence in Sentences(text))
        {
            var joined = string.Join(' ', sentence.Where(Figures.IsWord));

            foreach (var phrase in Pressing)
            {
                var flat = Flat(phrase);

                if (!Has(joined, flat) || sentence[^1] == "?" || Ask(sentence) != Asking.None)
                {
                    continue;
                }

                // A "not" that is part of the phrase itself presses: "not negotiable"
                var others = $" {joined} ".Replace($" {flat} ", "  ", StringComparison.Ordinal).Split(' ', StringSplitOptions.RemoveEmptyEntries);

                if (!others.Any(IsNo))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether what a microphone heard is the other side's own voice coming back from a loudspeaker: three words or more, every one of which, and every number, stands in the line it was saying.
    /// </summary>
    public static bool IsEcho(string heard, string theirLine)
    {
        var words = Of(heard);
        var theirs = Of(theirLine).ToHashSet(StringComparer.Ordinal);
        var numbers = Figures.In(theirLine).Select(f => f.Value).ToHashSet();
        return Count(heard) >= 3 && words.All(theirs.Contains) && Figures.In(heard).All(f => numbers.Contains(f.Value));
    }

    /// <summary>Whether a phrase stands in the text as whole words.</summary>
    public static bool Says(string text, string phrase) => Has(Flat(text), Flat(phrase));

    /// <summary>The text as lower-case words with one space between them, so that marks and line breaks don't hide a phrase.</summary>
    public static string Flat(string text) => string.Join(' ', Figures.Tokens(text).Where(t => char.IsLetterOrDigit(t[0])));

    private static bool Has(string flat, string phrase) => $" {flat} ".Contains($" {phrase} ", StringComparison.Ordinal);
}
