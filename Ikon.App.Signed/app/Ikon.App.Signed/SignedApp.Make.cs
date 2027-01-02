public partial class SignedApp
{
    private readonly ClientReactive<string> _wishDraft = new("");
    private readonly ClientReactive<string> _thanksDraft = new("");

    /// <summary>What the card is waiting for, such as a front that is being painted. Empty when it waits for nothing.</summary>
    [ServerOnly]
    private readonly Reactive<string> _frontStep = new("");

    [ServerOnly]
    private readonly Reactive<string> _songStep = new("");
    private int _isPainting;
    private int _isSinging;
    private CancellationTokenSource _giving = new();

    /// <summary>Makes a front from what the maker says, or changes the one there is.</summary>
    private async Task DesignAsync(string wish)
    {
        _problem.Value = null;
        wish = CardRules.Clean(wish, CardRules.LongestWish);

        if (wish.Length == 0 || Interlocked.Exchange(ref _isPainting, 1) == 1)
        {
            return;
        }

        _wishDraft.Value = wish;

        try
        {
            var before = _card ?? throw new UserException("This card isn't here any more.");

            if (CardRules.WhyNotDraw(before, DateTimeOffset.UtcNow) is { } reason)
            {
                throw new UserException(reason);
            }

            Change(CardRules.WhyNotWish, c => c with { Wishes = c.Wishes + 1 });
            await UseCheckAsync(ReactiveScope.UserId);
            _frontStep.Value = "Thinking of a front";
            var thinking = Designer.ThinkAsync(wish, before.Front);

            if (!await Guard.IsGoodTextAsync(wish))
            {
                throw new UserException("That can't be on a card. Say it another way.");
            }

            var (front, picture) = await thinking;

            // What a model wrote is checked like what a person wrote
            if (!await Guard.IsGoodTextAsync($"{front.Title}. {front.Name}. {front.Occasion}"))
            {
                throw new UserException("That didn't work. Say it another way.");
            }

            Change(c => CardRules.WhyNotDraw(c, DateTimeOffset.UtcNow), c => c with { Front = front, Fronts = c.Fronts + 1 });
            await SaveCardAsync();
            await SendFrontAsync(Readers());
            _wishDraft.Value = "";
            _isChangingFront.Value = false;
            _frontStep.Value = "Painting the front";
            PaintAsync(front, picture, before.Front, ReactiveScope.ClientId).ObserveInBackground();
        }
        catch
        {
            EndPainting();
            throw;
        }
    }

    /// <param name="old">The front that this one takes the place of, if there was one.</param>
    private async Task PaintAsync(Front front, string picture, Front? old, int client)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(3), "painting the front of a card");

            if (await Designer.PaintAsync(picture) is { } jpeg)
            {
                var name = $"front-{NewId()}.jpg";
                await app.Files.Private.WriteBytesAsync(FileOf(name), jpeg, MimeTypes.ImageJpeg);

                try
                {
                    // Also on a card that was given meanwhile, because it would stay without a picture
                    Change(_ => null, c => c with { Front = (c.Front ?? front) with { Art = name } });
                }
                catch (UserException)
                {
                    // The card was deleted meanwhile
                    await ForgetFileAsync(name);
                    return;
                }

                await ForgetFileAsync(old?.Art ?? "");
            }
            else if (old != null)
            {
                Change(_ => null, c => c with { Front = old });
                _problem.SetFor(client, "The new front didn't work out, so the old one is back.");
            }

            await SaveCardAsync();
            await SendFrontAsync(Readers());
        }
        catch (Exception e)
        {
            // The front keeps the plain pattern that it has without a picture
            Log.Instance.Error($"The front of card {CardId} was not painted: {e}");
        }
        finally
        {
            EndPainting();
        }
    }

    private void EndPainting()
    {
        _frontStep.Value = "";
        Interlocked.Exchange(ref _isPainting, 0);
    }

    /// <summary>Makes a song out of everything that is written on the card.</summary>
    private async Task MakeSongAsync(string style)
    {
        _problem.Value = null;
        var card = _card ?? throw new UserException("This card isn't here any more.");

        if (CardRules.WhyNotSing(card, DateTimeOffset.UtcNow) is { } reason)
        {
            throw new UserException(reason);
        }

        if (Interlocked.Exchange(ref _isSinging, 1) == 1)
        {
            return;
        }

        try
        {
            // Counted when it begins, because a song that fails costs as much
            await CountUseAsync(ReactiveScope.UserId, "song", MostSongsADay, "That's enough songs for one day. Come back tomorrow.");
            Change(c => CardRules.WhyNotSing(c, DateTimeOffset.UtcNow), c => c with { Songs = c.Songs + 1 });
        }
        catch
        {
            Interlocked.Exchange(ref _isSinging, 0);
            throw;
        }

        _songStep.Value = "Writing the words";
        ComposeAsync(card, style, ReactiveScope.ClientId).ObserveInBackground();
    }

    private async Task ComposeAsync(Card card, string style, int client)
    {
        var name = "";

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(6), "making the song of a card");
            var clock = Stopwatch.StartNew();
            var sources = CardRules.Sources(card);
            var written = await Songwriter.WriteAsync(card.Front!, sources);
            var writing = clock.Elapsed.TotalSeconds;
            _songStep.Value = "Singing it";
            var sung = await Songwriter.SingAsync(written.Lyrics, Styles.Find(style), () => _songStep.Value = "Listening to every word");
            name = $"song-{NewId()}.mp3";
            await app.Files.Private.WriteBytesAsync(FileOf(name), sung.Mp3, "audio/mpeg");
            var song = new Song(sung.Lines, sung.Seconds, name, style, sources.ToDictionary(s => s.Id, s => card.Find(s.Id)!.Rewritten));
            var old = _card?.Song?.File ?? "";
            Change(c => CardRules.WhyNotTakeSong(c, song, DateTimeOffset.UtcNow), c => c with { Song = song, IsSongTaken = false, Front = c.Front! with { Style = style } });
            await SaveCardAsync();
            await SendSpotsAsync();
            await SendSongAsync(Readers());
            await ForgetFileAsync(old);
            Log.Instance.Info($"Made a song for card {CardId} in {clock.Elapsed.TotalSeconds:0} s: {written.Lyrics.Couplets.Count} pairs of lines from {sources.Count} signatures, written after {writing:0} s in {written.Rounds} rounds, {sung.Heard:P0} of the words heard");
        }
        catch (Exception e)
        {
            if (e is not UserException)
            {
                Log.Instance.Error($"The song of card {CardId} was not made: {e}");
            }

            if (_card?.Song?.File != name)
            {
                await ForgetFileAsync(name);
            }

            _problem.SetFor(client, e is UserException ? e.Message : "The song didn't work out. Try again.");
        }
        finally
        {
            _songStep.Value = "";
            Interlocked.Exchange(ref _isSinging, 0);
        }
    }

    /// <summary>Gives the card, now or at a time.</summary>
    private async Task GiveAsync(DateTimeOffset at)
    {
        _problem.Value = null;
        Change(c => CardRules.WhyNotGive(c, at, DateTimeOffset.UtcNow), c => c with { GiveAt = at });
        _isGiving.Value = false;
        WaitForGiving();
        await SaveCardAsync();
        await TellWhomAsync();
    }

    private async Task TakeBackAsync()
    {
        var song = _card?.Song;
        Change(CardRules.WhyNotTakeBack, c => CardRules.Settled(c with { GiveAt = null, IsSongTaken = false }, DateTimeOffset.UtcNow));
        await _giving.CancelAsync();
        await SaveCardAsync();
        await ForgetSongAsync(song);
    }

    /// <summary>Changes the pages at the moment that the maker chose.</summary>
    private void WaitForGiving()
    {
        _giving.Cancel();
        _giving = new CancellationTokenSource();

        if (_card is not { GiveAt: { } at } || at <= DateTimeOffset.UtcNow)
        {
            return;
        }

        var stop = _giving.Token;
        Task.Run(async () =>
        {
            // An instance that has stopped needs no such wait: when the card is loaded again, PhaseAt compares the times
            while (at > DateTimeOffset.UtcNow)
            {
                var left = at - DateTimeOffset.UtcNow;
                await Task.Delay(left < TimeSpan.FromHours(1) ? left + TimeSpan.FromMilliseconds(50) : TimeSpan.FromHours(1), stop);
            }

            Show();
            await TellWhomAsync();
        }, stop).ObserveInBackground();
    }

    /// <summary>Sends the card to whom it is for, as soon as it is given, so that it opens without waiting.</summary>
    private async Task TellWhomAsync() => await Task.WhenAll(_places.Where(p => p.Value == Place.Whom).Select(p => SendAllAsync(p.Key)));

    private async Task ThankAsync(string thanks)
    {
        _problem.Value = null;
        thanks = CardRules.Clean(thanks, CardRules.LongestThanks);
        _thanksDraft.Value = thanks;

        Change(c => CardRules.WhyNotThank(c, thanks, DateTimeOffset.UtcNow) ?? CardRules.WhyNotWish(c), c => c with { Wishes = c.Wishes + 1 });
        await UseCheckAsync(ReactiveScope.UserId);

        if (!await Guard.IsGoodTextAsync(thanks))
        {
            throw new UserException("That can't be sent. Say it another way.");
        }

        Change(c => CardRules.WhyNotThank(c, thanks, DateTimeOffset.UtcNow), c => c with { Thanks = thanks, ThankedBy = ReactiveScope.UserId });
        _thanksDraft.Value = "";
        _isThanking.Value = false;
        await SaveCardAsync();
    }

    /// <summary>Takes back what the person the card is for wrote to everybody.</summary>
    private async Task DeleteThanksAsync()
    {
        _problem.Value = null;

        if (_place.Value != Place.Whom)
        {
            return;
        }

        Change(_ => null, c => c with { Thanks = "", ThankedBy = "" });
        _thanksDraft.Value = "";
        _isThanking.Value = false;
        await SaveCardAsync();
    }
}
