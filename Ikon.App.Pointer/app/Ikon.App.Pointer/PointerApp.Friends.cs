using Ikon.App.Pointer.Protocol;

/// <summary>Somebody at the door, or a friend inside.</summary>
public sealed record Visitor(int Client, string Name);

/// <summary>Friends who watch and point too, once the owner has let them in.</summary>
public partial class PointerApp
{
    private const int LongestName = 24;
    private const int MostFriends = 5;

    private readonly Dictionary<int, string> _friends = [];
    private readonly Dictionary<int, string> _knocking = [];

    // Only the owner's page gets these
    private readonly ClientReactive<IReadOnlyList<Visitor>> _atTheDoor = new([]);
    private readonly ClientReactive<IReadOnlyList<Visitor>> _inside = new([]);

    private readonly ClientReactive<string> _name = new("");

    private const string HeldBack = "This sentence can't be shown to friends.";

    // Friends get only the newest state, in order, however long the check of an older one takes
    private readonly SemaphoreSlim _telling = new(1);
    private Screened? _screened;
    private int _told;
    private PointerShow? _heard;

    private void ListenToFriends()
    {
        app.OnMessage<PointerView>(async (view, client) =>
        {
            var friends = FriendIds();

            if (client == _owner && !_isPaused && friends.Count > 0 && view.Picture.Length is > 0 and <= LargestPicture)
            {
                await app.SendMessageAsync(view, friends);
            }
        });
        app.OnMessage<PointerSpot>(async (spot, client) =>
        {
            string? name;

            lock (_gate)
            {
                _friends.TryGetValue(client, out name);
            }

            if (name != null && float.IsFinite(spot.X + spot.Y))
            {
                await app.SendMessageAsync(new PointerSpot { Who = name, X = Math.Clamp(spot.X, 0, 1), Y = Math.Clamp(spot.Y, 0, 1) }, Crew());
            }
        });
    }

    private List<int> FriendIds()
    {
        lock (_gate)
        {
            return [.. _friends.Keys];
        }
    }

    private async Task KnockAsync()
    {
        var name = _name.Value.ReplaceLineEndings(" ").Trim();

        if (name.Length == 0)
        {
            throw new UserException("Write your name first.");
        }

        name = name.Length <= LongestName ? name : name[..LongestName];
        var client = ReactiveScope.ClientId;

        var userId = ReactiveScope.UserId;
        ReadUseAsync(userId).ObserveInBackground();

        if (!await IsFitAsync(userId, name, []))
        {
            throw new UserException("Choose another name.");
        }

        lock (_gate)
        {
            // They may have left, or knocked twice, while the name was checked
            if (_role.ValueFor(client) != Role.AtTheDoor || app.Clients[client] is null)
            {
                return;
            }

            _knocking[client] = name;
        }

        _role.SetFor(client, Role.Knocking);
        ShowVisitors();
    }

    private async Task LetInAsync(int friend)
    {
        lock (_gate)
        {
            if (ReactiveScope.ClientId != _owner || !_knocking.TryGetValue(friend, out var name))
            {
                return;
            }

            if (_friends.Count >= MostFriends)
            {
                throw new UserException("Five friends are watching already. Remove one to let another in.");
            }

            _knocking.Remove(friend);
            _friends[friend] = name;
        }

        // Their page says when it is ready, and gets the present step then
        _role.SetFor(friend, Role.Friend);
        ShowVisitors();
        await TellCrewAsync();
    }

    /// <summary>A page that has begun to listen. What was sent to it earlier is lost, so it is sent now.</summary>
    private async Task WelcomeAsync(int client)
    {
        if (client == _owner)
        {
            await TellCrewAsync();
        }
        else if (FriendIds().Contains(client))
        {
            TellFriends();
        }
    }

    /// <summary>Gives the friends the question and the sentence as they are now, after a check of both. The owner never waits for it.</summary>
    private void TellFriends()
    {
        int turn;

        lock (_gate)
        {
            if (_friends.Count == 0)
            {
                return;
            }

            turn = ++_told;
        }

        Task.Run(() => TellFriendsAsync(turn)).ObserveInBackground();
    }

    private async Task TellFriendsAsync(int turn)
    {
        string title;
        PointerShow? shown;
        bool isPractice;
        int steps;

        lock (_gate)
        {
            (title, shown, isPractice, steps) = (_owner == 0 ? "" : _title.ValueFor(_owner), _shown, _help == null, StepsDone().Count);
        }

        if (shown == null || _ownerUser is not { } userId)
        {
            return;
        }

        var words = $"{shown.Praise} {shown.Say}".Trim();
        var screened = _screened ??= new Screened(text => IsFitAsync(userId, text, []));

        // The sentences of the practice are ours
        var passed = isPractice ? [title, words] : await Task.WhenAll(screened.PassAsync(title), screened.PassAsync(words));
        var (isSayable, isNew) = (passed[1] != null, false);
        await _telling.WaitAsync();

        try
        {
            List<int> friends;

            lock (_gate)
            {
                if (turn != _told)
                {
                    return;
                }

                friends = [.. _friends.Keys];
                (isNew, _heard) = (!ReferenceEquals(_heard, shown), shown);
            }

            foreach (var friend in friends)
            {
                _title.SetFor(friend, passed[0] ?? "");
                _said.SetFor(friend, passed[1] ?? HeldBack);
                _steps.SetFor(friend, steps);
            }

            if (friends.Count > 0)
            {
                await app.SendMessageAsync(new PointerShow
                {
                    Run = shown.Run,
                    Number = shown.Number,
                    Phase = shown.Phase,
                    Praise = isSayable ? shown.Praise : "",
                    Say = isSayable ? shown.Say : HeldBack,
                    Target = shown.Target,
                    Left = shown.Left,
                    Top = shown.Top,
                    Right = shown.Right,
                    Bottom = shown.Bottom,
                    IsRisky = shown.IsRisky,
                }, friends);
            }
        }
        finally
        {
            _telling.Release();
        }

        if (isSayable && isNew)
        {
            Speak(words, FriendIds());
        }
    }

    private async Task SendAwayAsync(int friend)
    {
        if (ReactiveScope.ClientId == _owner)
        {
            _role.SetFor(friend, Role.TurnedAway);
            Audio.Stop(MediaTargets.To(friend));
            await ForgetFriendAsync(friend);
        }
    }

    private async Task ForgetFriendAsync(int friend)
    {
        lock (_gate)
        {
            _knocking.Remove(friend);
            _friends.Remove(friend);
        }

        ShowVisitors();
        await TellCrewAsync();
    }

    private void ShowVisitors()
    {
        lock (_gate)
        {
            if (_owner != 0)
            {
                _atTheDoor.SetFor(_owner, [.. _knocking.Select(k => new Visitor(k.Key, k.Value))]);
                _inside.SetFor(_owner, [.. _friends.Select(f => new Visitor(f.Key, f.Value))]);
            }
        }
    }

    /// <summary>The owner's browser sends pictures for friends only while it knows of any.</summary>
    private async Task TellCrewAsync()
    {
        if (_owner != 0)
        {
            List<string> names;

            lock (_gate)
            {
                names = [.. _friends.Values];
            }

            await app.SendMessageAsync(new PointerCrew { Names = names }, _owner);
        }
    }
}
