/// <summary>The job on the move: the server's clock, what browsers send, and what they are sent.</summary>
public partial class InsideJobApp
{
    private const int PersonSize = 12;
    private const int Pointing = 100;
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan BetweenSends = TimeSpan.FromMilliseconds(66);

    /// <summary>As in schema/JobPress.tp and link.ts.</summary>
    private enum Press
    {
        Use = 1,
        Whistle,
        Lights,
        Lock,
        Lift,
        Point,
    }

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly ConcurrentDictionary<int, long> _pressed = new();
    private Plan _plan = new(Buildings.All[0]);
    private Job _job = new(new Plan(Buildings.All[0]), Random.Shared.Next());
    private Recorder? _recorder;
    private long _movedAt;
    private int _numbers;

    private void ListenToPlayers()
    {
        _job = new Job(_plan, Random.Shared.Next());
        _recorder = new Recorder(_job);
        app.OnMessage<JobMove>(async (move, client) => Move(client, move));
        app.OnMessage<JobPress>(async (press, client) => await PressAsync(client, press));
        RunAsync().ObserveInBackground();
    }

    /// <summary>Starts a job for everybody in the room.</summary>
    private void Begin(Blueprint blueprint)
    {
        lock (_gate)
        {
            _plan = new Plan(blueprint);
            _job = new Job(_plan, Random.Shared.Next());
            _recorder = new Recorder(_job);
            _movedAt = _clock.ElapsedMilliseconds;
            _scene.Value = new Scene(_scene.Value.Number + 1, blueprint) { HasThing = _job.HasThing, Drawing = _scene.Value.Drawing, Ready = _scene.Value.Ready?.Id == blueprint.Id ? null : _scene.Value.Ready };
        }

        foreach (var person in _people.Value)
        {
            _watching.SetFor(person.Id, null);
            _isOwn.SetFor(person.Id, false);
            _opened.TryRemove(person.Id, out _);
        }
    }

    private void Move(int client, JobMove move)
    {
        if (client != Sneaker)
        {
            return;
        }

        lock (_gate)
        {
            var now = _clock.ElapsedMilliseconds;
            var seconds = Math.Min(1, (now - _movedAt) / 1000f);
            _movedAt = now;
            _job.Move(move.Placing, new Spot(move.Floor, move.X, move.Z), move.Heading, move.Running, seconds);

            if (!_scene.Value.HasBegun && _job.At.To(_plan.Start) > 0.3f)
            {
                _scene.Value = _scene.Value with { HasBegun = true };
            }
        }
    }

    private async Task PressAsync(int client, JobPress press)
    {
        if (Find(client) is not { } person)
        {
            return;
        }

        var what = (Press)press.What;
        News? pointed = null;

        lock (_gate)
        {
            if (person.Role == Role.Sneaker)
            {
                switch (what)
                {
                    case Press.Use:
                        _job.Use();
                        break;
                    case Press.Whistle:
                        _job.Whistle();
                        break;
                }
            }
            else if (_job.Phase is JobPhase.Sneaking or JobPhase.Talking && IsReady(client, what))
            {
                switch (what)
                {
                    case Press.Lights when person.Role.HasFlag(Role.Hands) && press.Target >= 0 && press.Target < _plan.Blueprint.Rooms.Count:
                        _job.Switch(press.Target);
                        break;
                    case Press.Lock when person.Role.HasFlag(Role.Hands) && press.Target >= 0 && press.Target < _plan.Doors.Count && _plan.Doors[press.Target].Kind == DoorKind.Locked:
                        _job.Unlock(press.Target);
                        break;
                    case Press.Lift when person.Role.HasFlag(Role.Hands):
                        _job.SendLift(press.Target);
                        break;
                    case Press.Point when person.Role.HasFlag(Role.Map) && float.IsFinite(press.X + press.Z):
                        pointed = new News((NewsKind)Pointing, new Spot(Math.Clamp(press.Floor, 0, _plan.Floors - 1), press.X, press.Z), Text: person.Name);
                        break;
                }
            }
        }

        if (pointed != null)
        {
            await SendNewsAsync(pointed, [.. _people.Value.Select(p => p.Id)]);
        }
    }

    /// <summary>The crew's hands need a moment between two things, or the building would flicker.</summary>
    private bool IsReady(int client, Press what)
    {
        var now = _clock.ElapsedMilliseconds;
        var wait = what == Press.Point ? 600 : (long)(Feel.CrewWaits * 1000);
        var key = client * 2 + (what == Press.Point ? 1 : 0);

        if (_pressed.TryGetValue(key, out var last) && now - last < wait)
        {
            return false;
        }

        _pressed[key] = now;
        return true;
    }

    private async Task RunAsync()
    {
        using var timer = new PeriodicTimer(Tick);
        var last = _clock.ElapsedMilliseconds;
        var sent = 0L;

        while (await timer.WaitForNextTickAsync(app.StoppingToken))
        {
            var now = _clock.ElapsedMilliseconds;
            var dt = Math.Min(0.15f, (now - last) / 1000f);
            last = now;

            if (_people.Value.IsEmpty)
            {
                continue;
            }

            try
            {
                IReadOnlyList<News> news;
                Guard? talker;

                lock (_gate)
                {
                    if (!IsPaused())
                    {
                        _job.Step(dt);

                        if (_scene.Value.HasBegun)
                        {
                            _recorder!.Look();
                        }
                    }

                    news = _job.Drain();
                    talker = _job.Talker;
                    ShowJob();
                }

                foreach (var item in news)
                {
                    await TellAsync(item, talker);
                }

                if (now - sent >= BetweenSends.TotalMilliseconds)
                {
                    sent = now;
                    await SendTicksAsync();
                }
            }
            catch (Exception e)
            {
                // The next step brings the whole state again
                Log.Instance.Warning($"A step of the job in room {Room} failed: {e}");
            }
        }
    }

