/// <summary>The arena of this instance: the fight, the people in it, and what their browsers send.</summary>
public sealed class Arena(Plan plan)
{
    // A server that was busy catches up by at most this many steps
    private const int MostSteps = 30;

    // Steps between two messages to the pages
    private const int StepsPerState = 3;

    private readonly Lock _gate = new();
    private readonly Fight _fight = new(plan, RandomNumberGenerator.GetInt32(int.MaxValue));
    private readonly Dictionary<int, int> _seats = [];
    private readonly Dictionary<int, Reins> _reins = [];
    private readonly Dictionary<int, Computer> _computers = [];
    private DateTimeOffset _openedAt = DateTimeOffset.UtcNow;

    /// <param name="Client">0 for a computer fighter.</param>
    public sealed record Person(int Seat, int Client, string UserId, string Name, double Damage, int Helps, bool IsAway, Tally Tally);

    /// <summary>What happened while the arena went on by some steps.</summary>
    /// <param name="State">What to tell the pages, or null when it is too soon.</param>
    /// <param name="IsDeserted">A fight goes on and nobody is there any more.</param>
    public sealed record Progress(IReadOnlyList<Happening> News, FightState? State, bool IsDeserted, bool IsTaunting);

    public IReadOnlyList<Person> People
    {
        get
        {
            lock (_gate)
            {
                return [.. _fight.Fighters.Select(f => new Person(f.Seat, _seats.FirstOrDefault(s => s.Value == f.Seat).Key, f.Id, f.Name, f.Damage, f.Helps, f.IsAway, f.Tally))];
            }
        }
    }

    public (BossMode Mode, int Mood, double Left, int Seconds) Boss
    {
        get
        {
            lock (_gate)
            {
                return (_fight.Mode, _fight.Mood, _fight.Health / _fight.MaxHealth, _fight.Length / Mover.Rate);
            }
        }
    }

    /// <returns>Whether there was room.</returns>
    public bool Join(int client, string userId, string name)
    {
        lock (_gate)
        {
            if (_seats.ContainsKey(client))
            {
                return true;
            }

            if (_fight.Join(userId, name) is not { } fighter)
            {
                return false;
            }

            _seats[client] = fighter.Seat;
            _reins[fighter.Seat] = new Reins();
            _reins[fighter.Seat].Come(_fight.Step);
            return true;
        }
    }

    /// <summary>Fills the arena with computer fighters, to see what a crowd is like.</summary>
    public void AddCrowd(int count)
    {
        lock (_gate)
        {
            for (var i = 0; i < count && _fight.Join($"computer{i}", Words.Nickname($"computer{i}", _fight.Fighters.Select(f => f.Name))) is { } fighter; i++)
            {
                _computers[fighter.Seat] = new Computer(new Style(0.7, i % 4 == 0 ? Side.Left : Side.None, 8 + i % 5 * 2, Hides: i % 6 == 5), i);
            }
        }
    }

    public void Leave(int client)
    {
        lock (_gate)
        {
            if (_seats.Remove(client, out var seat))
            {
                _reins.Remove(seat);
                _fight.Leave(seat);
            }
        }
    }

    /// <returns>What the person was called until now, or null when they are not here.</returns>
    public string? Rename(string userId, string name)
    {
        lock (_gate)
        {
            string? before = null;

            foreach (var fighter in _fight.Fighters.Where(f => f.Id == userId))
            {
                before = fighter.Name;
                fighter.Name = name;
            }

            foreach (var fighter in _fight.Fighters.Where(_ => before != null))
            {
                fighter.Tally.Rename(before!, name);
            }

            return before;
        }
    }

    /// <summary>Forgets what somebody did in this round. They fight on under another name.</summary>
    /// <returns>What the person was called until now, or null when they are not here.</returns>
    public string? Forget(string userId, string nickname)
    {
        lock (_gate)
        {
            foreach (var fighter in _fight.Fighters.Where(f => f.Id == userId))
            {
                fighter.Tally = new Tally();
            }

            return Rename(userId, nickname);
        }
    }

    public void Hear(int client, FightInput input)
    {
        lock (_gate)
        {
            if (_seats.TryGetValue(client, out var seat))
            {
                _reins[seat].Hear(input.Step, input.Inputs, _fight.Step);
            }
        }
    }

    /// <param name="ease">How much of his health he has, 1 for all of it.</param>
    public void Prepare(Plan plan, double ease)
    {
        lock (_gate)
        {
            _fight.Ease = ease;
            _fight.Prepare(plan);
        }
    }

    /// <summary>He has something to say first, and until he is done, hits do him no damage and don't start the fight.</summary>
    public void LetHimSpeak(bool isSpeaking, int to = -1)
    {
        lock (_gate)
        {
            (_fight.IsSpeaking, _fight.SpeaksTo) = (isSpeaking, to);
        }
    }

    public void SetTemper(int mood, Deal deal)
    {
        lock (_gate)
        {
            _fight.Mood = mood;
            _fight.IsGentle |= deal == Deal.GentleStart;
            _fight.SparesPillars |= deal == Deal.SparesPillars;
        }
    }

    /// <summary>Goes on to the present.</summary>
    /// <returns>What happened, or null when it is too soon for another step.</returns>
    public Progress? Advance(DateTimeOffset now)
    {
        lock (_gate)
        {
            var due = (int)((now - _openedAt).TotalSeconds * Mover.Rate) - _fight.Step;

            if (due <= 0)
            {
                return null;
            }

            if (due > MostSteps)
            {
                _openedAt += TimeSpan.FromSeconds((double)(due - MostSteps) / Mover.Rate);
                due = MostSteps;
            }

            var before = _fight.Step;
            var news = new List<Happening>();

            for (; due > 0; due--)
            {
                foreach (var fighter in _fight.Fighters)
                {
                    if (_computers.TryGetValue(fighter.Seat, out var computer))
                    {
                        // They wait for a person to begin
                        fighter.Hands = _fight.IsOn ? computer.Play(_fight, fighter) : default;
                        continue;
                    }

                    var reins = _reins[fighter.Seat];
                    fighter.Hands = reins.Take(_fight.Step + 1);
                    _fight.SetAway(fighter, reins.IsAway(_fight.Step));
                }

                _fight.Advance();
                news.AddRange(_fight.Happenings.Where(h => h.Step == _fight.Step));
            }

            var isTime = before / StepsPerState != _fight.Step / StepsPerState;
            var state = isTime ? new FightState { Step = _fight.Step, World = Snapshot.Write(_fight, seat => _reins.TryGetValue(seat, out var r) ? r.Early : (sbyte)0) } : null;
            return new Progress(news, state, _fight.IsOn && _fight.Fighters.All(f => f.IsAway || _computers.ContainsKey(f.Seat)), _fight.Mode == BossMode.Taunts);
        }
    }
}
