/// <summary>Somebody who is with the band.</summary>
/// <param name="Color">Their colour, which is also their name for the others.</param>
/// <param name="Humming">What they are humming now: "tune", "part" or nothing.</param>
public sealed record Person(int Client, int Color, string Humming = "");

/// <summary>The humming that a tune came from: whose page has the recording, and which of its hums it is.</summary>
public sealed record Take(int Client, int Number);

/// <summary>One moment of a band, for the page to show.</summary>
/// <param name="Lead">Who plays the tune first. When a person has taken the song's own lead player, another player has the tune.</param>
/// <param name="IsGuestTune">The tune came with the app, so it plays softly until somebody hums.</param>
/// <param name="IsWaiting">A shared song that starts when somebody presses play.</param>
/// <param name="KeptId">The id under which the song as it is now was kept.</param>
/// <param name="Take">The humming that the tune came from, or null for a song that was opened.</param>
public sealed record BandView(Song Song, int Number, Player Lead, IReadOnlyList<string> Chords, IReadOnlyList<Person> People, IReadOnlyDictionary<Player, int> Taken, bool IsGuestTune, bool IsWaiting, bool IsThinking, bool CanUndo, string? KeptId, string Reply, Take? Take);

/// <summary>A band with its song and its people. In a room everybody shares one. Without a room, each window has its own.</summary>
public sealed class Band
{
    private const int MostUndos = 20;

    /// <summary>How many people can be told apart. Later ones share a colour.</summary>
    public const int Colors = 8;

    /// <summary>The song, and whether it came with the app: what an undo brings back.</summary>
    private sealed record Moment(Song Song, bool IsGuestTune, string? KeptId, Take? Take = null);

    private readonly Lock _gate = new();
    private readonly Stack<Moment> _before = new();
    private readonly Dictionary<Player, int> _taken = [];
    private List<Person> _people = [];
    private Moment _now;
    private int _version;
    private bool _isWaiting;
    private int _thinking;
    private string _reply = "";

    public Band(Song song, double now, bool isGuestTune, string? keptId = null)
    {
        _now = new Moment(song, isGuestTune, keptId);
        _isWaiting = !isGuestTune;
        Cue = Timeline.Begin(1, Arranger.Arrange(song), now);
    }

    public Cue Cue { get; private set; }

    /// <summary>Milliseconds of the singer's voice before the first bar.</summary>
    public double VoiceMs { get; private set; }

    public IReadOnlyList<int> Clients
    {
        get
        {
            lock (_gate)
            {
                return [.. _people.Select(p => p.Client)];
            }
        }
    }

    /// <summary>Counts the changes, so that an answer that comes late can see whether it is still about this song.</summary>
    public int Version
    {
        get
        {
            lock (_gate)
            {
                return _version;
            }
        }
    }

    public BandView View()
    {
        lock (_gate)
        {
            var song = _now.Song;
            var chords = Cue.Score.Chords.Where(c => c.At % song.Tune.StepsPerBar == 0).Select(c => c.NameIn(song.Tune)).ToList();
            return new BandView(song, Cue.Number, Cue.Score.Leads[0], chords, _people, new Dictionary<Player, int>(_taken), _now.IsGuestTune, _isWaiting, _thinking > 0, _before.Count > 0, _now.KeptId, _reply, _now.Take);
        }
    }

    public void Join(int client)
    {
        lock (_gate)
        {
            if (_people.All(p => p.Client != client))
            {
                var color = Enumerable.Range(0, Colors).OrderBy(c => _people.Count(p => p.Color == c)).ThenBy(c => c).First();
                _people = [.. _people, new Person(client, color)];
            }
        }
    }

    /// <summary>Gives the player that the person played back to the band. True when the music changed by it.</summary>
    public bool Leave(int client, double now)
    {
        lock (_gate)
        {
            _people = [.. _people.Where(p => p.Client != client)];
            return Release(client, now);
        }
    }

    public void SetHumming(int client, string what)
    {
        lock (_gate)
        {
            _people = [.. _people.Select(p => p.Client == client ? p with { Humming = what } : p)];
        }
    }

    public void SetThinking(bool isThinking)
    {
        lock (_gate)
        {
            _thinking = Math.Max(0, _thinking + (isThinking ? 1 : -1));
        }
    }

    public void Say(string reply)
    {
        lock (_gate)
        {
            _reply = reply;
        }
    }

    /// <summary>Plays another song from its beginning.</summary>
    /// <param name="voiceMs">Milliseconds of a voice that is heard first.</param>
    /// <param name="take">The humming that the song was made from just now.</param>
    public int Begin(Song song, double now, bool isGuestTune = false, string? keptId = null, double voiceMs = 0, Take? take = null)
    {
        lock (_gate)
        {
            Remember();
            _now = new Moment(song, isGuestTune, keptId, take);
            _isWaiting = false;
            _reply = "";
            VoiceMs = voiceMs;
            Cue = Timeline.Begin(Cue.Number + 1, Arrange(), now + voiceMs);
            return ++_version;
        }
    }

