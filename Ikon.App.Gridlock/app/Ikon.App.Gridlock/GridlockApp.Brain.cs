// The AI that runs the lights. A decision model gets the state of the whole city and one question
// per junction, and answers every question in one call, at most three times a second.
public partial class GridlockApp
{
    private const double DecisionIntervalMs = 300;
    private const string NorthSouth = "NS";
    private const string EastWest = "EW";

    private const int MaxFailuresInARow = 5;

    // An answer that comes later than this describes a city that has already changed
    private static readonly TimeSpan _decisionTimeout = TimeSpan.FromSeconds(3);

    private static readonly Dictionary<string, string> _options = new()
    {
        [NorthSouth] = "hold or give the green to the north-south approaches, stopping east-west",
        [EastWest] = "hold or give the green to the east-west approaches, stopping north-south",
    };

    private async Task RunAiAsync(CancellationToken ct)
    {
        Decider? decider = null;
        int failures = 0;
        AiRun? run = null;
        var clock = Stopwatch.StartNew();
        double previous = 0;

        // Whether the last turn of the loop called the model, so that the time of that call belongs to its run
        bool hasCalled = false;

        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(DecisionIntervalMs), ct);
                double now = clock.Elapsed.TotalSeconds;
                double elapsed = now - previous;
                previous = now;
                var wanted = _run;

                if (!ReferenceEquals(wanted, run))
                {
                    if (run != null)
                    {
                        // The run's last call ended after the time was last added, and is counted before the run changes
                        if (hasCalled)
                        {
                            run.Spend(elapsed);
                        }

                        await SettleAsync(run);
                    }

                    run = wanted;
                    hasCalled = false;
                    continue;
                }

                if (run == null || _paused.Value || BrowserIds().Count == 0)
                {
                    hasCalled = false;
                    continue;
                }

                run.Spend(elapsed);

                if (run.IsOver)
                {
                    StopAi(AiAllowance.RunIsOver);
                    continue;
                }

                if (run.Due() is { } seconds && await WhyNotAsync(run.Payer, seconds) is { } reason)
                {
                    StopAi(reason);
                    continue;
                }

                run.Call();
                hasCalled = true;

                try
                {
                    decider ??= new Decider(DecisionModel.Jev);
                    var (state, questions) = DescribeCity();
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    deadline.CancelAfter(_decisionTimeout);
                    var result = await decider.DecideAsync(state, questions, deadline.Token);
                    Apply(result);
                    failures = 0;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Log.Instance.Warning($"Gridlock traffic decision failed: {ex.GetType().Name}");

                    if (++failures >= MaxFailuresInARow)
                    {
                        failures = 0;
                        StopAi("The AI is not available right now.");
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The app is stopping
        }
        finally
        {
            decider?.Dispose();
        }
    }

    /// <summary>Writes down the seconds the AI has just used, and says in the same step whether the day has any left.</summary>
    /// <returns>Why the AI doesn't run on, or null. When the count can't be made, the AI doesn't run.</returns>
    private async Task<string?> WhyNotAsync(string payer, int seconds)
    {
        try
        {
            var (person, city) = await UseAsync(payer, seconds);
            return AiAllowance.WhyNot(person, city);
        }
        catch (Exception ex)
        {
            Log.Instance.Error($"Gridlock could not count {seconds} seconds of AI for user {payer}, so the AI stopped: {ex.GetType().Name}");
            return "The AI is not available right now.";
        }
    }

    // What a run used after its last count, written down when it ends
    private async Task SettleAsync(AiRun run)
    {
        if (run.Due(isEnding: true) is not { } seconds)
        {
            return;
        }

        try
        {
            await UseAsync(run.Payer, seconds);
        }
        catch (Exception ex)
        {
            // At most one slice of one run goes uncounted, and the next run is refused if the count still can't be made
            Log.Instance.Warning($"Gridlock could not count the last {seconds} seconds of AI for user {run.Payer}: {ex.GetType().Name}");
        }
    }

    private (DecisionState State, Dictionary<string, DecisionQuestion> Questions) DescribeCity()
    {
        var lights = _city.Lights;
        int size = (int)Math.Sqrt(lights.Count);
        var junctions = new List<JunctionState>(lights.Count);
        var questions = new Dictionary<string, DecisionQuestion>(lights.Count);

        for (int index = 0; index < lights.Count; index++)
        {
            var light = lights[index];
            var northSouth = _city.Approach(index, northSouth: true);
            var eastWest = _city.Approach(index, northSouth: false);

            var junction = new JunctionState(
                Junction: index,
                Row: index / size,
                Column: index % size,
                GreenNow: light.Go == 0 ? NorthSouth : EastWest,
                GreenHeldSeconds: Math.Round(_city.Time - light.Since, 1),
                NorthSouthWaiting: northSouth.Cars,
                NorthSouthStoppedSeconds: Math.Round(northSouth.Seconds, 1),
                EastWestWaiting: eastWest.Cars,
                EastWestStoppedSeconds: Math.Round(eastWest.Seconds, 1));

            junctions.Add(junction);

            // The question repeats the junction's own numbers. With only an index, the model has to
            // find its row in the state, and it often picked the wrong one.
            questions[QuestionName(index)] = DecisionQuestion.Choice(
                $"Junction {index}, row {junction.Row}, column {junction.Column}. It has the green on {junction.GreenNow} and has "
                + $"held it for {junction.GreenHeldSeconds:0.#} seconds. North-south approaches: "
                + $"{junction.NorthSouthWaiting} cars waiting, {junction.NorthSouthStoppedSeconds:0.#} seconds of "
                + $"stopped time between them. East-west approaches: {junction.EastWestWaiting} cars waiting, "
                + $"{junction.EastWestStoppedSeconds:0.#} seconds. Which axis should hold the green now? "
                + "An axis with no cars waiting must not hold the green while the other axis has any. "
                + "Otherwise clear the cars that have waited longest, leave a green alone while its own "
                + "queue is still moving through, and keep neighbours along the same street in step so a "
                + "group of cars clears more than one block.",
                _options);
        }

        var state = DecisionState.From(new CityState(
            Grid: $"{size}x{size}",
            Streets: "one-way per direction, no turns; a car crosses one block in about three seconds",
            ChangeoverSeconds: City.ChangeoverSeconds,
            MinimumGreenSeconds: City.MinGreenSeconds,
            Cars: _city.LiveCars,
            CarsStopped: _city.StoppedCars,
            StoppedSecondsPerTrip: Math.Round(_city.StoppedSecondsPerTrip, 1),
            Junctions: junctions));

        return (state, questions);
    }

    private void Apply(DecisionResult result)
    {
        _city.Post(city =>
        {
            // The AI may have been switched off while it was deciding
            if (!city.AiDrives)
            {
                return;
            }

            city.ApplyPlan(index => result.Answers.TryGetValue(QuestionName(index), out var answer)
                ? answer.AsChoice() == EastWest ? 1 : 0
                : null);
        });
    }

    private static string QuestionName(int index) => $"i{index}";
}

public record JunctionState(
    int Junction,
    int Row,
    int Column,
    string GreenNow,
    double GreenHeldSeconds,
    int NorthSouthWaiting,
    double NorthSouthStoppedSeconds,
    int EastWestWaiting,
    double EastWestStoppedSeconds);

public record CityState(
    string Grid,
    string Streets,
    double ChangeoverSeconds,
    double MinimumGreenSeconds,
    int Cars,
    int CarsStopped,
    double StoppedSecondsPerTrip,
    IReadOnlyList<JunctionState> Junctions);