    /// <summary>Somebody alone who has opened a menu or watches a replay isn't caught meanwhile.</summary>
    private bool IsPaused() => _people.Value is [var only] && (_menu.ValueFor(only.Id) != Menu.None || _watching.ValueFor(only.Id) != null);

    /// <summary>Copies what the screens draw, if it has changed.</summary>
    private void ShowJob()
    {
        var before = _scene.Value;
        var after = before with { IsGoalMet = _job.IsGoalMet, HasThing = _job.HasThing, Holding = _job.Holding, TimesWalkedOut = _job.TimesWalkedOut };

        if (after != before)
        {
            _scene.Value = after;
        }
    }

    private async Task TellAsync(News news, Guard? talker)
    {
        switch (news.Kind)
        {
            case NewsKind.Radio:
                AddRadio(news);
                return;

            case NewsKind.Seen when talker != null:
                OpenTalk(talker);
                break;

            case NewsKind.Escort:
                EndTalk(Outcome.ToTheDoor);
                break;

            case NewsKind.Back:
                Change(s => s with { Talk = null });
                break;

            case NewsKind.Done or NewsKind.Over:
                Finish();
                break;
        }

        await SendNewsAsync(news, [.. _people.Value.Select(p => p.Id)]);
    }

    private async Task SendNewsAsync(News news, List<int> to)
    {
        if (to.Count > 0)
        {
            await app.SendMessageAsync(new JobNews { Kind = (int)news.Kind, Floor = news.At.Floor, X = news.At.X, Z = news.At.Z, Guard = news.Guard, Text = news.Text, Target = news.Target }, to);
        }
    }

    /// <summary>Everybody gets what their role may know.</summary>
    private async Task SendTicksAsync()
    {
        var people = _people.Value;
        JobTick full, sneaker;

        lock (_gate)
        {
            full = Pack(isAlone: true);
            sneaker = people.Count == 1 ? full : Pack(isAlone: false);
        }

        var crew = people.Where(p => p.Role != Role.Sneaker).Select(p => p.Id).ToArray();
        await app.SendMessageAsync(sneaker, [Sneaker]);

        if (crew.Length > 0)
        {
            await app.SendMessageAsync(full, crew);
        }
    }

    /// <param name="isAlone">Without friends the sneaker sees every guard. With friends only those in sight or close by, and the crew has to tell about the others.</param>
    private JobTick Pack(bool isAlone)
    {
        var bytes = new byte[(_job.Guards.Count + 1) * PersonSize];
        Write(0, _job.At, _job.Heading, 0, 0, 0, 0, (_job.HiddenIn != null ? 1 : 0) | (_job.IsRunning ? 2 : 0));

        foreach (var guard in _job.Guards)
        {
            var isSeen = isAlone || guard.IsBusy || guard.At.Floor == _job.At.Floor && (guard.At.To(_job.At) < 4 || _plan.Sees(_job.At, guard.At, _job.IsOpen));
            Write(guard.Number + 1, guard.At, guard.Heading, guard.Way.Count > 0 || guard.Doing == Doing.Chase ? guard.Speed : 0, (int)guard.Doing, guard.Notice, guard.Doubt, (isSeen ? 0 : 1) | (guard.Pass > 0 ? 2 : 0));
        }

        return new JobTick
        {
            Job = _scene.Value.Number,
            Time = (int)_clock.ElapsedMilliseconds,
            Phase = (int)_job.Phase,
            Placing = _job.Placing,
            People = bytes,
            Doors = [.. Enumerable.Range(0, _plan.Doors.Count).Select(i => (byte)((_job.IsOpen(i) ? 1 : 0) | (_job.IsUnlocked(i) ? 2 : 0)))],
            Lamps = [.. Enumerable.Range(0, _plan.Blueprint.Rooms.Count).Select(i => (byte)(_job.IsLit(i) ? 1 : 0))],
            Reach = _job.Reach ?? -1,
            Work = _job.Work,
            Light = _plan.LightAt(_job.At, _job.IsLit, _job.IsOpen),
        };

        void Write(int index, Spot at, float heading, float speed, int doing, float notice, float doubt, int flags)
        {
            var place = bytes.AsSpan(index * PersonSize);
            place[0] = (byte)at.Floor;
            BinaryPrimitives.WriteUInt16LittleEndian(place[1..], (ushort)(at.X * 100));
            BinaryPrimitives.WriteUInt16LittleEndian(place[3..], (ushort)(at.Z * 100));
            BinaryPrimitives.WriteInt16LittleEndian(place[5..], (short)(MathF.IEEERemainder(heading, MathF.Tau) * 1000));
            place[7] = (byte)(speed * 10);
            place[8] = (byte)doing;
            place[9] = (byte)(Math.Clamp(notice, 0, 1) * 255);
            place[10] = (byte)Math.Clamp(doubt, 0, 100);
            place[11] = (byte)flags;
        }
    }

    /// <summary>Changes the scene. Talks, the radio and the job change it at the same moment.</summary>
    private void Change(Func<Scene, Scene> change)
    {
        lock (_gate)
        {
            _scene.Value = change(_scene.Value);
        }
    }

    private int NextNumber() => Interlocked.Increment(ref _numbers);
}
