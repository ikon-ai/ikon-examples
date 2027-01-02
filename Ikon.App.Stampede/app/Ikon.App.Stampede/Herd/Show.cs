public enum Phase : byte
{
    Lobby,
    Intro,
    Play,
    Result,
    Final,
}

/// <summary>The crowd games, in the order they are played.</summary>
public enum Kind : byte
{
    /// <summary>The whole hall steers one herd through the gaps in the fences.</summary>
    Run,

    /// <summary>Two halves of the hall pull a rope by tapping.</summary>
    Rope,

    /// <summary>Everybody taps on the same beat, also when it can't be heard.</summary>
    Beat,

    /// <summary>Each team finds its people and holds their phones together.</summary>
    Muster,
}

/// <summary>One crowd game while it is played.</summary>
public interface IRound
{
    Kind Kind { get; }

    /// <summary>The longest it is played, in steps.</summary>
    int Length { get; }

    /// <summary>It was decided before its time was up.</summary>
    bool IsOver { get; }

    void Step(Show show, int at);

    /// <param name="beats">The taps of the beat round, as in HerdInput.</param>
    void Hear(Show show, Animal animal, ReadOnlySpan<byte> beats);

    /// <summary>Gives each team up to about 100 points in <see cref="Show.Gained"/>, and each animal its own.</summary>
    void Score(Show show);

    /// <summary>What the pages draw the round from.</summary>
    void Write(Packer to);
}

/// <summary>
/// A room's show: the lobby, four rounds and the end. It owns every clock, round and score. A page sends only what its person does, and the
/// show moves 20 steps a second whatever the pages do.
/// </summary>
public sealed class Show(uint seed, bool isLooping = false)
{
    /// <summary>Steps in a second.</summary>
    public const int Rate = 20;

    public const int IntroTicks = 6 * Rate;
    public const int ResultTicks = 8 * Rate;
    public const int FinalTicks = 14 * Rate;

    /// <summary>The most taps in a second that count for one animal. A fast thumb does about ten.</summary>
    public const int MostTaps = 12;

    /// <summary>
    /// The most inputs in any one second that count for one animal. A phone's page sends no more (hands.ts), and what another program
    /// sends beyond that is dropped: each input is complete, so the next one that counts makes up for it.
    /// </summary>
    public const int MostInputs = 3;

    /// <summary>A page that has sent nothing for this long is in a pocket, and its animal is left out of the count.</summary>
    public const int AwakeTicks = 8 * Rate;

    /// <summary>How long an animal waits for a person whose page has closed.</summary>
    public const int GoneTicks = 60 * Rate;

    /// <summary>How long a room that no page has open keeps its herd.</summary>
    public const int EmptyTicks = 60 * Rate;

    public static readonly Kind[] Order = [Kind.Run, Kind.Rope, Kind.Beat, Kind.Muster];

    private Dice _dice = new(seed);
    private int _empty;

    public Herd Herd { get; } = new();

    public Phase Phase { get; private set; }

    /// <summary>Counts the rounds of the room. Input that names another round is dropped.</summary>
    public int Round { get; private set; }

    /// <summary>The place of the round in <see cref="Order"/>.</summary>
    public int Index { get; private set; }

    /// <summary>Steps since the room opened.</summary>
    public int Tick { get; private set; }

    /// <summary>Steps into the phase.</summary>
    public int At { get; private set; }

    public IRound? Game { get; private set; }

    public int[] Scores { get; } = new int[Teams.Count];

    /// <summary>What each team got from the round that was played last.</summary>
    public int[] Gained { get; } = new int[Teams.Count];

    /// <summary>Inputs of a round that did not count, because their person had three in that second already.</summary>
    public int TooMany { get; private set; }

    /// <summary>What has happened since somebody last took the news.</summary>
    public List<News> News { get; } = [];

    /// <summary>How long the phase lasts in steps, or 0 when it waits for somebody.</summary>
    public int PhaseTicks => Phase switch
    {
        Phase.Intro => IntroTicks,
        Phase.Play => Game?.Length ?? 0,
        Phase.Result => ResultTicks,
        Phase.Final when isLooping => FinalTicks,
        _ => 0,
    };

    public ref Dice Dice => ref _dice;

    public bool IsAwake(Animal animal) => animal.IsHere && (animal.IsBot || Tick - animal.HeardAt <= AwakeTicks);

    public string? WhyNotStart() =>
        Phase is not (Phase.Lobby or Phase.Final) ? "A show is on."
        : Herd.Here == 0 ? "Nobody has joined yet. Scan the code, or add a crowd."
        : null;

    /// <summary>Starts a show with the first round, from the lobby or after the end of the last show.</summary>
    public void Start()
    {
        if (WhyNotStart() != null)
        {
            return;
        }

        Array.Clear(Scores);
        Array.Clear(Gained);

        foreach (var animal in Herd.All)
        {
            animal.Points = 0;
            animal.Rest(Tick);
        }

        Open(0);
    }

