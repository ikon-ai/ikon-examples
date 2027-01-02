/// <summary>Changes a campaign: by a wish in the person's own words, or by hand.</summary>
public partial class ShopfrontApp
{
    private const int LongestWish = 300;

    /// <summary>Does what somebody asked for, such as "for Christmas" or "in Finnish and German", and only that.</summary>
    private async Task WishAsync(string words)
    {
        var wish = Copy.Clean(words, LongestWish);

        if (wish.Length == 0 || _changing.Value != null)
        {
            return;
        }

        var client = ReactiveScope.ClientId;
        var userId = ReactiveScope.UserId;
        var piece = _piece.Value;
        var language = _language.Value;
        Use(a => a.WhyNotChange(), a => a with { Changes = a.Changes + 1 });
        var campaign = Own().Now;
        _changing.Value = "Making a change";
        _problem.Value = null;
        var isOver = false;

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "changing a campaign");
            var checking = CheckAsync();
            var plan = await AskAsync<Script.Plan>([Director, SecondDirector], LongestWriting, Script.Planner, $"""
                {Facts(campaign)}
                The idea: {campaign.Idea.Line}
                The voice: {campaign.Idea.Tone}
                The place in the pictures: {campaign.Idea.Place}
                The look: {campaign.Look.Typeface}, {campaign.Look.Setting}, {campaign.Look.Shape}, paper {campaign.Look.Palette.Paper}, ink {campaign.Look.Palette.Ink}, accent {campaign.Look.Palette.Accent}, pop {campaign.Look.Palette.Pop}
                The languages: {string.Join(", ", campaign.Copies.Select(c => Languages.Find(c.Language).Name))}
                The words:
                {string.Join('\n', campaign.Copies[0].Words.Select(w => $"{w.Key}: «{w.Value}»"))}
                The person is looking at: {(piece is { } p ? Piece.Of(p).Name : "the whole campaign")}

                The wish: «{wish}»
                """, _ => null, ReasoningEffort.None);

            if (!await checking)
            {
                throw new UserException("Those words can't be used in an ad for everybody. Ask in another way.");
            }

            // Without these the wish itself names the change, and the idea stays
            if (!await IsFineAsync($"{plan.Name}\n{plan.Idea}\n{plan.Tone}\n{plan.WhyNot}"))
            {
                (plan.Name, plan.Idea, plan.Tone, plan.WhyNot) = ("", "", "", "");
            }

            if (!plan.IsPossible)
            {
                throw new UserException(plan.WhyNot.Length > 0 ? Copy.Clean(plan.WhyNot, 200) : "This change can't be made here. Try something about the words, the look or the pictures.");
            }

            var scenes = plan.Pictures.Where(p => Piece.Of(p).HasScene).Distinct().Select(p => new Scene(NewId(), p)).ToList();
            var change = Change.Of(plan, campaign, wish) with { Scenes = scenes.ToDictionary(s => s.Piece, s => s.Id) };
            var step = NewId();

            // The look changes at once, and the words follow when they are written and checked
            var after = Update(p => scenes.Aggregate(p, (all, scene) => all.With(scene)) with { History = p.History.Add((change with { Dropped = null }).Apply(p.Now), change.Name, step) });

            if (after == null)
            {
                return;
            }

            PaintAsync(scenes, after.Now).ObserveInBackground();

            try
            {
                change = await WriteChangeAsync(change, plan, campaign, wish);
            }
            catch
            {
                // Half a change is not what somebody asked for
                Update(p => ReferenceEquals(p.History.Now, after.Now) ? p with { History = p.History.Undo() } : p);
                throw;
            }

            after = Update(p => p with { History = p.History.Finish(step, (to, since) => change.Apply(to, since)) });

            if (after == null)
            {
                return;
            }

            if (change.Added is { Count: > 0 } added)
            {
                _language.SetFor(client, added[0].Language);
            }
            else if (after.Now.Copies.All(c => c.Language != language))
            {
                _language.SetFor(client, "");
            }

