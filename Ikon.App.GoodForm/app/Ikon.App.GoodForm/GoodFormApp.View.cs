public partial class GoodFormApp
{
    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_studio.Value is not { } studio)
            {
                return;
            }

            var isMenuOpen = _isAbout.Value || _isForgetting.Value || _deleting.Value != null;
            view.ShowStudio(studio with { IsMenuOpen = isMenuOpen }, _track.Value, _clips.Value, Summary(studio), TellAsync);
            AboutDialog(view);
            ForgetDialog(view);
            DeleteDialog(view);
        });
    }

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Good Form", description: "A camera that watches how you move and tells you one thing to change.", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], $"{Lines.NotMedical} It only compares the angles of your joints with common coaching rules. {Lines.StopOnPain}");
                view.Text(["block"], "The camera picture is read on your own device and goes nowhere else: a screenshot for a feedback report leaves it out too. Only the positions of 17 joints, as numbers, go to the app's server while a set runs. The server counts the reps and finds what to change.");
                view.Text(["block"], "A set you finish in front of the camera is saved with its numbers and the joint positions of its best and worst rep, so that you can look at it again or share its link. Your 30 newest sets are kept, and a set nobody has looked at for 90 days is deleted.");
                view.Text(["block"], "The coach's own wording comes from an AI at Google. It gets what the rules found, as text, and does not train on it. Google keeps every request for up to a day to answer faster, and for up to 90 days if its abuse filter flags it. The lines are checked by a safety model at OpenAI and spoken by a voice at Microsoft, and neither keeps them.");
                view.Text(["block"], "\"Delete my data\" deletes your sets and settings. Today's counts toward the daily limits on the coach's own wording and voice are kept for up to two more days, so deleting does not start the day again.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () =>
                {
                    _isAbout.Value = false;
                    _isForgetting.Value = true;
                });
                view.Text(["block text-muted-foreground"], "Finds the joints: MediaPipe and its pose model by Google, Apache License 2.0. Lettering: Barlow and JetBrains Mono, SIL Open Font License. The sample sets are a drawn figure, not a recording of a person.");
            }));

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Every set you saved is deleted, and links to them stop working. This can't be undone. Today's counts toward the daily limits stay.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);

    private void DeleteDialog(UIView view) =>
        view.AlertDialog(open: _deleting.Value != null, onOpenChange: async open => _deleting.Value = open ? _deleting.Value : null, title: "Delete this set?", description: "Its link stops working. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: DeleteSetAsync);

    /// <summary>The page in a few words.</summary>
    private static string Summary(GoodFormNodes.Studio studio) => studio.Stage switch
    {
        "review" when studio.Review is { } review => $"Review of a {review.Name} set: {review.Sum} {string.Join(" ", review.Changes)} {review.Practise}",
        "history" => $"{studio.Past.Count} saved sets",
        _ => $"{studio.Movement}, {(studio.IsCamera ? "by camera" : "a sample set")}, {studio.Reps} counted. {studio.Cue?.Text} {studio.Note} {studio.Problem}".Trim(),
    };
}
