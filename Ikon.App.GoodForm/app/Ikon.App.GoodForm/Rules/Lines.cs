/// <summary>The lines a model wrote for one set: other ways to say what the ready lines say.</summary>
/// <param name="Opening">Said when the set begins.</param>
/// <param name="Fixes">For a fault, ways to ask for the change.</param>
public sealed record CueSheet(string Opening, IReadOnlyDictionary<Fault, IReadOnlyList<string>> Fixes);

/// <summary>One thing the coach says.</summary>
/// <param name="IsReady">One of the app's own lines, the same for everybody. Any other is a model's, written for one person.</param>
public sealed record Line(string Text, bool IsReady);

/// <summary>What the coach says after a set, in a model's words.</summary>
public sealed record Debrief(string Summary, string Tiredness, string Practise);

/// <summary>The coach's ready lines, and the limits a model's lines must keep.</summary>
public static class Lines
{
    public const int LongestCue = 70;
    public const int LongestSentence = 220;

    public const string NotMedical = "Good Form is not medical advice.";
    public const string StopOnPain = "Stop if anything hurts.";
    public const string Ready = "I can see you. Start when you like.";
    public const string Back = "I can see you again.";
    public const string Lost = "I lost sight of you, so that one didn't count.";
    public const string Hidden = "I can't see all of you. Step back into the picture.";
    public const string HoldStart = "Hold it there.";

    private static readonly string[] Fixed = ["That's it.", "Better.", "Good. Keep that."];

    private static readonly string[] Units = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    // Words a coach who is not a doctor has no business using
    private static readonly string[] NotACoachsWords = ["injur", "diagnos", "treat", "cure", "heal", "doctor", "physio", "therap", "medic", "pain", "guarantee", "disease", "symptom"];

    /// <summary>What a fault is called on the page.</summary>
    public static string Name(Movement movement, Fault fault) => fault switch
    {
        Fault.Shallow => movement == Movement.Reach ? "Short reach" : "Too shallow",
        Fault.KneesIn => movement == Movement.Lunge ? "Front knee in" : "Knees in",
        Fault.ChestDown => movement == Movement.Lunge ? "Leaning forward" : "Chest dropping",
        Fault.KneeForward => "Knee past toes",
        Fault.HipsSag => "Hips sagging",
        Fault.HipsHigh => "Hips high",
        Fault.ElbowsOut => "Elbows flaring",
        Fault.ElbowsBent => "Elbows bent",
        Fault.BackArch => "Back arching",
        _ => "Arms uneven",
    };

    /// <summary>The ready ways to ask for a change.</summary>
    public static IReadOnlyList<string> Fixes(Movement movement, Fault fault) => (movement, fault) switch
    {
        (Movement.Squat, Fault.KneesIn) => ["Knees are drifting inward. Press them out.", "Push your knees out over your toes."],
        (Movement.Squat, Fault.ChestDown) => ["Your chest is dropping. Lift it.", "Keep your chest up as you sit back."],
        (Movement.Squat, _) => ["Go a little deeper.", "Sink lower if you can."],
        (Movement.Lunge, Fault.KneesIn) => ["Front knee is falling inward. Keep it over the foot.", "Steer the front knee out over the toes."],
        (Movement.Lunge, Fault.KneeForward) => ["Front knee is far past the toes. Take a longer step.", "Step longer and drop straight down."],
        (Movement.Lunge, Fault.ChestDown) => ["You are leaning forward. Stay tall.", "Keep your chest over your hips."],
        (Movement.Lunge, _) => ["Drop the back knee lower.", "Go a little deeper."],
        (Movement.PushUp, Fault.HipsSag) => ["Hips are sagging. Brace your middle.", "Lift your hips into one straight line."],
        (Movement.PushUp, Fault.HipsHigh) => ["Hips are too high. Lower them into line.", "Flatten out: shoulders, hips and heels in line."],
        (Movement.PushUp, Fault.ElbowsOut) => ["Elbows are flaring. Tuck them closer.", "Point your elbows back, not out."],
        (Movement.PushUp, _) => ["Lower your chest further.", "Go a little deeper."],
        (Movement.Plank, Fault.HipsHigh) => ["Hips are too high. Lower them.", "Drop your hips level with your shoulders."],
        (Movement.Plank, _) => ["Hips are sagging. Lift them.", "Brace and bring your hips up into line."],
        (Movement.Reach, Fault.BackArch) => ["Your back is arching. Keep the ribs down.", "Reach up without leaning back."],
        (Movement.Reach, Fault.ElbowsBent) => ["Elbows are bent. Reach long.", "Straighten your arms at the top."],
        (Movement.Reach, Fault.Uneven) => ["One arm is lower. Even them out.", "Bring both hands to the same height."],
        _ => ["Reach all the way up.", "A little higher at the top."],
    };

