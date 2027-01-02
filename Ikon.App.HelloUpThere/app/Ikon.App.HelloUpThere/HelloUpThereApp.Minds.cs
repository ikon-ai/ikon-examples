/// <summary>The people's minds: short AI calls that write words and choose from what the rules allow. No call, or a failed one, stops nothing.</summary>
public partial class HelloUpThereApp
{
    private const LLMModel Mind = LLMModel.Claude55Haiku;
    private const int LongestWords = 240;
    private const int LinesRemembered = 10;

    private static readonly TimeSpan LongestThought = TimeSpan.FromSeconds(12);

    /// <summary>Starts what somebody has a reason to think about now. Runs once a second.</summary>
    private void Think(LiveWorld live)
    {
        if (live.Read(w => w.Prayer is { Words.Length: 0 } p && w.Find(p.Who).Doing == Doing.Pray ? p : null) is { } prayer)
        {
            var ready = Lines.Words(prayer.Line)!;
            var isNew = live.Read(w => !w.Said.Contains(prayer.Line));
            live.Change(w =>
            {
                prayer.Words = ready;
                w.Said.Remove(prayer.Line);
                w.Said.Add(prayer.Line);
            });

            if (isNew || !live.MayCall(isSpontaneous: true))
            {
                live.Say(new Speech(prayer.Who, ready, prayer.Line, Asks: true));
            }
            else
            {
                Task.Run(() => AskAsync(live, prayer, ready)).ObserveInBackground();
            }
        }

        if (live.Read(Beliefs.Seed) is { } happening && live.MayCall(isSpontaneous: false))
        {
            // Claims the day at once, so that the next second doesn't ask again
            live.Change(w => w.Story[w.Story.IndexOf(happening)] = happening with { Weight = 3 });
            Task.Run(() => BelieveAsync(live, happening)).ObserveInBackground();
        }
    }

    /// <param name="cost">What it is counted as, for one of those who look, or null when it is counted already.</param>
    /// <param name="texts">What people may get to see or hear of it.</param>
    /// <returns>Null when there is no answer or it can't be shown.</returns>
    private async Task<T?> AskMindAsync<T>(LiveWorld live, string guide, string about, string what, Costly? cost, Func<T, IEnumerable<string>> texts) where T : class
    {
        try
        {
            if (cost is { } counted && !await MayAsync(live, counted))
            {
                return null;
            }

            var forgets = live.Forgets;
            var answer = await Emerge.Run<T>(Mind, pass =>
            {
                pass.SystemPrompt = $"{Script.World}\n\n{guide}";
                pass.Command = about;
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestThought;
            });

            // It was written with somebody in mind who has been forgotten since, and may name them
            return await IsFitAsync(live, string.Join('\n', texts(answer))) && live.Forgets == forgets ? answer : null;
        }
        catch (Exception e)
        {
            // Every caller has words of its own for this
            Log.Instance.Warning($"The AI gave no {what} in world {live.Id}: {e.Message}");
            return null;
        }
    }

    /// <summary>Whether one of those who look at a world still has some of this for today, and counts it.</summary>
    private async Task<bool> MayAsync(LiveWorld live, Costly what) =>
        live.Clients.Select(c => app.Clients[c]?.UserId).FirstOrDefault(u => u != null) is { } userId && await WhyNotAsync(userId, what) == null;

    /// <summary>What a god says goes to one person, who takes it as they are.</summary>
    private async Task TellAsync(string words)
    {
        var live = Here;
        var client = ReactiveScope.ClientId;
        words = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (words.Length == 0)
        {
            return;
        }

        words = words.Length > LongestWords ? words[..LongestWords] : words;
        live.Attend();

        if (!live.MayCall(isSpontaneous: false))
        {
            throw new UserException("People are still thinking about what you said. Give them a moment.");
        }

        if (live.GodOf(client).Length == 0)
        {
            return;
        }

        if (await WhyNotAsync(ReactiveScope.UserId, Costly.Talk) is { } reason)
        {
            throw new UserException(reason);
        }

        _problem.Value = null;
        var locale = app.Clients[client]?.Context.Locale ?? "en";
        var who = Cast.Called(words) is var called and > 0 ? called : live.ListenerOf(client);
        Task.Run(() => HearAsync(live, who, live.GodOf(client), words, locale)).ObserveInBackground();
    }

