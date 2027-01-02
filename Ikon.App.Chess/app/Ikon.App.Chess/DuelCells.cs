using Chess;

// One duel between two people. Each player has an instance of their own, so the game is stored in a cell both
// instances connect to: the cell checks every move against the rules and announces the new state to both.
public sealed record DuelState(
    string Id,
    string Fen,
    List<string> Moves,
    List<string> Keys,
    string? White,
    string? Black,
    string WhiteName,
    string BlackName,
    string Status,
    string? Result,
    string? Winner,
    int WhiteRating = 0,
    int WhiteChange = 0,
    int BlackRating = 0,
    int BlackChange = 0,
    bool? WhiteWon = null)
{
    public static DuelState Empty => new("", Position.StartFen, [], [], null, null, "", "", "new", null, null);

    public bool Started => Status is "waiting" or "playing" or "over";

    public string? LastMove => Moves.Count > 0 ? Moves[^1] : null;

    public bool WhiteToMove => Position.FromFen(Fen).WhiteToMove;

    /// <summary>Whether white won, or null for a draw. It is kept by colour, so it stays true when a player's id is removed.</summary>
    public bool? Victor() => WhiteWon ?? (Winner is null ? null : Winner == White);

    /// <summary>Whether the duel changes ratings: a played game whose two players are both still there.</summary>
    public bool CountsForRatings() => Status == "over" && Result != "Cancelled" && White is not null && Black is not null;

    /// <summary>Whether a save may put this state in place of the saved one. A finished duel's row is final, so a late save can't bring back a player who was removed from it.</summary>
    public bool MayReplace(DuelState saved) => saved.Status != "over";

    /// <summary>
    /// The duel without a person who deleted their data: their id and name are removed. A game that is still being played ends as if they had resigned,
    /// so the other player is not left waiting. The result of a finished duel stays.
    /// </summary>
    public DuelState Without(string userId)
    {
        if (White != userId && Black != userId)
        {
            return this;
        }

        var wasWhite = White == userId;
        var ended = Status switch
        {
            "playing" => this with { Status = "over", Result = "Resigned", Winner = wasWhite ? Black : White, WhiteWon = !wasWhite },
            "waiting" => this with { Status = "over", Result = "Cancelled" },
            _ => this with { WhiteWon = Victor() },
        };
        var winner = ended.Winner == userId ? null : ended.Winner;
        return wasWhite ? ended with { White = null, WhiteName = "", Winner = winner } : ended with { Black = null, BlackName = "", Winner = winner };
    }
}

public interface IDuelCell
{
    IReadOnlyReactive<DuelState> State { get; }

    // The game as the cell has it now. State in a player's instance is a copy that can be a moment behind a call that has just
    // returned, so what is saved and rated is read here.
    Task<DuelState> ReadAsync();

    // Takes a seat: the first player gets white, the second black. Returns why not, or null.
    Task<string?> JoinAsync(string duelId, string userId, string name);

    Task<string?> MoveAsync(string userId, string uci);

    Task ResignAsync(string userId);

    // A cell host that restarted has an empty game; the app hands it the copy from the database.
    Task RestoreAsync(DuelState saved);

    // The ratings after the game, which the app works out once and both players see.
    Task SetRatingsAsync(int whiteRating, int whiteChange, int blackRating, int blackChange);

    // Removes a person who deleted their data from the running duel.
    Task ForgetAsync(string userId);
}

[RegisterAll]
[Cell]
public sealed class DuelCell(ICell<DuelCell.SessionIdentity> cell) : IDuelCell
{
    public record SessionIdentity(string DuelId);

    public IReadOnlyReactive<DuelState> State => _state;

    private readonly Reactive<DuelState> _state = new(DuelState.Empty);
    private readonly Lock _gate = new();

    public Task<DuelState> ReadAsync()
    {
        lock (_gate)
        {
            return Task.FromResult(_state.Value);
        }
    }

    public Task<string?> JoinAsync(string duelId, string userId, string name) => Task.FromResult(Join(duelId, userId, name));

