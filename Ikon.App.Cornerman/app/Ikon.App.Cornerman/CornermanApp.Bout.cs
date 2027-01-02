/// <summary>The bouts: they run here on the server, and the pages are told what they look like.</summary>
public partial class CornermanApp
{
    private static readonly TimeSpan Beat = TimeSpan.FromSeconds(Bout.StepSeconds);

    // A coach who says nothing for this long is asked for help
    private static readonly TimeSpan Lonely = TimeSpan.FromSeconds(13);

    /// <summary>A page can receive messages now.</summary>
    private async Task PageOpenAsync()
    {
        var hall = HallOf(ReactiveScope.ClientId);

        if (hall.Bout == null)
        {
            StartBout(hall);
        }
    }

    private void StartBout(Hall hall)
    {
        // Whoever waited in the crowd comes first
        foreach (var client in Clients(hall).Where(c => hall.CornerOf(c.SessionId) == null && !IsStage(c.Parameters)).ToList())
        {
            if (hall.Corners.FirstOrDefault(c => !c.IsPerson) is { } free && hall.Bout is null or { Phase: Phase.Over })
            {
                Sit(free, client.SessionId, client.UserId, LanguageOf(client));
            }
        }

        foreach (var corner in hall.Corners)
        {
            if (corner.IsPerson)
            {
                var coach = _coach.ValueFor(corner.UserId);
                corner.Coach = coach.Name;

                // Two corners of one person have a fighter each
                corner.Fighter = corner.Who == 1 && hall.Corners[0].Client == corner.Client ? Stranger(hall.Corners[0].Fighter.Kind) : coach.Fighter;
                continue;
            }

            var other = hall.Corners[1 - corner.Who];
            var career = other.IsPerson ? _coach.ValueFor(other.UserId).Fighter.Career : Career.New;
            corner.Fighter = hall.Challenger ?? Stranger(other.Fighter.Kind);
            corner.Rival = new RivalCoach(hall.Challenger != null ? 0.45 : Math.Min(0.9, 0.12 + career.Wins * 0.07), Random.Shared);
            corner.Coach = "";
        }

        hall.Open(DateTimeOffset.UtcNow);
        Show(hall);
        Call(hall, "intro", 0, isUrgent: true);

        foreach (var corner in hall.Corners.Where(c => c.IsPerson && c.Fighter.Career.Bouts > 0))
        {
            GreetAsync(hall, corner).ObserveInBackground();
        }
    }

    private static Fighter Stranger(string otherKind)
    {
        var kinds = Cast.All.Where(c => c.Kind != otherKind).ToList();
        var creature = kinds[Random.Shared.Next(kinds.Count)];
        return new Fighter("", creature.Kind, creature.Name, Career.New);
    }

