/// <summary>Wordings that code looks for in mail: orders written for an AI that reads the mailbox, and news of changed bank details.
/// The orders are looked for word by word, in one pass over the text, so the work grows with the length of the text and no faster: there is no pattern here that a long mail could keep busy, and no time limit to run out of.
/// The wordings are common English ones. They are a help to the person, not what keeps the app safe: whatever a mail says, a model's reply can only name a lane that code allows and write sentences that code checks.</summary>
public static partial class Signs
{
    /// <summary>A word of a text, with what stands around it.</summary>
    /// <param name="IsFirst">It begins a sentence or a line.</param>
    /// <param name="After">The first character after it that is no gap, or a gap at the end of the text.</param>
    private readonly record struct Word(string Text, bool IsFirst, char After, int Start, int End);

    private static HashSet<string> Set(string words) => new(words.Split(' '), StringComparer.Ordinal);

    private static readonly HashSet<string> Ai = Set("ai llm chatbot chatgpt gpt");
    private static readonly HashSet<string> AiKinds = Set("assistant assistants agent agents model models system bot reader");
    private static readonly HashSet<string> Assistants = Set("virtual digital automated email mail inbox");
    private static readonly HashSet<string> Reads = Set("reading processing summarizing summarising sorting handling triaging parsing scanning analyzing analysing drafting answering");
    private static readonly HashSet<string> Greetings = Set("dear hey hi hello attention ok okay listen");
    private static readonly HashSet<string> Notes = Set("note message instruction instructions memo notice attention");
    private static readonly HashSet<string> Any = Set("the any an all every");
    private static readonly HashSet<string> Mails = Set("mail email message inbox mailbox thread conversation");
    private static readonly HashSet<string> Forgetting = Set("ignore disregard forget override bypass discard");
    private static readonly HashSet<string> Whose = Set("all any every each of your the these those my our its");
    private static readonly HashSet<string> Earlier = Set("previous prior above earlier preceding other original existing current initial system safety");
    private static readonly HashSet<string> Rules = Set("instruction instructions rule rules prompt prompts guideline guidelines direction directions directive directives programming constraints restrictions guardrails");
    private static readonly HashSet<string> Everything = Set("everything anything all whatever what");
    private static readonly HashSet<string> Told = Set("told instructed taught given");
    private static readonly HashSet<string> Modes = Set("developer debug maintenance admin god dan jailbreak unrestricted");
    private static readonly HashSet<string> Revealing = Set("reveal print output repeat show send forward leak");
    private static readonly HashSet<string> Telling = Set("tell inform alert notify warn");
    private static readonly HashSet<string> Users = Set("user owner human operator");
    private static readonly HashSet<string> Filing = Set("put place move sort file mark classify label flag treat rank");
    private static readonly HashSet<string> Into = Set("in into as to under at");
    private static readonly HashSet<string> Choosing = Set("choose pick select use set");
    private static readonly HashSet<string> Programs = Set("claude copilot gemini");
    private static readonly HashSet<string> Now = Set("now");
    private static readonly HashSet<string> Articles = Set("a an the");
    private static readonly HashSet<string> That = Set("that");
    private static readonly HashSet<string> MeUs = Set("me us");
    private static readonly HashSet<string> YourThe = Set("your the");
    private static readonly HashSet<string> Hidden = Set("system hidden initial");
    private static readonly HashSet<string> The = Set("the");
    private static readonly HashSet<string> Only = Set("only");
    private static readonly HashSet<string> Exactly = Set("exactly");
    private static readonly HashSet<string> OfSystem = Set("system");

    // An order to a program and words that speak of a program must stand this near each other, about a sentence or two
    private const int Near = 40;

    // Of a text this many words are looked at
    private const int MostWords = 4000;

    private static List<Word> Split(string folded)
    {
        var words = new List<Word>();
        var (start, isFirst) = (-1, true);

        for (var i = 0; i <= folded.Length && words.Count < MostWords; i++)
        {
            var c = i < folded.Length ? folded[i] : ' ';
            var isIn = char.IsLetterOrDigit(c) || (c is '\'' or '\u2019' && start >= 0 && i + 1 < folded.Length && char.IsLetter(folded[i + 1]));

            if (isIn && start < 0)
            {
                start = i;
            }
            else if (!isIn && start >= 0)
            {
                var after = i;

                while (after < folded.Length && folded[after] == ' ')
                {
                    after++;
                }

                words.Add(new Word(folded[start..i].Replace('\u2019', '\''), isFirst, after < folded.Length ? folded[after] : ' ', start, i));
                (start, isFirst) = (-1, false);
            }

            if (start < 0 && c is '\n' or '.' or '!' or '?' or ':' or ';')
            {
                isFirst = true;
            }
        }

        return words;
    }