    /// <summary>Back to the lobby, whatever is on. The herd stays.</summary>
    public void End()
    {
        (Phase, At, Game) = (Phase.Lobby, 0, null);
        Round++;
        Array.Clear(Scores);
        Array.Clear(Gained);

        foreach (var animal in Herd.All)
        {
            animal.Points = 0;
            animal.Rest(Tick);
        }
    }

    /// <summary>
    /// Call it in place of <see cref="Step"/> while no page has the room open. The show stands still, and after a minute the herd goes with its
    /// names and points and the room is a lobby again, so that whoever comes next does not find the last herd.
    /// </summary>
    /// <returns>True when this cleared the room.</returns>
    public bool Idle(int steps = 1)
    {
        var was = _empty;
        _empty = Math.Min(EmptyTicks, _empty + steps);

        if (was == EmptyTicks || _empty < EmptyTicks)
        {
            return false;
        }

        End();
        Herd.Clear();
        News.Clear();
        return true;
    }

    public void Step()
    {
        _empty = 0;
        Tick++;
        At++;

        if (Tick % Rate == 0)
        {
            Herd.Sweep(Tick - GoneTicks);
        }

        switch (Phase)
        {
            case Phase.Lobby when isLooping && Herd.Here > 0 && At >= 2 * Rate:
                Start();
                break;
            case Phase.Intro when At >= IntroTicks:
                foreach (var animal in Herd.All)
                {
                    animal.Rest(Tick);
                }

                (Phase, At) = (Phase.Play, 0);
                break;
            case Phase.Play:
                Play();
                break;
            case Phase.Result when At >= ResultTicks:
                if (Index + 1 < Order.Length)
                {
                    Open(Index + 1);
                }
                else
                {
                    (Phase, At, Game) = (Phase.Final, 0, null);
                    var order = Scores.Select((score, team) => (score, team)).OrderByDescending(s => s.score).ToList();
                    News.Add(new News(What.Winner, order[0].score == order[1].score ? -1 : order[0].team, order[0].score - order[1].score));
                }

                break;
            case Phase.Final when isLooping && At >= FinalTicks:
                End();
                break;
        }
    }

    /// <summary>What a page says its person does. Anything a page could gain by lying about is limited here.</summary>
    public void Hear(Animal animal, int round, int steer, int taps, bool hold, ReadOnlySpan<byte> beats)
    {
        animal.HeardAt = Tick;

        if (Phase != Phase.Play || round != Round || Game == null || !animal.IsHere)
        {
            return;
        }

        if (!animal.Takes(Tick))
        {
            TooMany++;
            return;
        }

        animal.Steer = Math.Clamp(steer, -100, 100);
        animal.Hold = hold;

        // A page counts its taps from the start of the round, so a lost message loses no taps. What counts is the highest count a page of
        // the person has told of (two pages each count their own, and going from one count to the other is no tap), and never more than a
        // thumb at full speed would have since the round began, however many messages say so
        animal.TapsTold = Math.Max(animal.TapsTold, taps);
        animal.Taps = Math.Max(animal.Taps, Math.Min(animal.TapsTold, ((Tick - animal.RestAt + 1) * MostTaps + Rate - 1) / Rate));

        Game.Hear(this, animal, beats);
    }

    private void Open(int index)
    {
        Index = index;
        Round++;
        Array.Clear(Gained);
        Game = Order[index] switch
        {
            Kind.Run => new Run(ref _dice, Herd.All.Count(IsAwake)),
            Kind.Rope => new Rope(ref _dice),
            Kind.Beat => new Beat(),
            _ => new Muster(),
        };
        (Phase, At) = (Phase.Intro, 0);
        News.Add(new News(What.RoundOpens, (int)Game.Kind, index + 1));
    }

    private void Play()
    {
        var game = Game!;

        foreach (var animal in Herd.All)
        {
            if (animal.IsBot)
            {
                Crowd.Play(this, animal, At - 1);
            }
        }

        game.Step(this, At - 1);

        if (!game.IsOver && At < game.Length)
        {
            return;
        }

        game.Score(this);

        for (var team = 0; team < Teams.Count; team++)
        {
            Scores[team] += Gained[team];
        }

        foreach (var animal in Herd.All)
        {
            animal.Points += animal.Gained;
            animal.Hold = false;
            animal.Steer = 0;
        }

        (Phase, At) = (Phase.Result, 0);
        var order = Scores.Select((score, team) => (score, team)).OrderByDescending(s => s.score).ToList();
        News.Add(new News(What.Standings, order[0].team, order[0].score - order[1].score, Order.Length - 1 - Index));
    }
}