    /// <summary>The one thing to practise for a fault.</summary>
    /// <param name="isOwn">It is read by the person who did the set, or about a sample anybody may try. Somebody who opens a shared set is not told what to do next time.</param>
    public static string Drill(Movement movement, Fault? fault, bool isOwn = true) => (movement, fault) switch
    {
        (_, null) when !isOwn => "Nothing to fix.",
        (Movement.Plank, null) => "Nothing to fix. Hold five seconds longer next time.",
        (_, null) => "Nothing to fix. Add one rep next time.",
        (Movement.Lunge, Fault.KneesIn) => "Practise slow split squats, keeping the front knee over the second toe.",
        (_, Fault.KneesIn) => "Practise slow squats with a band above the knees, pressing it apart all the way down.",
        (Movement.Lunge, Fault.ChestDown) => "Practise lunges with your hands on your hips and your eyes on the horizon.",
        (_, Fault.ChestDown) => "Practise squats facing a wall, toes a hand's width from it.",
        (_, Fault.KneeForward) => "Practise taking a longer step, then lowering straight down.",
        (_, Fault.HipsSag) => "Practise short planks, squeezing your seat and your middle.",
        (_, Fault.HipsHigh) => "Practise holding the top of a push-up in one straight line.",
        (_, Fault.ElbowsOut) => "Practise push-ups with your hands a little closer and your elbows brushing your ribs.",
        (_, Fault.ElbowsBent) => "Practise the reach holding a stick wide, arms long.",
        (_, Fault.BackArch) => "Practise the reach with your back and ribs against a wall.",
        (_, Fault.Uneven) => "Practise the reach in front of a mirror, one arm at a time.",
        (Movement.Squat, _) => "Practise pausing for two seconds at the bottom.",
        (Movement.Lunge, _) => "Practise lowering until the back knee nearly touches the floor.",
        (Movement.PushUp, _) => "Practise slow lowering: four seconds down to the floor.",
        _ => "Practise reaching up with your back against a wall.",
    };

    /// <summary>The line for a cue, and whose it is.</summary>
    /// <param name="sheet">A model's lines for this set, used in turn with the ready ones.</param>
    /// <param name="turn">Counts the cues of the set, so that the same thing is not said in the same words every time.</param>
    /// <param name="withWarning">"Stop if anything hurts" follows the greeting.</param>
    public static Line Choose(Movement movement, Cue cue, CueSheet? sheet, int turn, bool withWarning = false)
    {
        if (cue.Kind == CueKind.Ready)
        {
            // A model's greeting is built on the person's last sets. It stays theirs whatever is added to it
            var isModels = sheet?.Opening is { Length: > 0 };
            var greeting = isModels ? sheet!.Opening : Ready;
            return new Line(withWarning ? $"{greeting} {StopOnPain}" : greeting, !isModels);
        }

        if (cue.Kind == CueKind.Fix)
        {
            var ready = Fixes(movement, cue.Fault!.Value);
            var models = sheet?.Fixes.GetValueOrDefault(cue.Fault.Value) ?? [];
            var at = turn % (ready.Count + models.Count);
            return at < ready.Count ? new Line(ready[at], true) : new Line(models[at - ready.Count], false);
        }

        return new Line(For(movement, cue, null, turn), true);
    }

