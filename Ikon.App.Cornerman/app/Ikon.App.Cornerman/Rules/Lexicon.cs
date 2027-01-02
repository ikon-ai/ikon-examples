/// <summary>What a coach can say in one language, and what is said back. The files are in private/languages.</summary>
public sealed class LanguagePack
{
    /// <summary>For each command, everything that means it. A star at the end stands for any ending.</summary>
    public Dictionary<Command, List<string>> Words { get; set; } = [];

    /// <summary>What a recognizer writes when a command is barked alone and heard wrong, as in "dog" for "duck". Counts only as the whole shout.</summary>
    public Dictionary<Command, List<string>> Alone { get; set; } = [];

    /// <summary>Words that turn the next command off: "don't duck".</summary>
    public List<string> Not { get; set; } = [];

    /// <summary>Words that make the name of an attack a warning: "watch out, a pie" means duck.</summary>
    public List<string> Warn { get; set; } = [];

    /// <summary>How a command is written on the pages of everybody.</summary>
    public Dictionary<Command, string> Say { get; set; } = [];

    /// <summary>What a fighter calls back, by occasion. A key with a kind in front, as in "frog.worked", is only for that creature.</summary>
    public Dictionary<string, List<string>> Fighter { get; set; } = [];

    /// <summary>What the announcer calls out, by occasion. {a} did it and {b} had it done.</summary>
    public Dictionary<string, List<string>> Calls { get; set; } = [];

    /// <summary>The pack without the lines that may not be shown. What is missing is then said in English.</summary>
    /// <param name="mayShow">Judges a few lines at once. Null when it can't be told, and then the whole pack can't be used.</param>
    /// <returns>Null when something could not be judged.</returns>
    public async Task<LanguagePack?> CheckedAsync(Func<string, Task<bool?>> mayShow)
    {
        var refused = new HashSet<string>();

        foreach (var (key, lines) in Fighter.Select(f => ($"fighter {f.Key}", (IEnumerable<string>)f.Value)).Concat(Calls.Select(c => ($"call {c.Key}", (IEnumerable<string>)c.Value))).Append(("say", Say.Values)).Where(g => g.Item2.Any()))
        {
            if (await mayShow(string.Join('\n', lines)) is not { } isFine)
            {
                return null;
            }

            if (!isFine)
            {
                refused.Add(key);
            }
        }

        return new LanguagePack
        {
            Words = Words, Alone = Alone, Not = Not, Warn = Warn,
            Say = refused.Contains("say") ? [] : Say,
            Fighter = Fighter.Where(f => !refused.Contains($"fighter {f.Key}")).ToDictionary(),
            Calls = Calls.Where(c => !refused.Contains($"call {c.Key}")).ToDictionary(),
        };
    }
}

/// <summary>Finds commands in what a coach says, in the words as they come and without asking an AI.</summary>
public sealed class Lexicon
{
    // A command and the word that turns it off or makes it a warning stand near each other
    private const int NearNot = 2;
    private const int NearWarning = 4;

    private readonly bool _isJoined;
    private readonly Dictionary<string, List<(string[] Tokens, Command Command)>> _phrases = [];
    private readonly List<(string[] Tokens, Command Command)> _open = [];
    private readonly Dictionary<string, Command> _alone = [];
    private readonly List<string[]> _not;
    private readonly List<string[]> _warn;

    /// <param name="packs">The coach's language first. Everybody may also shout in English.</param>
    /// <param name="isJoined">The language is written without spaces.</param>
    public Lexicon(IEnumerable<LanguagePack> packs, bool isJoined = false)
    {
        _isJoined = isJoined;
        var all = packs.ToList();
        var taken = new HashSet<string>();

        foreach (var (command, phrase) in all.SelectMany(p => p.Words).SelectMany(w => w.Value.Select(phrase => (w.Key, phrase))))
        {
            var tokens = Tokens(phrase);

            // The first language wins when a word means something else in the second one
            if (tokens.Length == 0 || !taken.Add(string.Join(' ', tokens)))
            {
                continue;
            }

            if (tokens[0].EndsWith('*'))
            {
                _open.Add((tokens, command));
            }
            else if (_phrases.TryGetValue(tokens[0], out var same))
            {
                same.Add((tokens, command));
            }
            else
            {
                _phrases[tokens[0]] = [(tokens, command)];
            }
        }

        foreach (var (command, word) in all.SelectMany(p => p.Alone).SelectMany(a => a.Value.Select(word => (a.Key, word))))
        {
            _alone.TryAdd(string.Join(' ', Tokens(word)), command);
        }

        _not = [.. all.SelectMany(p => p.Not).Select(Tokens).Where(t => t.Length > 0)];
        _warn = [.. all.SelectMany(p => p.Warn).Select(Tokens).Where(t => t.Length > 0)];
    }