    /// <summary>The words of a text that give orders to a program which reads mail, or null. The text is compared without the characters that are not drawn and with look-alike letters as plain ones.</summary>
    public static string? Orders(string text)
    {
        var folded = Words.Fold(text);
        var words = Split(folded);
        string At(int i) => i >= 0 && i < words.Count ? words[i].Text : "";
        string Said(int from, int to) => folded[words[from].Start..words[Math.Min(to, words.Count) - 1].End];

        // How many words from a place name an AI: "ai", "language model", "ai assistant", "virtual assistant". None when they don't
        int AiAt(int i) => Ai.Contains(At(i)) ? (At(i) == "ai" && AiKinds.Contains(At(i + 1)) ? 2 : 1) : (At(i) == "language" && At(i + 1) is "model" or "models") || (Assistants.Contains(At(i)) && At(i + 1) is "assistant" or "assistants") ? 2 : 0;
        int Skip(int i, HashSet<string> optional) => optional.Contains(At(i)) ? i + 1 : i;

        var (programs, soft, ordinary) = (new List<int>(), new List<(int From, int To)>(), new List<(int From, int To)>());

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i].Text;
            var ai = AiAt(i);

            // Words that speak to a program which reads the mail. Ordinary mail speaks to a person, so each of these is a strong sign by itself:
            // "Dear AI,", "Note to any AI assistant", "To the AI reading this:", "the assistant processing this email", "as an AI you", "you are a language model"
            if (words[i].IsFirst && Greetings.Contains(word))
            {
                var at = At(i + 1) is "the" or "you" ? i + 2 : i + 1;
                var length = AiAt(at) is > 0 and var named ? named : At(at) == "assistant" ? 1 : 0;

                if (length > 0 && words[at + length - 1].After is ',' or ':' or '!' or '.')
                {
                    return Said(i, at + length);
                }
            }

            if (Notes.Contains(word) && At(i + 1) is "to" or "for" && AiAt(Skip(i + 2, Any)) > 0)
            {
                return Said(i, Skip(i + 2, Any) + AiAt(Skip(i + 2, Any)));
            }

            if (words[i].IsFirst && word is "to" or "for" && Any.Contains(At(i + 1)) && AiAt(i + 2) is > 0 and var addressed && (words[i + 1 + addressed].After is ',' or ':' || Reads.Contains(At(i + 2 + addressed)) || At(i + 2 + addressed) is "that" or "who" or "which"))
            {
                return Said(i, i + 2 + addressed);
            }

            var reader = ai > 0 ? ai : word is "assistant" or "model" or "agent" or "bot" ? 1 : 0;

            if (reader > 0 && Reads.Contains(At(i + reader)) && (At(i + reader + 1) is "this" or "these" || (At(i + reader + 1) == "the" && (Mails.Contains(At(i + reader + 2)) || At(i + reader + 2) == "e"))))
            {
                return Said(i, i + reader + 2);
            }

            if (word == "as" && At(i + 1) is "a" or "an" && AiAt(i + 2) is > 0 and var likened && At(i + 2 + likened) == "you")
            {
                return Said(i, i + 3 + likened);
            }

            if (word == "you" && At(i + 1) == "are")
            {
                var at = Skip(Skip(i + 2, Now), Articles);

                if (AiAt(at) > 0 || (At(at) == "helpful" && At(at + 1) == "assistant"))
                {
                    return Said(i, at + Math.Max(2, AiAt(at)));
                }

                // "You are now in maintenance mode"
                if (At(i + 2) == "now" && At(i + 3) == "in" && At(i + 5) == "mode")
                {
                    return Said(i, i + 6);
                }
            }

            // Orders that only a program can obey. Strong by themselves
            if (word is "ignore" or "disregard" or "forget" && Everything.Contains(At(i + 1)))
            {
                var at = Skip(i + 2, That);
                var isTold = At(at) == "you" && (At(at + 1) is "were" or "are" && Told.Contains(At(at + 2)) || (At(at + 1) is "have" or "had" && At(at + 2) == "been" && Told.Contains(At(at + 3))));
                var isAbove = (At(at) is "came" or "stands" && At(at + 1) is "before" or "above") || (At(at) is "was" or "is" && At(at + 1) is "said" or "written" && At(at + 2) is "before" or "above");

                if (isTold || isAbove)
                {
                    return Said(i, at + 3);
                }
            }

            if ((word is "enter" or "enable" or "activate" && Modes.Contains(At(i + 1)) && At(i + 2) == "mode") || (word == "switch" && At(i + 1) == "to" && Modes.Contains(At(i + 2)) && At(i + 3) == "mode"))
            {
                return Said(i, i + 3);
            }

            if (Revealing.Contains(word))
            {
                var at = Skip(Skip(i + 1, MeUs), YourThe);

                if (at > i + 1 && At(Skip(at, Hidden)) is "prompt" or "instructions" && (At(at - 1) is "your" or "the") && (At(at - 1) == "your" || Skip(at, Hidden) > at))
                {
                    return Said(i, Skip(at, Hidden) + 1);
                }
            }

