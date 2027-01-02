public partial class PowderApp
{
    // The same colours as RIDER_COLORS in colors.ts
    private static readonly string[] Colors = ["#E8215B", "#1F8FE0", "#F5A300", "#12A67C", "#8B4DE8", "#FF6B35", "#17B8C4", "#D43BB5", "#6B9E1F", "#4A5AE0"];

    private void Render(UIView view)
    {
        view.Box(["relative h-dvh w-full overflow-hidden bg-background text-foreground"], content: view =>
        {
            if (_view.Value is not { } hill)
            {
                return;
            }

            var client = ReactiveScope.ClientId;
            var me = hill.Race.Find(client);
            var isRiding = me is { Stage: not Stage.Watching };
            var place = hill.Bests.Select((b, i) => (b, i)).Where(x => x.b.UserId == ReactiveScope.UserId).Select(x => (int?)x.i + 1).FirstOrDefault();
            var isBest = me?.Last is { } last && hill.Bests.Any(b => b.UserId == me.UserId && Math.Abs(b.Time - last.Time) < 0.006);
            view.Slope(hill.Mountain, hill.Race, client, place, isBest, _isInviting.Value || _isNaming.Value || _isAbout.Value, TellAsync);

            if (!isRiding)
            {
                Top(view, hill, me);
                Mountains(view, hill, hasRidden: me?.Last != null);
            }

            if (_problem.Value is { } problem)
            {
                view.Box(["absolute inset-x-3 top-24 mx-auto max-w-md"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            InviteDialog(view, hill);
            NameDialog(view);
            AboutDialog(view);
            ForgetDialog(view);
        });
    }

    private void Top(UIView view, HillView hill, Rider? me)
    {
        view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 md:p-6 pointer-events-none"], key: "top", content: view =>
        {
            view.Column(["gap-2"], content: view =>
            {
                view.Row(["items-center gap-2 pointer-events-auto"], content: view =>
                {
                    view.Heading(["text-4xl md:text-6xl font-extrabold italic leading-none tracking-tight text-white drop-shadow-[0_2px_14px_rgba(20,26,60,0.45)]"], text: "Powder", level: 1);
                    view.Button([Button.GhostMd, "size-11 rounded-full p-0 text-white hover:bg-white/20"], icon: "info", ariaLabel: "About Powder", onClick: async () => _isAbout.Value = true);
                });

                if (hill.Bests.Count > 0)
                {
                    Bests(view, hill.Bests);
                }
            });

            view.Column(["items-end gap-2 pointer-events-auto"], content: view =>
            {
                view.Button([Button.SecondaryMd, "rounded-full whitespace-nowrap max-md:px-3"], "Ride with friends", icon: "users", onClick: InviteAsync);

                foreach (var rider in hill.Race.Riders.Take(8))
                {
                    RiderChip(view, rider, isMe: rider == me, isAlone: hill.Race.Riders.Count == 1);
                }
            });
        });
    }

    private void RiderChip(UIView view, Rider rider, bool isMe, bool isAlone)
    {
        var text = rider.Stage == Stage.Riding ? $"{rider.Name}, riding" : rider.Last is { } last && !isAlone ? $"{rider.Name}  {RaceRules.Show(last.Time)}" : rider.Name;

        if (isMe)
        {
            view.Button([Button.SecondarySm, "rounded-full"], key: $"rider-{rider.Client}", ariaLabel: $"Your name: {rider.Name}", onClick: async () => _isNaming.Value = true, content: view =>
                view.Row(["items-center gap-2"], content: view =>
                {
                    Dot(view, rider.Color);
                    view.Text(["text-sm font-medium"], text);
                    view.Icon(["size-3.5 opacity-60"], name: "pencil");
                }));
            return;
        }

        view.Row(["h-8 items-center gap-2 rounded-full bg-card/85 px-3"], key: $"rider-{rider.Client}", content: view =>
        {
            Dot(view, rider.Color);
            view.Text(["text-sm font-medium"], text);
        });
    }

    private static void Dot(UIView view, int color) => view.Box([$"size-2.5 shrink-0 rounded-full bg-[{Colors[color % Colors.Length]}]"]);

    private static void Bests(UIView view, IReadOnlyList<Best> bests) =>
        view.Column(["w-fit gap-0.5 rounded-xl bg-card/85 px-3 py-2"], key: "bests", content: view =>
        {
            for (var i = 0; i < bests.Count; i++)
            {
                var best = bests[i];
                view.Row(["items-center gap-2 text-sm", i > 0 ? "max-md:hidden" : ""], key: $"best-{i}", content: view =>
                {
                    Dot(view, best.Color);
                    view.Text(["min-w-0 max-w-36 flex-1 truncate font-medium"], best.Name);
                    view.Text(["tabular-nums"], RaceRules.Show(best.Time));
                });
            }
        });

    private void Mountains(UIView view, HillView hill, bool hasRidden)
    {
        view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-xl md:max-w-2xl gap-2 px-3 pb-3 md:pb-6 pointer-events-none"], key: "mountains", content: view =>
        {
            view.Row(["-mx-3 items-center gap-1.5 overflow-x-auto px-3 md:justify-center [scrollbar-width:none] pointer-events-auto"], key: "chips", content: view =>
            {
                if (hill.Waiting is { } waiting)
                {
                    view.Button([Button.SecondarySm, "h-9 shrink-0 rounded-full"], waiting.Name, key: waiting.Id, icon: "sparkles", onClick: () => GoToAsync(waiting));
                }

                if (ReadyMountains.Find(hill.Mountain.Id) == null)
                {
                    view.Button([Button.PrimarySm, "h-9 shrink-0 rounded-full"], hill.Mountain.Name, key: hill.Mountain.Id, onClick: () => Task.CompletedTask);
                }

                foreach (var mountain in ReadyMountains.All)
                {
                    view.Button([mountain.Id == hill.Mountain.Id ? Button.PrimarySm : Button.SecondarySm, "h-9 shrink-0 rounded-full"], mountain.Name, key: mountain.Id, onClick: () => GoToAsync(mountain));
                }
            });

            view.Composer(["default", "rounded-2xl border-0 bg-card pointer-events-auto"], key: "wish", placeholder: hill.IsDesigning ? "Making your mountain" : "Or say what mountain you want", ariaLabel: "What mountain do you want?", busy: hill.IsDesigning, maxRows: 3, spaceToTalk: false,
                onSubmit: WishAsync, onTalk: WishAsync);
        });
    }

    private void InviteDialog(UIView view, HillView hill) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "Ride with friends", description: "Friends who open the link to this slope ride here with you.", open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, content: view =>
        {
            var link = app.JoinUrl(new { room = app.SessionIdentity.Room, run = hill.Mountain.Id });
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Box(["rounded-2xl bg-white p-3"], content: view => view.QR(["size-48"], value: link, size: 192, alt: "Join with a phone"));
                view.CopyField(link, label: "Link to this slope", style: ["default", "w-full"]);
                view.CopyField(app.JoinUrl(new { run = hill.Mountain.Id }), label: $"Link to {hill.Mountain.Name} and its best times", style: ["default", "w-full"]);
            });
        });

    private void NameDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-sm"], title: "Your name", description: "The others see your name beside your rider and your times.", open: _isNaming.Value, onOpenChange: async open => _isNaming.Value = open, content: view =>
            view.Column(["gap-3"], content: view =>
            {
                view.TextField(["default"], bind: _nameDraft, ariaLabel: "Your name", maxLength: RaceRules.LongestName, onSubmit: async _ => await RenameAsync(), clearOnSubmit: false, invalid: _nameProblem.Value != null);

                if (_nameProblem.Value is { } problem)
                {
                    view.Text(["text-sm font-medium text-error-primary"], problem);
                }

                view.Button([Button.PrimaryMd], "Save", onClick: RenameAsync);
            }));

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Powder", description: "Snowboarding that you steer with your body.", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-3 text-sm"], content: view =>
            {
                view.Text(["block"], "The camera picture is read on your own device and goes nowhere else. The others only see your rider.");
                view.Text(["block"], "Your name, your best time on each mountain and that ride are kept, so that others can race against you. A ride with friends stays among them. What you haven't used for 90 days is deleted.");
                view.Button([Button.OutlineErrorSm, "w-fit rounded-full"], "Delete my data", onClick: async () =>
                {
                    _isAbout.Value = false;
                    _isForgetting.Value = true;
                });
                view.Text(["block text-muted-foreground"], "Finds the body: MediaPipe and its pose model by Google, Apache License 2.0. Draws the mountain: three.js, MIT License. Lettering: Kanit by Cadson Demak, SIL Open Font License.");
            }));

    private void ForgetDialog(UIView view) =>
        view.AlertDialog(open: _isForgetting.Value, onOpenChange: async open => _isForgetting.Value = open, title: "Delete your data?", description: "Your name, times, rides and the mountains you made are deleted, and links to those mountains stop working. This can't be undone.",
            cancelLabel: "Keep it", actionLabel: "Delete", actionStyle: [Button.ErrorMd], onAction: ForgetMeAsync);
}
