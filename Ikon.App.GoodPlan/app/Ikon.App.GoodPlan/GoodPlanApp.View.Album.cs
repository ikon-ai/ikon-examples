/// <summary>The album page, the character dialog and the invitation.</summary>
public partial class GoodPlanApp
{
    private Me Mine => _me.ValueFor(ReactiveScope.UserId) ?? Me.Of(Cast.All[0].Name, Cast.All[0].Hero);

    private string InviteLink => app.JoinUrl(new { room = app.SessionIdentity.Room });

    private void AlbumPage(UIView view) =>
        view.Column(["min-h-0 w-full flex-1 overflow-y-auto"], content: view =>
            view.Column(["mx-auto w-full max-w-[84rem] gap-6 px-4 py-6 md:px-8 md:py-10"], content: view =>
            {
                if (_album.Value is not { Stories.Count: > 0 } album)
                {
                    view.Heading([Title, "text-3xl md:text-5xl"], text: "This album isn't here any more", level: 1);
                    view.Button([Button.PrimaryLg, "self-start"], "Make a plan of your own", onClick: PlayOwnAsync);
                    return;
                }

                view.Row(["flex-wrap items-center gap-3"], content: view =>
                {
                    view.Column(["min-w-0 flex-1 basis-72"], content: view =>
                    {
                        view.Text(["block text-lg font-bold text-muted-foreground"], "Good Plan");
                        view.Heading([Title, "text-3xl md:text-5xl"], text: album.Winners.Count > 0 && album.Stories.Select(s => s.Who).Distinct().Count() > 1 ? $"{string.Join(" & ", album.Winners.Select(w => w.Name))} won" : "How the plans went", level: 1);
                    });
                    ShareButton(view, album.Id);
                    view.Button([Button.SecondaryLg, Ink, "bg-card"], "Play", onClick: PlayOwnAsync);

                    if (IsMine(album))
                    {
                        view.AlertDialog(title: "Delete this album?", description: "The link to the album stops working.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: () => DeleteWholeAlbumAsync(album),
                            trigger: view => view.Button([Button.GhostMd], icon: "trash-2", ariaLabel: "Delete this album"));
                    }
                });

                Comics(view, album.Stories, story => album.CanRemove(story, HashOf(ReactiveScope.UserId)), story => RemoveFromAlbumAsync(album, story));
                SmallPrint(view);
            }));

    private Task PlayOwnAsync() => ClientFunctions.NavigateToAsync(app.JoinUrl(new { room = NewId()[..12] }));

    private static void Comics(UIView view, IReadOnlyList<Story> stories, Func<Story, bool> canRemove, Func<Story, Task> remove) =>
        view.Box(["grid w-full gap-x-6 gap-y-8 pt-3 md:grid-cols-2 lg:grid-cols-3"], key: "comics", content: view =>
        {
            foreach (var story in stories)
            {
                view.Column(["min-w-0 gap-2.5"], key: story.Id, content: view =>
                {
                    view.Comic(story, null, hasSound: true, style: ["relative aspect-square w-full"]);
                    view.Heading([Title, "text-xl"], text: story.Situation, level: 2);
                    view.Row(["items-start gap-2"], content: view =>
                    {
                        view.Text(["min-w-0 flex-1 text-lg leading-snug"], $"{story.Name}: {story.Plan.Text}");

                        if (canRemove(story))
                        {
                            RemoveButton(view, story, () => remove(story), isSmall: true);
                        }
                    });
                });
            }
        });

    private static void SmallPrint(UIView view) =>
        view.Column(["gap-1 pt-6"], key: "small-print", content: view =>
        {
            view.AIDisclosure(AIDisclosureKind.GeneratedContent, text: "Written, drawn and spoken by AI.");
            view.Text(["block text-sm text-muted-foreground"], "The lettering is Grandstander, under the SIL Open Font License.");
        });

    /// <summary>A person's earlier albums.</summary>
    private void Shelf(UIView view, string? except)
    {
        var posters = _posters.Value.All.Where(p => p.Id != except).ToList();

        if (posters.Count == 0)
        {
            return;
        }

        view.Column(["gap-3"], key: "shelf", content: view =>
        {
            view.Heading([Title, "text-xl md:text-3xl"], text: "Earlier albums", level: 2);
            view.Box(["grid w-full grid-cols-2 gap-3 md:grid-cols-4 lg:grid-cols-6"], content: view =>
            {
                foreach (var poster in posters)
                {
                    view.Link([$"flex flex-col overflow-hidden rounded-2xl bg-card text-foreground no-underline {Ink}"], key: poster.Id, href: app.JoinUrl(new { album = poster.Id }), rel: "external", content: view =>
                    {
                        view.Image(["aspect-square w-full object-cover"], src: poster.Picture, alt: "");
                        view.Text(["block px-3 py-2 font-bold leading-tight"], poster.Title);
                    });
                }
            });
        });
    }

    private void OpenCasting()
    {
        _nameDraft.Value = Mine.Name;
        _isCasting.Value = true;
    }