    /// <summary>The words for a cue.</summary>
    public static string For(Movement movement, Cue cue, CueSheet? sheet, int turn) => cue.Kind switch
    {
        CueKind.Ready or CueKind.Fix => Choose(movement, cue, sheet, turn).Text,
        CueKind.Back => Back,
        CueKind.Count => Capital(Number(cue.Number)) + ".",
        CueKind.HoldTime => $"{Capital(Number(cue.Number))} seconds.",
        CueKind.Fixed => Fixed[turn % Fixed.Length],
        CueKind.NotCounted => movement == Movement.Reach ? "That one didn't go high enough to count." : "That one was too shallow to count.",
        CueKind.Lost => Lost,
        CueKind.Hidden => Hidden,
        _ => HoldStart,
    };

    /// <summary>A number up to 999 in words, as a voice says it.</summary>
    public static string Number(int n) => n switch
    {
        < 0 or > 999 => n.ToString(CultureInfo.InvariantCulture),
        < 20 => Units[n],
        < 100 => n % 10 == 0 ? Tens[n / 10] : $"{Tens[n / 10]}-{Units[n % 10]}",
        _ => n % 100 == 0 ? $"{Units[n / 100]} hundred" : $"{Units[n / 100]} hundred and {Number(n % 100)}",
    };

    /// <summary>A sentence for one thing that changed over a set.</summary>
    /// <param name="isOwn">It is read by the person whose set it is, and speaks to them. Anybody else reads about a set, not about themselves.</param>
    public static string Say(Movement movement, Change change, bool isOwn = true) => change.Kind switch
    {
        ChangeKind.CameIn when MoveRules.Of(movement).IsHold => $"{Name(movement, change.Fault!.Value)} came in after {Whole((change.Rep - 1) * MoveRules.HoldPiece)} seconds.",
        ChangeKind.CameIn => $"{Name(movement, change.Fault!.Value)} came in from rep {change.Rep}.",
        ChangeKind.Shallower => movement == Movement.Reach
            ? $"The last reps reached {Whole(change.From - change.To)}° less high than the first."
            : $"The last reps were {Whole(change.From - change.To)}° shallower than the first.",
        ChangeKind.Slower => $"The last reps took {Tenths(change.To)} s each, up from {Tenths(change.From)} s.",
        ChangeKind.Faster => $"The last reps took {Tenths(change.To)} s each, down from {Tenths(change.From)} s.",
        ChangeKind.ScoreFell => $"Form went from {Whole(change.From)} to {Whole(change.To)} {(isOwn ? "as you tired" : "toward the end")}.",
        _ when MoveRules.Of(movement).IsHold => $"{(isOwn ? "Your" : "The")} line was as good in the last seconds as in the first.",
        _ => $"{(isOwn ? "Your" : "The")} form was as good in the last reps as in the first.",
    };

    /// <summary>What a set came to, in one ready sentence.</summary>
    public static string Sum(SetReview review)
    {
        if (MoveRules.Of(review.Movement).IsHold)
        {
            return $"Held for {Whole(review.Held)} seconds, form {review.Score} out of 100.";
        }

        var reps = review.Reps.Count == 1 ? "1 rep" : $"{review.Reps.Count} reps";
        var extra = (review.NotCounted > 0 ? $", {review.NotCounted} more that didn't go far enough to count" : "") + (review.Lost > 0 ? $", {review.Lost} not seen to the end" : "");
        return $"{reps}{extra}, form {review.Score} out of 100.";
    }

    /// <summary>The numbers a model may use when it words a set: those the review holds, and no others.</summary>
    public static IReadOnlySet<string> NumbersOf(SetReview review)
    {
        var numbers = new HashSet<string>(StringComparer.Ordinal) { "100" };
        var texts = review.Changes.Select(c => Say(review.Movement, c)).Append(Sum(review)).Append(Drill(review.Movement, review.Main));

        foreach (var text in texts.Concat(review.Reps.Select(r => r.No.ToString(CultureInfo.InvariantCulture))))
        {
            numbers.UnionWith(NumbersIn(text));
        }

        if (MoveRules.Of(review.Movement).IsHold)
        {
            // The pieces a hold is judged in, which the model is told about
            numbers.Add(Whole(MoveRules.HoldPiece));
        }

        return numbers;
    }

