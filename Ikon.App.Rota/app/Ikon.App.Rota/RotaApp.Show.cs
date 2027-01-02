/// <summary>Sends each page what it shows. What that is, for each reader, is decided in Rules/Views.cs.</summary>
public partial class RotaApp
{
    private static readonly JsonSerializerOptions ViewFormat = new(JsonSerializerDefaults.Web);

    // A view is made under the gate and sent after it, and several are made at once: only the newest reaches a page
    private readonly Newest _views = new();

    /// <summary>Sends every page that shows this board what it shows now.</summary>
    private void ShowAll(Board board)
    {
        List<int> clients;

        lock (_gate)
        {
            clients = [.. _seats.Keys.Where(c => BoardOf(c) == board)];
        }

        foreach (var client in clients)
        {
            Show(client);
        }
    }

    private void ShowAll()
    {
        List<int> clients;

        lock (_gate)
        {
            clients = [.. _seats.Keys];
        }

        foreach (var client in clients)
        {
            Show(client);
        }
    }

    private void Show(int client)
    {
        string json;
        long number;

        lock (_gate)
        {
            if (!_seats.TryGetValue(client, out var seat))
            {
                return;
            }

            number = _views.Next();
            json = JsonSerializer.Serialize(BoardOf(client) is { } board
                ? Views.Build(board, seat, _isUnsaved, _isLost, Heard.Today(DateTimeOffset.UtcNow, seat.Zone))
                : new { mode = IsFront ? "loading" : _boardState }, ViewFormat);
        }

        _views.Send(client, number, () =>
        {
            if (app.Clients[client] != null)
            {
                _view.SetFor(client, json);
            }
        });
    }

    /// <summary>A few words about the page for a reader that cannot see it.</summary>
    private string Summary(int client)
    {
        lock (_gate)
        {
            if (BoardOf(client) is not { } board)
            {
                return _boardState == "loading" || IsFront ? "Opening the plan." : "There is no plan here.";
            }

            var state = board.IsSolving ? "Solving." : board.Breaks.Count == 0 ? "Every rule holds." : Words.Count(board.Breaks.Count, "rule is broken.", "rules are broken.");
            return string.Create(CultureInfo.InvariantCulture, $"{board.Team.Name}: a shift plan for {board.Team.People.Count} people over {board.Team.Days} days. {state}");
        }
    }
}
