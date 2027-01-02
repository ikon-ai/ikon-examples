namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: shared-change-notice — see docs/patterns/shared-change-notice.md.
// The gallery's clients share one instance, so a second browser tab on this demo gets the notice.
internal sealed class SharedChangeNotice(IApp<SessionIdentity, ClientParameters> app) : IPatternDemo
{
    public string Slug => "shared-change-notice";
    public string Title => "Notice of a change on other screens";
    public string Category => "Multi-user & games";

    public void RenderDemo(IView view) => Render(view);

    #region example:pattern-shared-change-notice
    private sealed record BakeryOrder(int Id, string Customer, string Item, string Status);

    private static readonly string[] Statuses = ["Ordered", "In the oven", "Ready"];

    // Every screen of the instance shows the same orders
    private readonly ReactiveList<BakeryOrder> _orders = new(
    [
        new BakeryOrder(1, "Aino", "Rye loaf", "Ordered"),
        new BakeryOrder(2, "Mikael", "Cinnamon buns", "Ordered"),
    ]);

    // One queue for the app; each client's toasts are its own
    private readonly Toasts _toasts = new();

    private void Advance(BakeryOrder order)
    {
        string next = Statuses[Math.Min(Array.IndexOf(Statuses, order.Status) + 1, Statuses.Length - 1)];
        _orders.ReplaceWhere(row => row.Id == order.Id, row => row with { Status = next });

        // The baker who pressed sees the row change; the others get a short notice of it
        TellTheOtherScreens("Order updated", $"{order.Customer}'s {order.Item}: {next}");
    }

    private void TellTheOtherScreens(string title, string description)
    {
        int author = ReactiveScope.ClientId;

        foreach (int clientId in app.Clients.Ids.Where(id => id != author).ToList())
        {
            // A toast belongs to the client in scope, so each other screen gets its own
            using (ReactiveScope.Use(new ClientScope(clientId)))
            {
                _toasts.Info(title, description);
            }
        }
    }

    private void Render(IView view)
    {
        view.Column(["w-full gap-3"], content: view =>
        {
            foreach (var order in _orders)
            {
                view.Row(["items-center justify-between gap-3"], content: row =>
                {
                    row.Text([Text.Body], $"{order.Customer}: {order.Item} ({order.Status})");
                    row.Button([Button.OutlineSm], "Next step", disabled: order.Status == Statuses[^1],
                        disabledReason: "The order is ready", ariaLabel: $"Next step for {order.Customer}", onClick: () => Advance(order));
                });
            }

            view.ToastHost(_toasts);
        });
    }
    #endregion
}
