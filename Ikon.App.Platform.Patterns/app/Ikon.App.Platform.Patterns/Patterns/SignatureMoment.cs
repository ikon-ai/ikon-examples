namespace Ikon.App.Platform.Patterns.Patterns;

// Pattern: signature-moment — see docs/patterns/signature-moment.md.
// The demo starts with the routine finished so the success state shows.
internal sealed class SignatureMoment : IPatternDemo
{
    public string Slug => "signature-moment";
    public string Title => "Signature moment";
    public string Category => "Layout";

    private sealed record Step(string Id, string Title);

    private readonly ReactiveList<Step> _steps = new([new Step("1", "Stretch"), new Step("2", "Journal")]);
    private readonly Reactive<int> _completedToday = new(2);
    private readonly Reactive<int> _streak = new(12);

    public void RenderDemo(IView view) => view.Column(["gap-6 max-w-xl"], content: Render);

    #region example:pattern-signature-moment
    private void Render(IView view)
    {
        // 1. HERO HEADER: the app's name, much larger than the body text, with tight tracking and
        //    one accent word in the brand colour.
        view.Column(["gap-1 pt-10 pb-8"], content: header =>
        {
            header.Row(["flex-wrap items-baseline gap-x-2"], content: title =>
            {
                title.Text([Text.Display], text: "Morning");
                title.Text(["font-display text-5xl font-bold tracking-tight text-brand-secondary"], text: "Flow");
            });
            header.Text([Text.Caption], text: "Your routine, one sunrise at a time");
        });

        // 2. BIG NUMBER: the number the user checks most, at display size with tabular digits and a
        //    small label under it, not one stat among several of the same size.
        view.Column(["items-center gap-1"], content: metric =>
        {
            metric.Text(["font-display text-6xl font-bold tracking-tight tabular-nums text-brand-secondary"], text: $"{_streak.Value}");
            metric.Text([Text.Overline], text: "day streak");
        });

        // 3. SUCCESS STATE: when the main task is done, show a panel with a brand fill, a large icon
        //    and a display headline, instead of a toast.
        if (_steps.Count > 0 && _completedToday.Value == _steps.Count)
        {
            view.Column(["items-center gap-3 rounded-2xl p-8 bg-brand-solid shadow-lg"], content: done =>
            {
                done.Icon([Icon.Xl, "text-primary-on-brand"], name: "sunrise");
                done.Text(["font-display text-3xl font-semibold tracking-tight text-primary-on-brand"], text: "Morning complete");
                done.Text(["text-sm text-primary-on-brand/80"], text: $"{_streak.Value} days in a row. See you tomorrow.");
            });
        }
    }
    #endregion
}
