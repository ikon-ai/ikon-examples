public partial class GolemApp
{
    private const long LargestPicture = 15 * 1024 * 1024;

    private const string About =
        "What you type, say or show goes to AI services that model the figure, speak for it and check it: Google, xAI, OpenAI and Groq. None of them trains on it, and xAI keeps talks for 30 days. " +
        "Golem keeps your figures and the last lines of each talk until you remove them, or for 90 days after your last visit. A photo is not kept.";

    private static readonly string[] Ideas = ["A retired pirate who knits", "A nervous avocado", "An opera singer walrus", "A teapot with a grudge"];

    private void Render(UIView view)
    {
        var figure = _figure.Value;

        view.Box(["relative h-dvh w-full overflow-hidden"], content: view =>
        {
            view.Golem(figure, _act.Value, _making.Value, _listening.Value, _said.Value.Length > 0, OnPictureAsync);

            view.Row(["absolute inset-x-0 top-0 items-start justify-between gap-3 p-4 pointer-events-none"], key: "top", content: view =>
            {
                view.Heading(["text-2xl font-bold leading-none", Clay.IsDark(figure.Paper) ? "text-background" : "text-foreground"], text: figure.Name.Length > 0 ? figure.Name : "Golem", level: 1);
                Actions(view, figure);
            });

            view.Column(["absolute inset-x-0 bottom-0 mx-auto w-full max-w-xl items-stretch gap-3 px-3 pb-3 pointer-events-none"], key: "panel", content: view => Panel(view, figure));

            view.Dialog(contentStyle: ["default", "max-w-md"], title: $"Share {figure.Name}",
                description: $"Whoever opens the link can talk with {figure.Name} and keep a copy. They get the clay, the name, the voice and the character, and nothing you typed or said. A link stops working when nobody opens it for {Keeper.Lifetime.Days} days, when you don't come for {Keeper.Lifetime.Days} days, or when you remove {figure.Name}.",
                open: _isSharing.Value, onOpenChange: async open => _isSharing.Value = open, content: ShareBox);

            view.Dialog(contentStyle: ["default", "max-w-md"], title: "About Golem", description: About, open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
                view.AlertDialog(title: "Delete your data?", description: "Your figures, their talks and the links to them are deleted. The links stop working at once.", cancelLabel: "Cancel", actionLabel: "Delete",
                    onAction: ForgetMeAsync, trigger: view => view.Button([Button.OutlineErrorSm], "Delete my data")));
        });
    }

    private void Actions(UIView view, Figure figure) =>
        view.Row(["shrink-0 items-center gap-2 pointer-events-auto"], content: view =>
        {
            if (figure.Id.Length > 0)
            {
                view.Button([Button.SecondarySm], icon: "plus", ariaLabel: "New figure", onClick: async () => Open(Figure.Raw));
            }

            if (figure.Id.Length > 0 && !IsMine(figure))
            {
                view.Button([Button.PrimarySm], "Keep", disabled: WhyNotMake() != null, disabledReason: WhyNotMake(), onClick: KeepCopyAsync);
            }
            else if (figure.Id.Length > 0)
            {
                view.Button([Button.SecondarySm], "Share", onClick: OpenSharingAsync);
                view.AlertDialog(title: $"Remove {figure.Name}?", description: $"{figure.Name} goes back to being a lump of clay, and the links to {figure.Name} stop working.", cancelLabel: "Cancel", actionLabel: "Remove",
                    onAction: async () => await RemoveAsync(figure), trigger: view => view.Button([Button.SecondarySm], icon: "trash-2", ariaLabel: $"Remove {figure.Name}"));
            }

            view.Button([Button.SecondarySm], icon: "info", ariaLabel: "About Golem", onClick: async () => _isAbout.Value = true);
        });

    private void ShareBox(UIView view) =>
        view.Column(["gap-3"], content: view =>
        {
            if (_link.Value is { } link)
            {
                view.CopyField(link, label: "Link");
            }
            else
            {
                view.Button([Button.PrimaryMd], _isChecking.Value ? "Checking" : "Make a link", disabled: _isChecking.Value, onClick: ShareAsync);
            }

            if (_hasLinks.Value)
            {
                view.Button([Button.OutlineErrorSm], "Stop sharing", onClick: StopSharingAsync);
            }
        });

    private void Panel(UIView view, Figure figure)
    {
        if (_problem.Value is { } problem)
        {
            view.Box(["pointer-events-auto"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
        }

        if (_note.Value is { } note)
        {
            view.Box(["pointer-events-auto"], key: "note", content: view => view.Alert(note, tone: SemanticTone.Info, onDismiss: async () => _note.Value = null));
        }

        if (_said.Value.Length > 0)
        {
            view.Text(["block self-center rounded-3xl bg-card px-5 py-3 text-center text-lg leading-snug landscape:max-lg:hidden"], key: "said", text: _said.Value);
        }

        view.Row(["-mx-3 items-center gap-2", figure.Id.Length > 0 ? "landscape:max-lg:hidden" : "", "overflow-x-auto px-3 [scrollbar-width:none] pointer-events-auto"], key: "shelf", props: new Dictionary<string, object> { ["data-scroll-fade"] = "clear" }, content: view => Shelf(view, figure));

        var isRaw = figure.Id.Length == 0;

        // Listening costs too, so on a day that is used up the person can only type, and reads why
        var isEnough = (isRaw ? _madeEnoughOn : _talkedEnoughOn).Value == Today;
        view.Composer(["default", "rounded-3xl border-0 bg-card pointer-events-auto"], key: "talk", placeholder: isRaw ? "Describe someone" : $"Talk to {figure.Name}", ariaLabel: isRaw ? "Describe someone" : $"Talk to {figure.Name}",
            busy: _making.Value || _thinking.Value, maxRows: 3,
            leading: isRaw ? Photo : null,
            onCaptureStart: isEnough ? null : StartListeningAsync, onCaptureStop: isEnough ? null : StopListeningAsync,
            onSubmit: HearAsync, onTalk: isEnough ? null : HearAsync);
    }

    private async Task StartListeningAsync(MediaCaptureEvent capture)
    {
        Hush();
        _listening.Value = true;
    }

    private async Task StopListeningAsync(MediaCaptureEvent capture) => _listening.Value = false;

    private void Shelf(UIView view, Figure figure)
    {
        if (_making.Value)
        {
            view.Row(["h-10 items-center gap-2 rounded-full bg-card px-4 text-sm font-semibold"], key: "making", content: view =>
            {
                view.Spinner(["size-4"]);
                view.Text([], "Modelling");
            });

            return;
        }

        foreach (var other in _figures.Value)
        {
            var isOpen = other.Id == figure.Id;

            view.Button([$"size-14 shrink-0 overflow-hidden rounded-2xl p-0 bg-[{Clay.Paper(other.Paper) ?? Figure.Raw.Paper}]", isOpen ? "ring-2 ring-foreground ring-inset" : ""], key: other.Id, ariaLabel: other.Name, onClick: async () => Open(other), content: view =>
            {
                if (other.Picture.Length > 0)
                {
                    view.Image(["size-full object-cover", isOpen ? "opacity-90" : ""], src: other.Picture, alt: "");
                }
            });
        }

        if (figure.Id.Length == 0)
        {
            foreach (var idea in Ideas)
            {
                view.Button(["h-10 shrink-0 rounded-full bg-card px-4 text-sm font-semibold text-foreground"], idea, key: idea, onClick: async () => await HearAsync(idea));
            }
        }
    }

    private void Photo(UIView view) =>
        view.FileUpload([Button.GhostSm, "size-9 shrink-0 rounded-full p-0"], accept: ["image/*"], maxFileSize: LargestPicture, maxImageDimension: 1280, imageFormat: UploadImageFormat.Jpeg, disabled: _making.Value, ariaLabel: "Show a drawing or a thing",
            onValidationError: async _ => _problem.Value = "Choose a picture of at most 15 MB.",
            onUploadStart: args => Task.FromResult<FileUploadResult>(true),
            onUploadComplete: async args => await MakeAsync("", await File.ReadAllBytesAsync(args.LocalTempFilePath!)),
            onUploadError: async _ => _problem.Value = "The picture didn't arrive. Try again.",
            content: view => view.Icon(["size-5"], name: "camera"));
}