    private string? Join(string duelId, string userId, string name)
    {
        lock (_gate)
        {
            var s = _state.Value;
            if (s.White == userId || s.Black == userId)
            {
                return null;
            }

            // A cancelled duel has an empty seat, and so has a finished one whose player deleted their account
            if (s.Status == "over")
            {
                return "This duel is over.";
            }

            if (s.White is null)
            {
                var start = Position.FromFen(Position.StartFen);
                _state.Value = s with { Id = duelId, White = userId, WhiteName = name, Status = "waiting", Keys = [start.Key()] };
                return null;
            }

            if (s.Black is null)
            {
                _state.Value = s with { Black = userId, BlackName = name, Status = "playing" };
                return null;
            }

            return "This duel already has two players.";
        }
    }

    public Task<string?> MoveAsync(string userId, string uci) => Task.FromResult(Play(userId, uci));

    private string? Play(string userId, string uci)
    {
        lock (_gate)
        {
            var s = _state.Value;
            if (s.Status != "playing")
            {
                return "The game is not on.";
            }

            var p = Position.FromFen(s.Fen);
            var mover = p.WhiteToMove ? s.White : s.Black;
            if (mover != userId)
            {
                return "It is not your move.";
            }

            Move move;
            try
            {
                move = Move.ParseUci(uci);
            }
            catch (Exception)
            {
                // A malformed move from the client is refused like any illegal one.
                return "That move is not legal.";
            }

            if (!p.LegalMoves().Contains(move))
            {
                return "That move is not legal.";
            }

            p.Make(move);
            var keys = new List<string>(s.Keys) { p.Key() };
            var next = s with { Fen = p.ToFen(), Moves = [.. s.Moves, uci], Keys = keys };
            var status = p.Status(keys);
            if (status != GameStatus.Playing)
            {
                var mated = status == GameStatus.Checkmate;
                var winner = mated ? (p.WhiteToMove ? s.Black : s.White) : null;
                next = next with
                {
                    Status = "over",
                    Winner = winner,
                    WhiteWon = mated ? !p.WhiteToMove : null,
                    Result = status switch
                    {
                        GameStatus.Checkmate => "Checkmate",
                        GameStatus.Stalemate => "Stalemate",
                        GameStatus.Repetition => "Draw by repetition",
                        GameStatus.FiftyMoves => "Draw by the fifty-move rule",
                        _ => "Draw",
                    },
                };
            }

            _state.Value = next;
            return null;
        }
    }

    public Task ResignAsync(string userId)
    {
        Resign(userId);
        return Task.CompletedTask;
    }

    private void Resign(string userId)
    {
        lock (_gate)
        {
            var s = _state.Value;
            if (s.Status is not ("playing" or "waiting") || (s.White != userId && s.Black != userId))
            {
                return;
            }

            var winner = s.White == userId ? s.Black : s.White;
            _state.Value = s.Status == "waiting"
                ? s with { Status = "over", Winner = winner, Result = "Cancelled" }
                : s with { Status = "over", Winner = winner, Result = "Resigned", WhiteWon = s.White != userId };
        }
    }

    public Task SetRatingsAsync(int whiteRating, int whiteChange, int blackRating, int blackChange)
    {
        lock (_gate)
        {
            _state.Value = _state.Value with { WhiteRating = whiteRating, WhiteChange = whiteChange, BlackRating = blackRating, BlackChange = blackChange };
        }

        return Task.CompletedTask;
    }

    public Task ForgetAsync(string userId)
    {
        lock (_gate)
        {
            _state.Value = _state.Value.Without(userId);
        }

        return Task.CompletedTask;
    }

    public Task RestoreAsync(DuelState saved)
    {
        Restore(saved);
        return Task.CompletedTask;
    }

    private void Restore(DuelState saved)
    {
        lock (_gate)
        {
            if (_state.Value.Status == "new" && saved.Started)
            {
                _state.Value = saved;
            }
        }
    }
}

public sealed record OpenDuel(string Id, string HostUser, string HostName, DateTime At);

public sealed record OnlinePlayer(string UserId, string Name, DateTime Seen);

public sealed record DuelInvite(string DuelId, string ToUser, string FromUser, string FromName, DateTime At);

// Where someone looking for a game finds a person already waiting.
public interface ILobbyCell
{
    IReadOnlyReactive<List<OpenDuel>> Open { get; }

    Task AddAsync(OpenDuel duel);

    // Takes the oldest waiting duel that is not the caller's own, or null when nobody is waiting.
    Task<OpenDuel?> TakeAsync(string userId);

    Task RemoveAsync(string duelId);