    /// <summary>All commands in a text, in the order in which they were said.</summary>
    /// <param name="isWhole">The speaker has finished. Until then "dog" may still become "dodge" and is not taken for "duck".</param>
    /// <param name="lead">A warning that was said just before, such as "watch out".</param>
    public IReadOnlyList<Command> Find(string text, bool isWhole = true, string lead = "")
    {
        var found = new List<Command>();
        var warning = Tokens(lead);

        foreach (var clause in Regex.Split(text, @"[.!?;:。！？]+"))
        {
            // Recognizers put a full stop after a warning: "Watch out. A pie."
            string[] tokens = [.. warning, .. Tokens(clause)];
            warning = IsWarning(tokens) ? tokens : [];

            for (var i = 0; i < tokens.Length;)
            {
                var (length, command) = At(tokens, i);

                if (length == 0)
                {
                    i++;
                    continue;
                }

                // Feelings are phrases of their own, such as "don't worry"
                if (Moves.Asked(command) is not { } move)
                {
                    found.Add(command);
                }
                else if (Moves.IsAttack(move) && IsNear(tokens, i, _warn, NearWarning))
                {
                    found.Add(Moves.Answer(move));
                }
                else if (!IsNear(tokens, i, _not, NearNot))
                {
                    found.Add(command);
                }

                i += length;
            }
        }

        // A comma means that more is coming: "Well, listen"
        if (isWhole && found.Count == 0 && !text.TrimEnd().EndsWith(',') && _alone.TryGetValue(string.Join(' ', Tokens(text)), out var barked))
        {
            found.Add(lead.Length > 0 && Moves.Asked(barked) is { } move && Moves.IsAttack(move) ? Moves.Answer(move) : barked);
        }

        return found;
    }

    /// <summary>Whether a text is a warning and nothing else, so that what comes next belongs to it.</summary>
    public bool IsWarning(string text) => IsWarning(Tokens(text));

    /// <summary>Whether a text means a command only because it sounds like one.</summary>
    public bool IsMisheard(string text) => _alone.ContainsKey(string.Join(' ', Tokens(text)));

    private bool IsWarning(string[] tokens) => _warn.Any(phrase => phrase.Length == tokens.Length && Fits(tokens, 0, phrase));

    private (int Length, Command Command) At(string[] tokens, int at)
    {
        (int Length, Command Command) best = (0, default);

        foreach (var (phrase, command) in (_phrases.TryGetValue(tokens[at], out var exact) ? exact : []).Concat(_open))
        {
            if (phrase.Length > best.Length && Fits(tokens, at, phrase))
            {
                best = (phrase.Length, command);
            }
        }

        return best;
    }

    private static bool Fits(string[] tokens, int at, string[] phrase) =>
        at + phrase.Length <= tokens.Length && phrase.Select((word, i) => word.EndsWith('*') ? tokens[at + i].StartsWith(word[..^1], StringComparison.Ordinal) : tokens[at + i] == word).All(fits => fits);

    /// <summary>Whether one of some phrases ends just before a place.</summary>
    private static bool IsNear(string[] tokens, int at, List<string[]> phrases, int near) =>
        phrases.Any(phrase => Enumerable.Range(1, near).Any(back => at - back - phrase.Length + 1 >= 0 && Fits(tokens, at - back - phrase.Length + 1, phrase)));

    /// <summary>The words of a text in small letters without marks. In a language without spaces each letter counts as one.</summary>
    private string[] Tokens(string text)
    {
        var letters = new StringBuilder();

        foreach (var c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark && c < '\u0900' || c is '\'' or '’')
            {
                continue;
            }

            var isWord = char.IsLetterOrDigit(c) || c == '*' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
            letters.Append(isWord ? c : ' ');

            if (_isJoined && c > '\u2E80')
            {
                letters.Append(' ');
            }
        }

        return letters.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}

/// <summary>Follows the recognizer. It sends the same sentence again and again while it grows, and corrects it, so each command is taken once.</summary>
public sealed class Listener(Lexicon lexicon)
{
    // Seconds in which a sentence still belongs to the one before
    private const double WarningLasts = 1.5;
    private const double WaitLasts = 6;

    private readonly Dictionary<Command, int> _taken = [];
    private string _last = "";
    private (string Text, double At) _warning = ("", double.MinValue);
    private double _waitedAt = double.MinValue;

    public Lexicon Lexicon { get; set; } = lexicon;

    /// <param name="now">In seconds, from any beginning.</param>
    /// <returns>The commands that are new in this version of the sentence.</returns>
    public IReadOnlyList<Command> Hear(string text, bool isFinal, double now = 0)
    {
        var fresh = new List<Command>();
        var letters = new string([.. text.Where(char.IsLetterOrDigit)]);

        // A recognizer that writes the same twice will hardly change its mind
        var isSettled = isFinal || letters == _last;
        _last = isFinal ? "" : letters;
        var found = Lexicon.Find(text, isSettled, now - _warning.At < WarningLasts ? _warning.Text : "");

        // "Now!" is often written as "No". After "wait" it can only mean the one, and otherwise "no" is no order
        if (found is [Command.Now] && now - _waitedAt > WaitLasts && Lexicon.IsMisheard(text))
        {
            found = [];
        }

        if (found.Contains(Command.Wait))
        {
            _waitedAt = now;
        }

        foreach (var group in found.GroupBy(c => c))
        {
            var before = _taken.GetValueOrDefault(group.Key);

            if (group.Count() > before)
            {
                fresh.AddRange(Enumerable.Repeat(group.Key, group.Count() - before));
                _taken[group.Key] = group.Count();
            }
        }

        if (isFinal)
        {
            _taken.Clear();
            _warning = Lexicon.IsWarning(text) ? (text, now) : ("", double.MinValue);
        }

        return fresh;
    }
}