    private async Task HearAsync(LiveWorld live, int who, string god, string words, string locale)
    {
        if (live.Read(w => w.GodOf(god)) is not { } speaker)
        {
            return;
        }

        live.Change(w =>
        {
            live.Thinking++;

            // They stand still and listen
            var person = w.Find(who);

            if (person.HeldBy.Length == 0)
            {
                person.Way = person.IsMoving && person.Step > 0 ? [person.Way[0]] : [];
                (person.Next, person.Until) = (Doing.Pray, w.Time + 14);
                person.Doing = person.IsMoving ? person.Doing : Doing.Pray;
            }
        });
        Show(live);
        var cue = new SkyCue { Kind = (int)CueKind.Answered, Who = who, Color = speaker.Color, Words = words, Seconds = 3 };
        await app.SendMessageAsync(cue, [.. live.Clients.Where(c => live.GodOf(c) == god)]);

        // Friends see it a moment later, and nobody waits longer for the answer
        var checking = ShowOthersAsync(live, god, cue);

        try
        {
            var about = live.Read(w => Script.Heard(w, w.Find(who), god, words, live.Said, locale));
            var reply = await AskMindAsync<Reply>(live, Script.Hearing, about, $"answer from {Cast.Of(who).Name}", cost: null, r => [r.Says, r.Remembers, r.Opinion, r.Language]);

            if (!await checking || reply == null || reply.Says.Trim().Length == 0)
            {
                live.Change(w => w.Find(who).Until = 0);
                live.Say(new Speech(who, "Sorry, a sheep was talking. What was that?", IsUrgent: true));
                return;
            }

            var isTaken = false;
            live.Change(w =>
            {
                if (!Forget.IsStillThere(w, speaker))
                {
                    return;
                }

                isTaken = true;
                Reply.Settle(w, w.Find(who), god, words, reply);
                live.Said.Add((who, god, words));
                live.Said.Add((who, "", reply.Says));
                live.Said.RemoveRange(0, Math.Max(0, live.Said.Count - LinesRemembered));
            });

            if (isTaken)
            {
                live.Say(new Speech(who, reply.Says.Trim(), IsUrgent: true));
            }
        }
        finally
        {
            live.Change(_ => live.Thinking--);
            Show(live);
        }
    }

    /// <summary>Shows what somebody said to the others who look, once it has been checked.</summary>
    /// <returns>Whether it can be shown and taken in at all.</returns>
    private async Task<bool> ShowOthersAsync(LiveWorld live, string god, SkyCue cue)
    {
        if (!await IsFitAsync(live, cue.Words))
        {
            return false;
        }

        if (live.Clients.Where(c => live.GodOf(c) != god).ToList() is { Count: > 0 } others)
        {
            await app.SendMessageAsync(cue, others);
        }

        return true;
    }

    private async Task AskAsync(LiveWorld live, Prayer prayer, string ready)
    {
        var about = live.Read(w => Script.Asks(w, w.Find(prayer.Who), prayer, ready));

        var answer = await AskMindAsync<Words>(live, Script.Asking, about, "new prayer", Costly.Thought, w => [w.Says]);

        // They may have got it meanwhile, or given up
        if (live.Read(w => w.Prayer != prayer))
        {
            return;
        }

        if (answer?.Says.Trim() is not { Length: > 0 } says)
        {
            live.Say(new Speech(prayer.Who, ready, prayer.Line, Asks: true));
            return;
        }

        live.Change(_ => prayer.Words = says);
        live.Say(new Speech(prayer.Who, says, Asks: true));
    }

    /// <summary>Now and then the gods hear what two people say to each other.</summary>
    private void Overhear(LiveWorld live, int a, int b)
    {
        if (live.Read(w => w.Prayer == null) && live.MayCall(isSpontaneous: true))
        {
            live.Change(w =>
            {
                w.Find(a).Until = w.Find(b).Until = w.Time + 20;
            });
            Task.Run(() => TalkAsync(live, a, b)).ObserveInBackground();
        }
    }

