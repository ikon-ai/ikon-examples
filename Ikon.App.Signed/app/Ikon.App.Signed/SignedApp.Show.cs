// Sends the card to the browsers that may see it
public partial class SignedApp
{
    /// <summary>From the cue until the song begins: the envelope turns over and opens. The browser has the same number (SONG_AFTER).</summary>
    private const double UnwrapMs = 5400;

    /// <summary>How far ahead the cue is sent, so that it has reached everybody when the moment comes.</summary>
    private const double CueAheadMs = 900;

    private readonly ConcurrentDictionary<int, Place> _places = new();

    private readonly Soon _layout = new(TimeSpan.FromMilliseconds(250));
    private readonly Soon _presence = new(TimeSpan.FromMilliseconds(400));
    private double? _openedAt;

    /// <summary>How many people wait to see the card opened.</summary>
    [ServerOnly]
    private readonly Reactive<int> _here = new(0);

    /// <summary>Does something a moment later, and only once however often it is asked meanwhile.</summary>
    private sealed class Soon(TimeSpan wait)
    {
        private int _isDue;

        public void Ask(Func<Task> work)
        {
            if (Interlocked.Exchange(ref _isDue, 1) == 1)
            {
                return;
            }

            Task.Run(async () =>
            {
                await Task.Delay(wait);
                Interlocked.Exchange(ref _isDue, 0);
                await work();
            }).ObserveInBackground();
        }
    }

    private void Leave(int client)
    {
        _places.TryRemove(client, out _);
        _presence.Ask(SendHereAsync);
    }

    /// <summary>
    /// Whether somebody may see what is on the card. The person it is for sees nothing before it is given, and somebody with the link for signing
    /// says their name first.
    /// </summary>
    private bool MaySee(int client) => _places.GetValueOrDefault(client) switch
    {
        Place.Maker => true,
        Place.Signer => _phase.Value == Phase.Opened || _me.ValueFor(client).Length > 0,
        Place.Whom => _phase.Value != Phase.Signing,
        _ => false,
    };

    /// <summary>Everybody who is here and may see the card.</summary>
    private IReadOnlyList<int> Readers(string? exceptWriterOf = null) => [.. _places.Keys.Where(c => MaySee(c) && (exceptWriterOf == null || _me.ValueFor(c) != exceptWriterOf || !_isAtDesk.ValueFor(c)))];

    private async Task SendAllAsync(int client)
    {
        if (_card is not { Front: not null } card || !MaySee(client))
        {
            return;
        }

        await SendFrontAsync([client]);
        await Task.WhenAll(card.Signatures.Select(s => SendSheetAsync(s.Id, only: client)));

        foreach (var s in card.Signatures.Where(s => s.Ink.Length > 0))
        {
            await app.SendMessageAsync(new SignedInk { Id = s.Id, From = 0, Data = s.Ink }, client);
        }

        await app.SendMessageAsync(SpotsOf(card), client);
        await SendSongAsync([client]);

        // Somebody who comes while the card is being opened joins in the middle
        if (_openedAt is { } at && Now < at + UnwrapMs + ((card.Song?.Seconds ?? 0) * 1000))
        {
            await app.SendMessageAsync(new SignedCue { StartsAt = at }, client);
        }

        _presence.Ask(SendHereAsync);
    }

    private async Task SendFrontAsync(IReadOnlyList<int> clients)
    {
        if (_card?.Front is { } front && clients.Count > 0)
        {
            var art = front.Art.Length == 0 ? "" : await app.Files.Private.GetUrlAsync(FileOf(front.Art));
            await app.SendMessageAsync(new SignedFront { Title = front.Title, Name = front.Name, Paper = front.Paper, Inside = front.Inside, Foil = front.Foil, Lettering = front.Type, Art = art }, clients);
        }
    }

    private async Task SendSheetAsync(string id, int? except = null, int? only = null)
    {
        if (_card?.Find(id) is not { } s)
        {
            return;
        }

        IReadOnlyList<int> clients = only is { } one ? [one] : [.. Readers().Where(c => c != except)];

        if (clients.Count > 0)
        {
            await app.SendMessageAsync(new SignedSheet
            {
                Id = s.Id,
                Name = s.Name,
                Words = s.Words,
                Hand = s.Hand,
                Color = s.Color,
                Height = s.Height,
                Stickers = [.. s.Stickers.SelectMany(t => new[] { t.Kind, (int)Math.Round(t.X), (int)Math.Round(t.Y), (int)Math.Round(t.Size), (int)Math.Round(t.Turn * 100) })],
                Photo = s.Photo.Length == 0 ? "" : await app.Files.Private.GetUrlAsync(FileOf(s.Photo)),
            }, clients);
        }
    }

    private static SignedSpots SpotsOf(Card card)
    {
        var spots = Layout.Arrange([.. Layout.Order(card).Select(s => (s.Id, s.Height))]);
        return new SignedSpots { Ids = [.. spots.Select(s => s.Id)], Pages = [.. spots.Select(s => s.Page)], Places = [.. spots.SelectMany(s => new[] { s.X, s.Y, s.Width, s.Turn })] };
    }

    private async Task SendSpotsAsync()
    {
        if (_card is { } card && Readers() is { Count: > 0 } readers)
        {
            await app.SendMessageAsync(SpotsOf(card), readers);
        }
    }

    private async Task SendHereAsync()
    {
        _here.Value = _places.Values.Count(p => p is Place.Maker or Place.Signer);

        if (Readers() is { Count: > 0 } readers)
        {
            await app.SendMessageAsync(new SignedHere { Ids = [.. readers.Where(c => _isAtDesk.ValueFor(c)).Select(c => _me.ValueFor(c)).Where(id => id.Length > 0).Distinct()] }, readers);
        }
    }

    private async Task SendSongAsync(IReadOnlyList<int> clients)
    {
        if (_card?.Song is not { } song || clients.Count == 0)
        {
            return;
        }

        var words = song.Lines.SelectMany((line, i) => line.Words.Select(w => (Line: i, Word: w))).ToList();
        await app.SendMessageAsync(new SignedSong
        {
            Url = await app.Files.Private.GetUrlAsync(FileOf(song.File)),
            Seconds = song.Seconds,
            Words = [.. words.Select(w => w.Word.Text)],
            Times = [.. words.SelectMany(w => new[] { w.Word.Start, w.Word.End })],
            Lines = [.. words.Select(w => w.Line)],
            From = [.. song.Lines.Select(l => string.Join(',', l.From))],
        }, clients);
    }

    /// <summary>Opens the card for everybody who is here, at the same moment.</summary>
    private async Task UnwrapAsync()
    {
        var card = _card ?? throw new UserException("This card isn't here any more.");

        if (CardRules.WhyNotOpen(card, DateTimeOffset.UtcNow) is { } reason)
        {
            throw new UserException(reason);
        }

        // Decided first, so that a card that is taken back at this moment sends no cue, and a second press no second one
        var ready = Readers();
        Change(c => CardRules.WhyNotOpen(c, DateTimeOffset.UtcNow), c => c with { OpenedAt = DateTimeOffset.UtcNow }, isShown: false);
        _openedAt = Now + CueAheadMs;

        try
        {
            // Before the pages change, so that nobody sees the card without its envelope
            await app.SendMessageAsync(new SignedCue { StartsAt = _openedAt.Value }, ready);
        }
        finally
        {
            Show();
        }

        // Those who only waited with the link for signing get the card now, with the cue
        await Task.WhenAll(Readers().Except(ready).Select(SendAllAsync));
        await SaveCardAsync();
    }
}