    /// <summary>Takes a new name once it is checked, because everybody in the room and in the album sees it.</summary>
    private async Task RenameAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var name = Rules.Clean(_nameDraft.Value, Rules.LongestName);

        if (name.Length == 0 || name == Mine.Name || _busy.Value != null)
        {
            return;
        }

        _busy.Value = "name";

        try
        {
            if (!await IsGoodNameAsync(name))
            {
                throw new UserException("That name can't be used here. Try another one.");
            }

            _me.UpdateFor(userId, me => me! with { Name = name });
            _problem.SetFor(client, null);
        }
        finally
        {
            _busy.SetFor(client, null);
        }
    }

    // The name follows the character until the person writes one of their own
    private void Choose(Cast.Member member)
    {
        var isOwn = Cast.All.All(m => m.Name != Mine.Name);
        _me.Value = Me.Of(isOwn ? Mine.Name : member.Name, member.Hero);
        _nameDraft.Value = Mine.Name;
    }

    private void CastingDialog(UIView view, Game game) =>
        view.Dialog(open: _isCasting.Value, onOpenChange: async open =>
        {
            _isCasting.Value = open;
            await RenameAsync();
        }, title: "Who are you?", contentStyle: ["default", $"max-w-xl bg-card {Ink}"], content: view =>
        {
            view.Column(["gap-4"], content: view =>
            {
                view.Row(["items-end gap-3"], content: view =>
                {
                    view.Image([$"size-20 shrink-0 rounded-2xl object-cover bg-muted {Ink}"], src: Mine.Url, alt: "You");
                    view.Box(["min-w-0 flex-1"], content: view => view.TextField(label: "Name", bind: _nameDraft, maxLength: Rules.LongestName, onSubmit: async _ => await RenameAsync()));
                });
                view.Box(["grid grid-cols-4 gap-2"], content: view =>
                {
                    foreach (var member in Cast.All)
                    {
                        HeroTile(view, member);
                    }
                });
                view.Row(["items-end gap-2"], content: view =>
                {
                    view.Box(["min-w-0 flex-1"], content: view => view.TextField(label: "Or describe someone", bind: _lookDraft, placeholder: "A snail in a tuxedo", maxLength: Rules.LongestLook, onSubmit: DescribeHeroAsync));
                    var isDrawing = _busy.Value == "hero";
                    view.Button([Button.SecondaryMd, "border-2 border-foreground bg-muted"], isDrawing ? "Drawing" : "Draw", disabled: isDrawing, onClick: async () => await DescribeHeroAsync(_lookDraft.Value));
                });

                if (_problem.Value is { } problem)
                {
                    view.Text(["block font-bold text-destructive"], problem);
                }

                view.Button([Button.PrimaryLg, "w-full"], "Done", disabled: _busy.Value == "name", onClick: async () =>
                {
                    var client = ReactiveScope.ClientId;
                    await RenameAsync();
                    _isCasting.SetFor(client, false);
                });
                view.AlertDialog(title: "Delete your data?", description: "Your name, character, comics and the albums you hosted go for good.", cancelLabel: "Cancel", actionLabel: "Delete", destructive: true, onAction: DeleteMineAsync,
                    trigger: view => view.Button([Button.OutlineErrorSm, "self-center"], "Delete my data"));
            });
        });

    private void HeroTile(UIView view, Cast.Member member)
    {
        var isMine = Mine.Path == member.Hero.Path;
        view.Button(["flex w-full flex-col overflow-hidden rounded-xl border-[3px] p-0", isMine ? "border-primary bg-foreground text-card" : "border-foreground bg-card text-foreground"], key: member.Id, ariaLabel: member.Name, onClick: async () => Choose(member), content: view =>
        {
            view.Image(["aspect-square w-full object-cover"], src: member.Hero.Url, alt: "");
            view.Text(["block w-full truncate px-1 py-1 text-center text-xs font-bold md:text-sm"], member.Name);
        });
    }

    private void InviteDialog(UIView view) =>
        view.Dialog(open: _isInviting.Value, onOpenChange: async open => _isInviting.Value = open, title: "Invite", contentStyle: ["default", $"max-w-sm bg-card {Ink}"], content: view =>
        {
            view.Column(["items-center gap-4"], content: view =>
            {
                view.Box([$"rounded-2xl bg-white p-3 {Ink}"], content: view => view.QR(["size-56"], value: InviteLink, size: 224, alt: "Join with a phone"));
                view.CopyField(InviteLink, clamp: true, style: ["default", "w-full min-w-0"]);

                if (IsHost)
                {
                    view.Button([Button.SecondaryMd, "w-full border-2 border-foreground bg-muted"], IsBigScreen ? "Play on this screen too" : "Use this as the big screen", onClick: async () =>
                    {
                        if (!_bigScreens.Remove(ReactiveScope.ClientId))
                        {
                            _bigScreens.Add(ReactiveScope.ClientId);
                        }

                        _isInviting.Value = false;
                        GoOnIfEveryoneIsIn();
                    });
                }
            });
        });
}