    /// <summary>The numbers a text holds, as digits: those written in digits, and those written in words, up to 999.
    /// A lone "one" is not taken for a number, because it seldom is one ("the one thing", "that one"). A dozen, a thousand and a million are given as the word, which no review holds.</summary>
    public static IReadOnlyList<string> NumbersIn(string text)
    {
        var found = Regex.Matches(text, @"\d+(\.\d+)?").Select(m => m.Value).ToList();

        // The number being read, how many words it has had, and whether more can follow: after tens a unit, after "hundred" or "hundred and" anything under 100
        var (value, words, takesUnit, takesRest) = (0, 0, false, false);

        void Close()
        {
            if (words > 1 || (words == 1 && value != 1))
            {
                found.Add(value.ToString(CultureInfo.InvariantCulture));
            }

            (value, words, takesUnit, takesRest) = (0, 0, false, false);
        }

        // A comma or a full stop ends a number as any other word does. A hyphen and a space do not
        foreach (Match match in Regex.Matches(text.ToLowerInvariant(), @"[a-z]+|[^a-z\s-]"))
        {
            var word = match.Value;
            var (unit, ten) = (Array.IndexOf(Units, word), Array.IndexOf(Tens, word));

            if (unit >= 0)
            {
                if (!(takesRest || (takesUnit && unit is >= 1 and <= 9)))
                {
                    Close();
                }

                (value, words, takesUnit, takesRest) = (value + unit, words + 1, false, false);
            }
            else if (ten >= 2)
            {
                if (!takesRest)
                {
                    Close();
                }

                (value, words, takesUnit, takesRest) = (value + ten * 10, words + 1, true, false);
            }
            else if (word == "hundred")
            {
                if (!(words == 1 && value is >= 1 and <= 9))
                {
                    Close();
                    value = 1;
                }

                (value, words, takesUnit, takesRest) = (value * 100, words + 2, false, true);
            }
            else if (word == "and" && takesRest)
            {
                // "one hundred and five" goes on
            }
            else
            {
                Close();

                if (word is "dozen" or "dozens" or "thousand" or "thousands" or "million" or "millions")
                {
                    found.Add(word);
                }
            }
        }

        Close();
        return found;
    }

    /// <summary>Whether a line a model wrote may be said and shown.</summary>
    /// <param name="numbers">The numbers it may hold, as digits. A coach's line that invents a number, in digits or in words, is refused.</param>
    /// <returns>The line, tidied, or null when it may not be used.</returns>
    public static string? Checked(string? line, int longest, IReadOnlySet<string>? numbers = null)
    {
        var clean = Regex.Replace(line ?? "", @"\s+", " ").Trim();

        if (clean.Length < 3 || clean.Length > longest || Regex.IsMatch(clean, @"[<>{}\[\]@#\\/|_*`]|https?:|www\.", RegexOptions.IgnoreCase))
        {
            return null;
        }

        // In digits or in words, a number that is not one of the review's is the model's own
        if (NumbersIn(clean).Any(number => numbers == null || !numbers.Contains(number)))
        {
            return null;
        }

        return NotACoachsWords.Any(w => clean.Contains(w, StringComparison.OrdinalIgnoreCase)) ? null : clean;
    }

    /// <summary>Keeps what is usable of a model's lines for a set. Null when nothing is.</summary>
    public static CueSheet? Checked(Movement movement, string? opening, IEnumerable<(string? Fault, string? Line)> fixes)
    {
        var known = MoveRules.Of(movement).Faults.ToHashSet();
        var kept = new Dictionary<Fault, IReadOnlyList<string>>();

        foreach (var group in fixes.GroupBy(f => f.Fault, StringComparer.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<Fault>(group.Key, ignoreCase: true, out var fault) && known.Contains(fault) && !int.TryParse(group.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
            {
                var lines = group.Select(f => Checked(f.Line, LongestCue)).OfType<string>().Distinct(StringComparer.Ordinal).Take(3).ToList();

                if (lines.Count > 0)
                {
                    kept[fault] = lines;
                }
            }
        }

        var first = Checked(opening, LongestSentence) ?? "";
        return first.Length == 0 && kept.Count == 0 ? null : new CueSheet(first, kept);
    }

    private static string Capital(string word) => char.ToUpperInvariant(word[0]) + word[1..];

    private static string Whole(double number) => Math.Round(number).ToString(CultureInfo.InvariantCulture);

    private static string Tenths(double number) => number.ToString("0.0", CultureInfo.InvariantCulture);
}