            _wish.SetFor(client, "");
            await Task.WhenAll(KeepAsync(), ListAsync(userId, isOwner: after.Owner == HashOf(userId)));
        }
        catch (Exception e) when (e is not UserException)
        {
            Log.Instance.Warning($"A wish in room {app.SessionIdentity.Room} was not done: {e.Message}");
            throw new UserException("The change wasn't made. Try again.");
        }
        finally
        {
            isOver = true;
            _changing.Value = null;
        }

        // The others see the wish only once it is checked
        async Task<bool> CheckAsync()
        {
            var isFriendly = await IsFriendlyAsync(wish);

            if (isFriendly && !isOver)
            {
                _changing.Value = wish;
            }

            return isFriendly;
        }
    }

    /// <summary>Writes what the plan asks for, in every language the campaign has or gets.</summary>
    private static async Task<Change> WriteChangeAsync(Change change, Script.Plan plan, Campaign campaign, string wish)
    {
        var next = change.Apply(campaign);
        var first = campaign.Copies.First(c => next.Copies.Any(n => n.Language == c.Language));

        if (change.Slots is { Count: > 0 } slots)
        {
            var task = $"«{wish}»\nOnly these lines may change: {string.Join(", ", slots)}.";
            var written = await MakeHonestAsync(next, first.With(await WriteAsync(next, first, task), slots), slots, task);
            var others = campaign.Copies.Where(c => c.Language != first.Language && next.Copies.Any(n => n.Language == c.Language));
            var source = next with { Copies = [written] };
            change = change with { Rewritten = [written, .. await Task.WhenAll(others.Select(c => TranslateAsync(source, c.Language)))] };
            next = source;
        }

        var added = plan.AddLanguages.Select(Languages.Read).OfType<Languages.Language>().Select(l => l.Code).Distinct().Where(l => campaign.Copies.All(c => c.Language != l)).Take(Languages.MostInCampaign - campaign.Copies.Count).ToList();

        if (plan.AddLanguages.Count > 0 && added.Count == 0 && change is { Slots.Count: 0, Scenes.Count: 0 } && plan is { ChangesColours: false, ChangesDesign: false })
        {
            throw new UserException(campaign.Copies.Count >= Languages.MostInCampaign ? $"A campaign can have {Languages.MostInCampaign} languages." : "The campaign already has that language, or it can't be written in it.");
        }

        return change with { Added = [.. await Task.WhenAll(added.Select(l => TranslateAsync(next with { Copies = [next.CopyIn(first.Language)] }, l)))] };
    }

    /// <summary>Puts a line the way somebody wrote it by hand.</summary>
    private async Task RewriteAsync(string language, Slot slot, string words)
    {
        var text = Copy.Clean(words, Copy.LongestOf(slot));

        // Leaving a field of an example as it was must not make the example this room's campaign
        if (Seen is { } seen && !seen.IsRewrite(language, slot, text))
        {
            return;
        }

        if (text.Length > 0 && !await IsFriendlyAsync(text))
        {
            throw new UserException("Those words can't be used in an ad for everybody. Write them another way.");
        }

        var before = Own().Now.CopyIn(language);

        // What a person writes about their product is something they told, so that a later rewrite may keep it
        Update(p => p with { History = p.History.Add(new Change("", Facts: text.Length > 0 ? [text] : null).Apply(p.Now.Rewrite(before.Language, slot, text)), $"{Copy.LabelOf(slot)} by hand") });
        await KeepAsync();
        await ListAsync(ReactiveScope.UserId, isOwner: _project.Value?.Owner == Me);
    }

    private async Task PriceAsync(string words)
    {
        var price = Copy.Clean(words, 24);

        if (price.Length > 0 && !await IsFriendlyAsync(price))
        {
            throw new UserException("Those words can't be used as a price. Write the price another way.");
        }

        Own();
        Update(p => p with { IsPriceAsked = true, History = price == p.Now.Price ? p.History : p.History.Add(p.Now with { Price = price }, "Price") });
        _priceDraft.Value = "";
        await KeepAsync();
        await ListAsync(ReactiveScope.UserId, isOwner: _project.Value?.Owner == Me);
    }

    private async Task GoAsync(Func<History, History> go)
    {
        Update(p => p with { History = go(p.History) });
        await KeepAsync();
    }

    private async Task PickAsync(PieceId piece)
    {
        Own();
        var me = Me;
        Update(p => p.Pick(piece, me));
        await KeepAsync();
        await ListAsync(ReactiveScope.UserId, isOwner: _project.Value?.Owner == me);
    }

    private async Task SayAsync(PieceId piece, string words)
    {
        var text = Copy.Clean(words, 400);
        var name = Copy.Clean(_name.Value ?? _nameDraft.Value, 24);

        if (text.Length == 0)
        {
            return;
        }

        if (name.Length == 0)
        {
            throw new UserException("Write your name first, so that the others know who wrote the comment.");
        }

        var naming = name == _name.Value ? Task.FromResult(true) : IsGoodNameAsync(name);

        if (!await IsFriendlyAsync($"{name}: {text}"))
        {
            throw new UserException("Write the comment in a friendlier way.");
        }

        if (!await naming)
        {
            throw new UserException("That name can't be used here. Try another one.");
        }

        Own();
        _name.Value = name;
        var me = Me;
        Update(p => p.Say(new Note(NewId(), piece, me, name, text, DateTimeOffset.UtcNow)));
        _noteDraft.Value = "";
        _problem.Value = null;
        await KeepAsync();
        await ListAsync(ReactiveScope.UserId, isOwner: _project.Value?.Owner == me);
    }

    private async Task UnsayAsync(string noteId)
    {
        var me = Me;
        Update(p => p with { Notes = [.. p.Notes.Where(n => n.Id != noteId || n.Who != me && p.Owner != me)] });
        await KeepAsync();
    }

    /// <summary>Asks the page to make the files, once the pictures have the pixels for it.</summary>
    private async Task TakeAsync(PieceId? piece)
    {
        if (_order.Value != null)
        {
            return;
        }

        var number = Interlocked.Increment(ref _orders);
        _order.Value = new Order(number, piece, IsReady: false);

        if (_project.Value != null)
        {
            await EnlargeAsync();
        }

        _order.Value = new Order(number, piece, IsReady: true);
    }
}