    /// <summary>Starts the song from its first bar again.</summary>
    public void Restart(double now, double voiceMs)
    {
        lock (_gate)
        {
            _isWaiting = false;
            VoiceMs = voiceMs;
            Cue = Timeline.Begin(Cue.Number + 1, Arrange(), now + voiceMs);
        }
    }

    /// <summary>Changes how the song is played, from the next bar on.</summary>
    /// <param name="onlyFor">The version that the change was made for. Nothing happens when the song has changed since.</param>
    /// <param name="isOwn">False for a change that nobody asked for, which also has no undo of its own.</param>
    public bool Change(Func<Song, Song> change, double now, int? onlyFor = null, bool isOwn = true)
    {
        lock (_gate)
        {
            if (onlyFor is { } version && version != _version)
            {
                return false;
            }

            var song = change(_now.Song);

            if (isOwn)
            {
                Remember();
                _version++;
            }

            // A song is still the kept one when only its name is new
            var isSame = song.Tune == _now.Song.Tune && song.Plan == _now.Song.Plan && song.Parts == _now.Song.Parts;
            _now = new Moment(song, _now.IsGuestTune, isSame ? _now.KeptId : null, _now.Take);

            if (!isSame)
            {
                Next(now);
            }

            return true;
        }
    }

    public void Undo(double now)
    {
        lock (_gate)
        {
            if (!_before.TryPop(out var before))
            {
                return;
            }

            var isOther = before.Song.Tune.Notes.Count != _now.Song.Tune.Notes.Count;
            _now = before;
            _version++;
            _reply = "";

            // The voice belonged to the song that is taken back
            VoiceMs = 0;

            if (isOther)
            {
                Cue = Timeline.Begin(Cue.Number + 1, Arrange(), now);
            }
            else
            {
                Next(now);
            }
        }
    }

    public string? WhyNotTake(Player player, int client)
    {
        lock (_gate)
        {
            return _taken.TryGetValue(player, out var by) && by != client ? "Somebody else plays that one now." : null;
        }
    }

    /// <summary>Lets a person play one of the players with their own fingers.</summary>
    public void Take(Player player, int client, double now)
    {
        lock (_gate)
        {
            if (WhyNotTake(player, client) != null)
            {
                return;
            }

            foreach (var other in _taken.Where(t => t.Value == client).Select(t => t.Key).ToList())
            {
                _taken.Remove(other);
            }

            _taken[player] = client;
            Next(now);
        }
    }

    public bool Release(int client, double now)
    {
        lock (_gate)
        {
            var held = _taken.Where(t => t.Value == client).Select(t => t.Key).ToList();
            held.ForEach(p => _taken.Remove(p));

            if (held.Count > 0)
            {
                Next(now);
            }

            return held.Count > 0;
        }
    }

    public bool IsTakenBy(Player player, int client)
    {
        lock (_gate)
        {
            return _taken.TryGetValue(player, out var by) && by == client;
        }
    }

    public void SetKept(string id)
    {
        lock (_gate)
        {
            _now = _now with { KeptId = id };
        }
    }

    /// <summary>Gives the kept song the name that has passed the check. False when the band plays something else by now.</summary>
    public bool Rename(string id, string name)
    {
        lock (_gate)
        {
            if (_now.KeptId != id || _now.Song.Name == name)
            {
                return false;
            }

            _now = _now with { Song = _now.Song with { Name = name } };
            return true;
        }
    }

    /// <summary>Forgets that the song was kept, after somebody deleted it. An undo doesn't bring its link back either.</summary>
    /// <returns>Whether the band was playing it.</returns>
    public bool SetLost(string id)
    {
        lock (_gate)
        {
            var before = _before.Reverse().Select(m => m.KeptId == id ? m with { KeptId = null } : m).ToList();
            _before.Clear();
            before.ForEach(_before.Push);

            if (_now.KeptId != id)
            {
                return false;
            }

            _now = _now with { KeptId = null };
            return true;
        }
    }

    private void Remember()
    {
        _before.Push(_now);

        if (_before.Count > MostUndos)
        {
            var kept = _before.Take(MostUndos).Reverse().ToList();
            _before.Clear();
            kept.ForEach(_before.Push);
        }
    }

    private void Next(double now)
    {
        VoiceMs = 0;
        Cue = Timeline.Change(Cue, Cue.Number + 1, Arrange(), now);
    }

    // The band leaves out whoever is played by a person
    private Score Arrange()
    {
        var plan = _now.Song.Plan;
        return Arranger.Arrange(_now.Song with { Plan = plan with { Out = [.. plan.Out.Union(_taken.Keys)] } });
    }
}
