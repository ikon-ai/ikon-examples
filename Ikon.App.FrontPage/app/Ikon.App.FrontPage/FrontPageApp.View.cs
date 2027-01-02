public partial class FrontPageApp
{
    private const string Quiet = "h-auto rounded-none px-0 py-1 font-[Inter] text-[13px] font-medium tracking-wide text-muted-foreground underline-offset-4 hover:bg-transparent hover:text-foreground hover:underline";
    private const string Label = "font-[Inter] text-[11px] font-semibold uppercase tracking-[0.14em] text-muted-foreground";
    private const string Small = "font-[Inter] text-[13px] leading-relaxed text-muted-foreground";
    private const string Wide = "mx-auto w-full max-w-[1180px] px-4 md:px-8";

    private readonly ClientReactive<bool> _isStories = new(false);
    private readonly ClientReactive<bool> _isAbout = new(false);

    private void Render(UIView view)
    {
        var page = _page.Value;
        var wait = _wait.Value;

        view.Column(["min-h-dvh bg-background text-foreground"], content: view =>
        {
            Masthead(view);

            if (_problem.Value is { } problem)
            {
                view.Box([Wide, "pt-3 print:hidden"], key: "problem", content: view => view.Alert(problem, tone: SemanticTone.Error, onDismiss: async () => _problem.Value = null));
            }

            if (wait != null)
            {
                view.FrontPageWait(wait.Name, wait.Stage, wait.Found);
            }
            else if (page is not { IsLoaded: true })
            {
                view.Column(["items-center gap-3 py-40"], key: "opening", content: view =>
                {
                    view.Spinner(size: SpinnerSize.Md);
                    view.Text([Small], "Opening the story");
                });
            }
            else if (page.Story is not { } story)
            {
                Missing(view, page);
            }
            else
            {
                Toolbar(view, page);
                var id = page.Id!;
                view.FrontPageStory(story, page.Json, id, page.Version, page.IsMine || page.IsSample, _rows.Value, ShowRowsAsync, key: $"story-{id}-{page.Version}");
            }

            StoriesDialog(view);
            AboutDialog(view);
        });
    }

    private void Masthead(UIView view) => view.Box(["sticky top-0 z-30 border-b border-foreground bg-background print:hidden"], key: "masthead", content: view =>
        view.Row([Wide, "h-14 items-center justify-between gap-3"], content: view =>
        {
            view.Row(["min-w-0 items-baseline gap-3"], content: view =>
            {
                view.Heading(["font-[Inter_Tight] text-[22px] font-extrabold leading-none tracking-tight"], text: "Front Page", level: 1);
                view.Text([Label, "max-md:hidden"], "Your spreadsheet as a news story");
            });
            view.Row(["shrink-0 items-center gap-4 md:gap-6"], content: view =>
            {
                view.Button([Button.GhostSm, Quiet], "Stories", key: "stories", onClick: async () =>
                {
                    _isStories.Value = true;
                    await LoadMineAsync(ReactiveScope.UserId);
                });
                view.Button([Button.GhostSm, Quiet], "About", key: "about", onClick: async () => _isAbout.Value = true);

                // A page that waits for its own file says so in the middle of the page. Another page of the same person says it here
                if (_isWriting.Value && _wait.Value == null)
                {
                    view.Text([Small, "max-sm:hidden"], "A story is being written", key: "busy");
                }

                view.FileUpload([Button.PrimaryMd, "h-9 shrink-0 gap-2 rounded-none px-4 font-[Inter] text-[13px] font-semibold"], accept: [".csv", ".tsv", ".txt", ".xlsx", ".xls"], maxFileSize: LargestFile, disabled: _isWriting.Value, key: "add",
                    onValidationError: async _ => _problem.Value = $"Choose a CSV or Excel file of at most {LargestFile / 1024 / 1024} MB.",
                    onUploadStart: UploadStartAsync, onUploadComplete: UploadCompleteAsync, onUploadError: async _ => UploadFailed("The file didn't arrive. Try again."),
                    content: view =>
                    {
                        view.Icon(["size-4"], name: "upload");
                        view.Text(["max-sm:sr-only"], text: "Your spreadsheet");
                    });
            });
        }));

    /// <summary>The line between the masthead and the story: which story this is, whose it is, and what its owner can do with it.</summary>
    private void Toolbar(UIView view, StoryPage page) => view.Box(["border-b border-border print:hidden"], key: "desk", content: view =>
        view.Column([Wide, "gap-2 py-3"], content: view =>
        {
            var id = page.Id!;

            if (page.IsSample)
            {
                view.Row(["flex-wrap items-center gap-x-5 gap-y-1"], content: view =>
                {
                    view.Text([Label], "Ready stories");

                    foreach (var sample in Samples.All)
                    {
                        view.Button([Button.GhostSm, Quiet, sample.Id == id ? "text-foreground underline" : ""], sample.Name, key: sample.Id, onClick: async () => await OpenStoryAsync(ReactiveScope.ClientId, ReactiveScope.UserId, sample.Id));
                    }
                });
                view.Text([Small], "Add your own file and it stays yours. The AI gets the names of columns and groups and the figures worked out for them, never the file or its rows, and it keeps nothing.");
                return;
            }

            if (!page.IsMine)
            {
                view.Row(["flex-wrap items-center justify-between gap-x-5 gap-y-1"], content: view =>
                {
                    view.Text([Small], "Somebody shared this story with you. You can see its figures and charts, but not the file they came from or its rows.");
                    view.Button([Button.GhostSm, Quiet, "text-foreground"], "Make one from your own file", key: "home", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
                });
                return;
            }

            var busy = _isWriting.Value ? "A story is being written" : null;
            view.Row(["flex-wrap items-center justify-between gap-x-6 gap-y-1"], content: view =>
            {
                view.Row(["min-w-0 items-baseline gap-3"], content: view =>
                {
                    view.Text([Label], page.IsShared ? "Shared by link" : "Only you");
                    view.Text([Small, "truncate"], page.Name);
                });
                view.Row(["flex-wrap items-center gap-x-5"], content: view =>
                {
                    view.Button([Button.GhostSm, Quiet], _isWriting.Value ? "Writing" : "Write again", key: "rewrite", disabled: busy != null, disabledReason: busy, onClick: async () => await RewriteAsync(id, page.Version));
                    view.Button([Button.GhostSm, Quiet], page.IsShared ? "Stop sharing" : "Share by link", key: "share", disabled: busy != null && !page.IsShared, disabledReason: page.IsShared ? null : busy,
                        onClick: () => page.IsShared ? UnshareAsync(id) : ShareAsync(id, page.Version));
                    view.AlertDialog(title: "Delete this story?", description: "The story and its file go for good, and its link stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                        onAction: () => DeleteOneAsync(id), key: "delete", trigger: view => view.Button([Button.OutlineErrorSm, "h-7 rounded-none font-[Inter] text-[13px]"], "Delete"));
                });
            });

            if (page.IsShared)
            {
                view.CopyField(app.JoinUrl(new { story = id }), label: "Anybody with this link can read the story with its charts and figures: sums, averages and counts for each group or date. Where a group or a date has one row, that is the row's number. Nobody gets the file or the rows behind a figure.", style: ["default", "w-full max-w-xl"]);
            }

            if (page.Note.Length > 0)
            {
                view.Text([Small, "text-foreground"], page.Note, key: "note");
            }
        }));

    private void Missing(UIView view, StoryPage page) => view.Column(["items-center gap-4 px-6 py-36 text-center"], key: "missing", content: view =>
    {
        view.Heading(["font-[Inter_Tight] text-3xl font-extrabold tracking-tight"], text: page.IsFailed ? "This story can't be read right now" : "This story is private or gone", level: 2);
        view.Text([Small, "max-w-sm"], page.IsFailed ? "Try again in a moment." : "The story's owner has not shared it or has deleted it, or nobody opened it for 90 days.");
        view.Row(["gap-5"], content: view =>
        {
            if (page is { IsFailed: true, Id: { } id })
            {
                view.Button([Button.GhostSm, Quiet, "text-foreground"], "Try again", key: "again", onClick: async () => await OpenStoryAsync(ReactiveScope.ClientId, ReactiveScope.UserId, id));
            }

            view.Button([Button.GhostSm, Quiet, "text-foreground"], "Read a ready story", key: "ready", onClick: async () => await ClientFunctions.NavigateToAsync(app.JoinUrl(new { })));
        });
    });

    private void StoriesDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-lg overflow-y-auto rounded-none"], title: "Stories", description: "", open: _isStories.Value, onOpenChange: async open => _isStories.Value = open, content: view =>
            view.Column(["gap-0"], content: view =>
            {
                view.Text([Label, "pb-1"], "Yours");

                if (_mine.Value.Count == 0)
                {
                    view.Text([Small, "pb-4"], "None yet. Add a CSV or Excel file with “Your spreadsheet”.");
                }

                foreach (var card in _mine.Value)
                {
                    StoryButton(view, card.Id, card.Title, $"{card.Name} · {card.MadeAt.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}{(card.IsShared ? " · shared by link" : "")}");
                }

                view.Text([Label, "pb-1 pt-5"], "Ready stories");

                foreach (var sample in Samples.All)
                {
                    StoryButton(view, sample.Id, sample.Name, "Comes with Front Page");
                }
            }));

    private void StoryButton(UIView view, string id, string title, string under) =>
        view.Button([Button.GhostMd, "h-auto w-full flex-col items-start gap-0.5 whitespace-normal rounded-none border-t border-border px-0 py-3 text-left hover:bg-transparent"], key: id, ariaLabel: $"Open {title}",
            onClick: async () =>
            {
                _isStories.Value = false;
                await OpenStoryAsync(ReactiveScope.ClientId, ReactiveScope.UserId, id);
            }, content: view =>
            {
                view.Text(["font-[Inter_Tight] text-[17px] font-bold leading-snug tracking-tight"], title);
                view.Text([Small], under);
            });

    private void AboutDialog(UIView view) =>
        view.Dialog(contentStyle: ["default", "max-h-[88dvh] max-w-md overflow-y-auto rounded-none"], title: "About Front Page", description: "", open: _isAbout.Value, onOpenChange: async open => _isAbout.Value = open, content: view =>
            view.Column(["gap-4"], content: view =>
            {
                view.Column(["gap-2", Small], content: view =>
                {
                    view.Text(["block"], "Add a spreadsheet and Front Page writes a news story about it. Every figure in the story is worked out by ordinary arithmetic, not by an AI. Press a figure to see its working and the rows it came from.");
                    view.Text(["block"], "An AI, Claude Haiku from Anthropic, chooses which findings make the story and writes the words around the figures. It gets the names of your columns, the names of groups such as a month, a region or a department, and the figures worked out for them. It is never sent the file or its rows. Where a group or a date has only one row, its figure is that row's number. The AI runs at Amazon, which keeps nothing of what it is sent and trains no AI on it.");
                    view.Text(["block"], "A sentence is printed only if every number in it is one of those figures, its words for a rise or a fall stand beside a figure that went that way, a figure stands beside the month or group it is about, and it does not say why something happened or what comes next. What cannot be checked is left out and counted under the story.");
                    view.Text(["block"], $"Your file and your stories are yours alone. A story gets a link only when you share it. OpenAI then reads its words first and keeps nothing. A reader gets the story with its charts and figures, which are sums, averages and counts for each group or date, and never the file or the rows behind a figure. You keep up to {MostStories} stories until you delete them or nobody opens them for 90 days.");
                    view.Text(["block"], $"In a day Front Page writes up to {DailyLimit.Most(Costly.Story)} stories for you, rewrites up to {DailyLimit.Most(Costly.Rewrite)} times and makes up to {DailyLimit.Most(Costly.Share)} links. That count is kept for two days, also when you delete your data.");
                    view.Text(["block"], "Fonts: Inter and Inter Tight by Rasmus Andersson, Newsreader by Production Type, SIL Open Font License.");
                });
                view.AlertDialog(title: "Delete your data?", description: "Your stories, their files and their links go for good.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true,
                    onAction: DeleteMineAsync, key: "erase", trigger: view => view.Button([Button.OutlineErrorSm, "self-start rounded-none"], "Delete my data"));
            }));
}
