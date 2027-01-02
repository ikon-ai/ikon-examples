/// <summary>A piece on somebody's shelf.</summary>
public sealed record Piece(string Id, Shape Shape, Finish Finish);

/// <summary>Keeping: a finished piece goes on its maker's shelf, can be shared by a link, shaped on, and deleted.</summary>
public partial class AirhandsApp
{
    private const int ShelfHolds = 16;

    private readonly Keeping _keeping = new();

    private async Task KeepBenchAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var studio = StudioOf(client);

        if (studio.Round.Stage != RoundStage.None)
        {
            throw new UserException("Wait until the challenge is over.");
        }

        await KeepAsync(studio, client, userId, Studio.Bench);
    }

    /// <summary>Puts a lump as it is now on the shelf of the person who asks.</summary>
    /// <param name="benchNo">The lump on the bench that is meant, when it must still be that one.</param>
    private async Task KeepAsync(Studio studio, int client, string userId, int lump, int? benchNo = null)
    {
        var askedAt = DateTimeOffset.UtcNow;
        Shape shape;
        Finish finish;

        if (lump == Studio.Bench)
        {
            // The glass and its finish are read together, so that a piece never gets the colours of the lump after it
            (shape, finish) = studio.BenchAs(benchNo ?? studio.BenchNo) ?? throw new UserException("The lump changed before it could be kept.");
        }
        else
        {
            // A lump from a challenge has no finish of its own, and gets the colour of its maker's hands
            shape = studio.ShapeOf(lump) ?? throw new UserException("That lump is gone.");
            finish = Finish.Raw with { Color = Words.HexOf(lump - 1), Second = "#FFFFFF" };
        }

        var piece = new Piece(NewId(), shape, finish);
        string? full = null;
        await _keeping.SaveAsync(userId, askedAt, async () => full = await KeepPieceAsync(piece, userId, ShelfHolds) ? null : "Your shelf is full. Delete a piece first.");

        if (full != null)
        {
            throw new UserException(full);
        }

        _problem.SetFor(client, null);
        WickAsync(studio, Wick.One(Wick.Kept)).ObserveInBackground();
    }

    private async Task OpenShelfAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var page = PageOf(client);
        page.Shelf = await ShelfAsync(userId);
        page.Scene = "shelf";
        page.Picked = null;
        Show(StudioOf(client));
    }

    private async Task BackAsync()
    {
        var client = ReactiveScope.ClientId;
        var page = PageOf(client);
        page.Scene = page.Scene == "piece" ? "shelf" : "bench";
        page.Picked = null;
        Show(StudioOf(client));
    }

    /// <summary>The custom node tells what was pressed in the picture: "pick:" and a key.</summary>
    private async Task TellAsync(string what)
    {
        var client = ReactiveScope.ClientId;
        var page = PageOf(client);

        if (what.StartsWith("pick:", StringComparison.Ordinal) && page.Scene == "shelf" && page.Shelf.FirstOrDefault(p => p.Id == what[5..]) is { } picked)
        {
            page.Picked = picked;
            page.Scene = "piece";
            Show(StudioOf(client));
        }
    }

    private async Task DeletePickedAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var page = PageOf(client);
        _isDeleting.Value = false;

        if (page.Picked is not { } picked || page.Scene != "piece")
        {
            return;
        }

        await DeletePieceAsync(userId, picked.Id);
        page.Shelf = await ShelfAsync(userId);
        (page.Scene, page.Picked) = ("shelf", null);
        Show(StudioOf(client));
    }

    /// <summary>Puts a piece from the shelf back on the bench, soft again. The piece on the shelf stays as it is.</summary>
    private async Task ShapeAgainAsync()
    {
        var client = ReactiveScope.ClientId;
        var (page, studio) = (PageOf(client), StudioOf(client));

        if (page.Picked is not { } picked)
        {
            return;
        }

        if (studio.Round.Stage != RoundStage.None)
        {
            throw new UserException("Wait until the challenge is over.");
        }

        studio.Put(picked.Shape, picked.Finish);
        (page.Scene, page.Picked) = ("bench", null);
        Show(studio);
    }

    /// <summary>Somebody opened the link to a piece.</summary>
    private async Task VisitAsync(int client, Seen page, string id)
    {
        try
        {
            if (await FindPieceAsync(id) is { } piece)
            {
                (page.Scene, page.Picked) = ("visit", piece);
                return;
            }

            _problem.SetFor(client, "That piece is no longer on its shelf. Here is a lump of your own.");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Piece {id} could not be read: {e}");
            _problem.SetFor(client, "That piece could not be opened. Here is a lump of your own.");
        }
    }

    private async Task MakeOwnAsync() => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { }));
}