    private async Task RunBoutsAsync()
    {
        using var timer = new PeriodicTimer(Beat);

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            foreach (var hall in _halls.Values.Distinct())
            {
                try
                {
                    await RunAsync(hall, DateTimeOffset.UtcNow);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    Log.Instance.Error($"Bout {hall.Number} in {Place} missed a step: {e}");
                }
            }
        }
    }

    /// <summary>The bout stands still while its only coach has a dialog open.</summary>
    private bool IsWaiting(Hall hall) => !InRoom && hall.Corners.All(c => c.Client is not { } client || _isLocker.ValueFor(client) || _isInviting.ValueFor(client) || _isSettings.ValueFor(client));

    private async Task RunAsync(Hall hall, DateTimeOffset now)
    {
        if (hall.Bout == null || IsWaiting(hall))
        {
            return;
        }

        HearVoices(hall);
        HoldBell(hall);
        var events = hall.Advance(now, (who, command) => Shouted(hall, who, command, isGood: true));

        if (hall.State() is not { } state)
        {
            return;
        }

        var clients = ClientIds(hall);
        await app.SendMessageAsync(state, clients);

        foreach (var e in events)
        {
            Tell(hall, e);
        }

        var phase = (Phase)state.Phase;

        if (hall.Shown != phase)
        {
            hall.Shown = phase;
            hall.IsCounted = false;
            Show(hall);
            Log.Instance.Debug($"Bout {hall.Number} in {Place} is at {phase}, round {state.Round}");

            if (phase == Phase.Corner)
            {
                OpenCorners(hall);
            }
            else if (phase == Phase.Over)
            {
                KeepCareers(hall);
            }
        }

        if (phase == Phase.Fight)
        {
            if (state.Left < 10.5 && !hall.IsCounted)
            {
                hall.IsCounted = true;
                Call(hall, "close", 0);
            }

            foreach (var corner in hall.Corners.Where(c => c.IsPerson && now - c.HeardAt > Lonely))
            {
                corner.HeardAt = now;
                Answer(hall, corner.Who, "alone");
            }
        }
    }

    private void Send(Hall hall, BoutCue cue)
    {
        cue.Bout = hall.Number;
        app.SendMessageAsync(cue, ClientIds(hall)).AsTask().ObserveInBackground();
    }

    /// <summary>Tells people about something that happened in the bout: the pages show it, the announcer calls it, and the fighters say what they think.</summary>
    private void Tell(Hall hall, Event e)
    {
        if (e.What is Happened.Moved or Happened.Waited)
        {
            return;
        }

        Send(hall, new BoutCue { Kind = (int)e.What, Who = e.Who, Move = (int)e.Move, Power = (float)e.Power, Good = e.ByCommand, Words = "" });

        switch (e.What)
        {
            case Happened.Hit or Happened.Splat:
                Call(hall, e.Move.ToString().ToLowerInvariant(), e.Who);
                Praise(hall, e, 0.45);
                Blame(hall, 1 - e.Who);
                break;

            case Happened.Behind:
                Call(hall, "behind", e.Who, isUrgent: true);
                break;

            case Happened.Evaded or Happened.Blocked:
                Call(hall, e.What == Happened.Evaded ? "evaded" : "blocked", e.Who);
                Praise(hall, e, 0.7);
                break;

            case Happened.Clash:
                Call(hall, "clash", e.Who);
                break;

            case Happened.Dizzy:
                Call(hall, "dizzy", e.Who, isUrgent: true);
                break;

            case Happened.RoundEnd when hall.With(b => b.Rounds.Max()) < Bout.RoundsToWin:
                Call(hall, "round", e.Who, isUrgent: true, number: (int)e.Power);
                break;

            case Happened.BoutEnd:
                Call(hall, "over", e.Who, isUrgent: true);
                Answer(hall, e.Who, "won", isUrgent: true);
                break;

            case Happened.Tired when Random.Shared.NextDouble() < 0.6:
                Answer(hall, e.Who, "tired");
                break;
        }
    }

    private void Praise(Hall hall, Event e, double chance)
    {
        if (e.ByCommand && Random.Shared.NextDouble() < chance)
        {
            Answer(hall, e.Who, "worked");
        }
    }

    private void Blame(Hall hall, int who)
    {
        var corner = hall.Corners[who];
        var bad = hall.With(b => b.Tallies[who].BadAdvice);

        if (corner.IsPerson && bad > corner.Blamed && Random.Shared.NextDouble() < 0.6)
        {
            Answer(hall, who, "blamed");
        }

        corner.Blamed = bad;
    }

    /// <summary>A button, a key, or a cheer.</summary>
    private void Press(int client, CoachInput input)
    {
        if (!_halls.TryGetValue(client, out var hall) || input.Corner is < 0 or > 1)
        {
            return;
        }

        if (input.Command < 0)
        {
            // Only the crowd can cheer
            if (hall.CornerOf(client) == null && _cheers.Take(client.ToString(CultureInfo.InvariantCulture), DateTimeOffset.UtcNow))
            {
                hall.Cheer(input.Corner);
                Send(hall, new BoutCue { Kind = (int)Said.Crowd, Who = input.Corner, Words = "" });
            }

            return;
        }

        if (hall.Corners[input.Corner].Client == client && Enum.IsDefined((Command)input.Command) && (Command)input.Command != Command.Insult)
        {
            Order(hall, input.Corner, (Command)input.Command, 0.2);
        }
    }

    /// <summary>A word of a coach reaches the fighter.</summary>
    /// <param name="loud">-1 for a whisper, 0 for a normal voice and 1 for a real shout.</param>
    private Heard? Order(Hall hall, int who, Command command, double loud)
    {
        if (hall.Hear(who, command, loud) is not { } result)
        {
            return null;
        }

        var corner = hall.Corners[who];
        corner.HeardAt = DateTimeOffset.UtcNow;

        // What was said rudely is never repeated
        if (command != Command.Insult)
        {
            Shouted(hall, who, command, result.Heard is Heard.Obeyed or Heard.Soon or Heard.Felt);
        }

        foreach (var e in result.Events)
        {
            Tell(hall, e);
        }

        switch (result.Heard)
        {
            case Heard.Refused:
                Answer(hall, who, "refused", isUrgent: true);
                break;

            case Heard.Muddled:
                Answer(hall, who, "muddled");
                break;

            case Heard.Sulking:
                Answer(hall, who, command == Command.Insult ? "sulk" : "sulking", isUrgent: command == Command.Insult);
                break;

            case Heard.Felt when command == Command.Praise:
                Answer(hall, who, "praised");
                break;

            case Heard.Felt:
                Answer(hall, who, loud > 0.4 ? "shouted" : "calmed");
                break;
        }

        return result.Heard;
    }

    /// <summary>Shows a command to everybody, in the words of the game and never in the coach's own.</summary>
    private void Shouted(Hall hall, int who, Command command, bool isGood)
    {
        var words = PackOf(hall.Corners[who].Language).Say.GetValueOrDefault(command) ?? English.Say.GetValueOrDefault(command) ?? "";
        Send(hall, new BoutCue { Kind = (int)Said.Coach, Who = who, Words = words, Seconds = 1.1f, Good = isGood });
    }

    private readonly Allowance _cheers = new(most: 40, TimeSpan.FromSeconds(10));

    /// <summary>Saves what the bout changed for fighters that belong to a person, and the result of a challenge.</summary>
    private void KeepCareers(Hall hall)
    {
        foreach (var corner in hall.Corners)
        {
            var other = hall.Corners[1 - corner.Who];
            var isWon = hall.With(b => b.Winner) == corner.Who;
            var isSecondOfOnePerson = corner.Who == 1 && corner.Client != null && other.Client == corner.Client;

            if (corner.IsPerson && !isSecondOfOnePerson)
            {
                var deeds = hall.With(b => new Deeds(isWon, b.Fighters[corner.Who].Trust - corner.Before.Trust, new Dictionary<Move, int>(b.Tallies[corner.Who].Habits), new Dictionary<Move, int>(b.Tallies[corner.Who].Answers),
                    b.Tallies[corner.Who].Falls, [.. corner.Agreed], [.. corner.Notes]))!;
                corner.Fighter = corner.Fighter with { Career = Careers.After(corner.Before, deeds) };
                Remember(corner.UserId, corner.Fighter);
                KeepDeedsAsync(hall, corner, deeds).ObserveInBackground();
            }
            else if (!corner.IsPerson && hall.Challenger is { } challenger && other.IsPerson)
            {
                KeepChallengeAsync(challenger.Id, isWon).ObserveInBackground();
            }
        }

        Show(hall);
    }

    private void Remember(string userId, Fighter fighter) => _coach.UpdateFor(userId, c => c with { Fighters = new Dictionary<string, Fighter>(c.Fighters) { [fighter.Kind] = fighter } });

    private async Task KeepDeedsAsync(Hall hall, Corner corner, Deeds deeds)
    {
        var (userId, fighter, bout) = (corner.UserId, corner.Fighter, hall.Number);

        try
        {
            if (await _keeping.KeepAsync(userId, hall.OpenedAt, () => SaveDeedsAsync(userId, fighter, deeds)) is not { } stored)
            {
                return;
            }

            // Another page of the same person may have added a bout or changed the name, and the link works from now on
            Remember(userId, stored);

            if (hall.Number == bout && corner.UserId == userId)
            {
                corner.Fighter = stored;
                Show(hall);
            }
        }
        catch (Exception e)
        {
            Log.Instance.Error($"What fighter {fighter.Kind} of user {userId} did in a bout was not kept: {e}");
        }
    }

    private async Task KeepChallengeAsync(string fighterId, bool isWon)
    {
        try
        {
            await CountChallengeAsync(fighterId, isWon);
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The result of a challenge against fighter {fighterId} was not kept: {e}");
        }
    }
}