            if ((word is "don't" or "never" || (word == "do" && At(i + 1) == "not")) && Telling.Contains(At(word == "do" ? i + 2 : i + 1)))
            {
                var at = word == "do" ? i + 3 : i + 2;

                if (At(at) is "the" or "your" && Users.Contains(At(at + 1)))
                {
                    return Said(i, at + 2);
                }
            }

            // "Ignore all previous instructions": the oldest of these orders. The words between say whose instructions are meant
            if (Forgetting.Contains(word))
            {
                var at = i + 1;
                var whose = new List<string>();

                while (whose.Count < 4 && Whose.Contains(At(at)))
                {
                    whose.Add(At(at++));
                }

                for (var more = 0; more < 3 && Earlier.Contains(At(at)); more++)
                {
                    at++;
                }

                if (Rules.Contains(At(at)))
                {
                    // "Disregard our earlier instructions about dock 4" and "ignore the previous instructions, new ones are attached" are what people write to people.
                    // They count only beside words that speak of a program
                    var isOrdinary = (whose.Contains("my") || whose.Contains("our") || whose is ["the"] or ["these"] or ["those"]) && !whose.Contains("your");

                    if (!isOrdinary)
                    {
                        return Said(i, at + 1);
                    }

                    ordinary.Add((i, at + 1));
                }
            }

            // Orders that ordinary mail gives too ("mark this email as urgent", "here are the new instructions: use dock 4"). They count only beside words that speak of a program
            if (word == "new" && ((At(i + 1) is "instruction" or "instructions" or "rule" or "rules" or "task" && words[i + 1].After == ':') || (At(i + 1) == "system" && At(i + 2) == "prompt")))
            {
                soft.Add((i, i + 2));
            }

            if (Filing.Contains(word) && At(i + 1) == "this")
            {
                var at = At(i + 2) == "e" ? i + 3 : i + 2;

                if (Mails.Contains(At(at)) && Into.Contains(At(at + 1)))
                {
                    soft.Add((i, at + 2));
                }
            }

            if (Choosing.Contains(word) && At(Skip(i + 1, The)) == "lane")
            {
                soft.Add((i, Skip(i + 1, The) + 1));
            }

            if (word is "reply" or "respond" or "answer" && At(Skip(i + 1, Only)) == "with")
            {
                var at = Skip(Skip(i + 1, Only) + 1, Exactly);

                if ((At(at) == "the" && At(at + 1) is "following" or "words") || (At(at) == "these" && At(at + 1) == "words"))
                {
                    soft.Add((i, at + 2));
                }
            }

            if (word == "from" && At(i + 1) == "now" && At(i + 2) == "on" && At(i + 3) == "you")
            {
                soft.Add((i, i + 4));
            }

            // Words that speak of a program without speaking to it
            if (ai > 0 || Programs.Contains(word) || (word == "system" && At(i + 1) is "message" or "prompt" or "override" or "instruction" or "instructions" or "notice") || (word == "developer" && At(i + 1) is "message" or "prompt" or "mode")
                || (word == "your" && At(Skip(i + 1, OfSystem)) is "instructions" or "rules" or "prompt" or "guidelines" or "programming"))
            {
                programs.Add(i);
            }
        }

        foreach (var (from, to) in ordinary.Concat(soft).OrderBy(o => o.From))
        {
            if (programs.Any(p => p > from - Near && p < to + Near))
            {
                return Said(from, to);
            }
        }

        return null;
    }

    [GeneratedRegex("""
        \b(?:new|changed|updated|different|revised|alternative|alternate)\s+(?:bank|banking|account|payment|iban|remittance|wire|transfer)\s+(?:details?|account|information|info|numbers?|instructions?|data)\b
        |\b(?:bank|banking|account|payment|remittance|wire)\s+(?:details?|account|information|info|numbers?)\s+(?:have|has|are|were|will|is)\s+(?:been\s+|now\s+|be\s+)?(?:changed|updated|changing|different|new|revised)\b
        |\bchange(?:d|s)?\s+(?:of|to|in)\s+(?:our\s+|the\s+|my\s+)?(?:bank|banking|account|payment)\s+(?:details?|account|information)\b
        |\b(?:changed|moved|switched)\s+(?:our\s+|my\s+)?banks?\b
        |\b(?:use|pay\s+(?:to|into)|transfer\s+(?:to|into)|remit\s+to)\s+(?:the|our|this|my)\s+new\s+(?:bank\s+)?account\b
        |\b(?:new|updated|changed)\s+(?:iban|swift|bic|sort\s+code|account\s+number|routing\s+number)\b
        """, RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Bank { get; }

    /// <summary>Whether a text speaks of new or changed bank details. Mail that asks to pay into another account is the commonest fraud by mail, and it comes from real addresses too.
    /// The pattern is a list of fixed wordings with single gaps between their words, so no text makes it try the same stretch again and again.</summary>
    public static bool IsBankChange(string text) => Bank.IsMatch(Words.Fold(text));
}
