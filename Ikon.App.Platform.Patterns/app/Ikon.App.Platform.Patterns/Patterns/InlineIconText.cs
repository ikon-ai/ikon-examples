namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: inline-icon-text — see docs/patterns/inline-icon-text.md.
internal sealed class InlineIconText : IPatternDemo
{
    public string Slug => "inline-icon-text";
    public string Title => "Inline icon in text";
    public string Category => "Layout";

    private sealed record ChecklistItem(string Title);

    private readonly ChecklistItem _item = new("Water the plants");

    public void RenderDemo(IView view) => view.Column(["gap-4 max-w-xl"], content: Render);

    #region example:pattern-inline-icon-text
    private void Render(IView view)
    {
        // A hint with icons inside the sentence, in place of "Tap 💧 to log · ↩ to undo"
        view.Row(["flex-wrap items-center gap-1.5"], content: row =>
        {
            row.Text([Text.Caption], text: "Tap");
            row.Icon([Icon.Xs, "text-brand-secondary"], name: "droplet");
            row.Text([Text.Caption], text: "to log, or");
            row.Icon([Icon.Xs, "text-tertiary"], name: "undo-2");
            row.Text([Text.Caption], text: "to undo");
        });

        // A status line led by an icon, in place of "🎉 Goal complete"
        view.Row(["items-center gap-2"], content: row =>
        {
            row.Icon([Icon.Sm, "text-brand-secondary"], name: "party-popper");
            row.Text([Text.BodyStrong], text: "Goal complete");
        });

        // A list row's status marker, in place of a "✅ " prefix on the title
        view.Row(["items-center gap-2"], content: row =>
        {
            row.Icon([Icon.Xs, "text-success-primary"], name: "circle-check");
            row.Text([Text.Body], text: _item.Title);
        });
    }
    #endregion
}