    // People who chose to be listed and have the app open; each instance says so about once a minute.
    IReadOnlyReactive<List<OnlinePlayer>> Online { get; }

    Task HereAsync(string userId, string name);

    Task GoneAsync(string userId);

    IReadOnlyReactive<List<DuelInvite>> Invites { get; }

    Task InviteAsync(DuelInvite invite);

    Task DropInviteAsync(string duelId);

    // Removes a person who deleted their data from the lists, with what they offered and what was offered to them.
    Task ForgetAsync(string userId);
}

[RegisterAll]
[Cell]
public sealed class LobbyCell(ICell<LobbyCell.SessionIdentity> cell) : ILobbyCell
{
    public record SessionIdentity();

    // A person who waits longer than this has most likely left.
    private static readonly TimeSpan Stale = TimeSpan.FromMinutes(15);

    public IReadOnlyReactive<List<OpenDuel>> Open => _open;

    // Missing two refreshes in a row means the app was closed without saying so.
    private static readonly TimeSpan Away = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan InviteLife = TimeSpan.FromMinutes(10);

    public IReadOnlyReactive<List<OnlinePlayer>> Online => _online;

    public IReadOnlyReactive<List<DuelInvite>> Invites => _invites;

    private readonly Reactive<List<OpenDuel>> _open = new([]);
    private readonly Reactive<List<OnlinePlayer>> _online = new([]);
    private readonly Reactive<List<DuelInvite>> _invites = new([]);
    private readonly Lock _gate = new();

    public Task HereAsync(string userId, string name)
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;
            _online.Value = [.. _online.Value.Where(p => p.UserId != userId && now - p.Seen < Away), new OnlinePlayer(userId, name, now)];
        }

        return Task.CompletedTask;
    }

    public Task GoneAsync(string userId)
    {
        lock (_gate)
        {
            _online.Value = _online.Value.Where(p => p.UserId != userId).ToList();
            _invites.Value = _invites.Value.Where(i => i.ToUser != userId).ToList();
        }

        return Task.CompletedTask;
    }

    public Task InviteAsync(DuelInvite invite)
    {
        lock (_gate)
        {
            var now = DateTime.UtcNow;

            // Only somebody who chose to be listed can be invited, and only while they are
            if (!_online.Value.Any(p => p.UserId == invite.ToUser && now - p.Seen < Away))
            {
                return Task.CompletedTask;
            }

            _invites.Value = [.. _invites.Value.Where(i => now - i.At < InviteLife && !(i.FromUser == invite.FromUser && i.ToUser == invite.ToUser)), invite];
        }

        return Task.CompletedTask;
    }

    public Task DropInviteAsync(string duelId)
    {
        lock (_gate)
        {
            _invites.Value = _invites.Value.Where(i => i.DuelId != duelId).ToList();
        }

        return Task.CompletedTask;
    }

    public Task ForgetAsync(string userId)
    {
        lock (_gate)
        {
            _online.Value = _online.Value.Where(p => p.UserId != userId).ToList();
            _invites.Value = _invites.Value.Where(i => i.FromUser != userId && i.ToUser != userId).ToList();
            _open.Value = _open.Value.Where(d => d.HostUser != userId).ToList();
        }

        return Task.CompletedTask;
    }

    public Task AddAsync(OpenDuel duel)
    {
        Add(duel);
        return Task.CompletedTask;
    }

    private void Add(OpenDuel duel)
    {
        lock (_gate)
        {
            _open.Value = [.. Fresh().Where(d => d.HostUser != duel.HostUser), duel];
        }
    }

    public Task<OpenDuel?> TakeAsync(string userId) => Task.FromResult(Take(userId));

    private OpenDuel? Take(string userId)
    {
        lock (_gate)
        {
            var open = Fresh();
            var taken = open.FirstOrDefault(d => d.HostUser != userId);
            _open.Value = taken is null ? open : open.Where(d => d.Id != taken.Id).ToList();
            return taken;
        }
    }

    public Task RemoveAsync(string duelId)
    {
        Remove(duelId);
        return Task.CompletedTask;
    }

    private void Remove(string duelId)
    {
        lock (_gate)
        {
            _open.Value = Fresh().Where(d => d.Id != duelId).ToList();
        }
    }

    private List<OpenDuel> Fresh() => _open.Value.Where(d => DateTime.UtcNow - d.At < Stale).ToList();
}