    private async Task TalkAsync(LiveWorld live, int a, int b)
    {
        var about = live.Read(w => Script.Meet(w, w.Find(a), w.Find(b)));

        if (await AskMindAsync<Talk>(live, Script.Talking, about, "talk", Costly.Thought, t => t.Lines.Select(l => l.Says)) is not { } talk)
        {
            return;
        }

        foreach (var line in talk.Lines.Where(l => l.Says.Trim().Length > 0).Take(3))
        {
            if (Cast.Find(line.Who) is var who && (who == a || who == b))
            {
                live.Say(new Speech(who, line.Says.Trim()));
            }
        }

        live.Change(w => Talks.Settle(w, w.Find(a), w.Find(b), talk.Between));
    }

    private async Task BelieveAsync(LiveWorld live, Happening happening)
    {
        var god = live.Read(w => w.GodOf(happening.God));
        var by = happening.Who > 0 && happening.Who != Cast.Odd ? happening.Who : Cast.Nettle;
        var found = await AskMindAsync<Custom>(live, Script.Believing, live.Read(w => Script.Remarkable(w, happening, by)), "custom", Costly.Thought, c => [c.Day, c.Saying, c.Says]);
        var (name, saying, rite) = found is { } f && f.Day.Trim().Length is > 5 and <= 60 && f.Saying.Trim().Length is > 5 and <= 90 ? (f.Day.Trim(), f.Saying.Trim(), f.Rite) : Beliefs.Ready(happening);
        name = name.StartsWith("The ", StringComparison.Ordinal) ? $"the {name[4..]}" : name;
        var isFounded = false;
        live.Change(w =>
        {
            if (god != null && Forget.IsStillThere(w, god))
            {
                isFounded = true;
                Beliefs.Found(w, happening, name, saying.TrimEnd('.'), rite, by);
            }
        });

        if (!isFounded)
        {
            return;
        }

        var words = found?.Says.Trim() is { Length: > 0 } says ? says : $"From now on this is {name}! And we say: {saying}.";
        live.Say(new Speech(by, words, IsUrgent: true));
    }

    private async Task TellNewsAsync(LiveWorld live, God god, IReadOnlyList<string> news)
    {
        var teller = live.Read(w => Away.Teller(w, god.Key).Id);
        var words = Away.Tell(news);
        live.Change(w =>
        {
            w.Prayer = new Prayer { Id = w.NewId(), Who = teller, Need = Need.Welcome, Line = "", Words = words, Since = w.Time };
            w.Find(teller).Until = 0;
        });

        if (news.Count > 0 && live.MayCall(isSpontaneous: false) && (await AskMindAsync<Words>(live, Script.Welcoming, live.Read(w => Script.Missed(w, w.Find(teller), god, news)), "welcome", Costly.Thought, w => [w.Says]))?.Says.Trim() is { Length: > 0 } says)
        {
            words = says;
        }

        live.Change(w =>
        {
            if (w.Prayer is { Need: Need.Welcome } prayer && Forget.IsStillThere(w, god))
            {
                prayer.Words = words;
            }
        });

        if (live.Read(w => Forget.IsStillThere(w, god)))
        {
            live.Say(new Speech(teller, words, Asks: true));
        }
    }

    private async Task<string> TranslateAsync(LiveWorld live, string line, string words, string language)
    {
        var key = $"{language}:{line}";

        if (live.Read(_ => live.Translated.GetValueOrDefault(key)) is { } known)
        {
            return known;
        }

        if (!live.MayCall(isSpontaneous: false) || (await AskMindAsync<Words>(live, "Put the line into the language asked for, as this person would say it. Keep names.", $"Language: {language}\nLine: {words}", "translation", Costly.Thought, w => [w.Says]))?.Says.Trim() is not { Length: > 0 } says)
        {
            return words;
        }

        live.Change(_ => live.Translated[key] = says);
        return says;
    }
}
