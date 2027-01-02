return await App.Run(args); // Keep this first line when editing the file: without it the build fails with CS5001. Put usings in GlobalUsings.cs

// One instance per card (?card=). Without a card, one instance shows the first page to everybody
public record SessionIdentity(string? Card);

/// <param name="Key">The secret half of a link. It says whether the link is for making the card, for signing it or for opening it.</param>
public record ClientParameters(string? Key = null);

[App]
[PersonalData("signed_card", "user_id")]
[PersonalData("signed_signature", "user_id")]
[PersonalData("signed_use", "user_id")]
public partial class SignedApp(IApp<SessionIdentity, ClientParameters> app)
{
    private const string Letters = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>What a link lets somebody do.</summary>
    private enum Place
    {
        /// <summary>The page hasn't found out yet.</summary>
        Unknown,

        /// <summary>The first page, which belongs to no card.</summary>
        Front,

        /// <summary>The card doesn't exist, or the link is wrong.</summary>
        Nowhere,
        Maker,
        Signer,

        /// <summary>The person whom the card is for.</summary>
        Whom,
    }

    private UI UI { get; } = new(app, new IkonTheme
    {
        Mode = ThemeMode.Fixed,
        ["background"] = "#B9A7EA",
        ["foreground"] = "#2B1B66",
        ["card"] = "#FFFDF9",
        ["card-foreground"] = "#2B1B66",
        ["popover"] = "#FFFDF9",
        ["popover-foreground"] = "#2B1B66",
        ["muted"] = "#F0EAFD",
        ["muted-foreground"] = "#5E5192",
        ["border"] = "#DCD1F6",
        ["input"] = "#DCD1F6",
        ["ring"] = "#2B1B66",
        ["primary"] = "#2B1B66",
        ["primary-foreground"] = "#FFFFFF",
        ["destructive"] = "#B3261E",
        ["font-sans"] = "Onest",
        ["font-body"] = "Onest",
        ["font-heading"] = "Gabarito",
        ["text-primary"] = "#2B1B66",
        ["text-secondary"] = "#2B1B66",
        ["text-tertiary"] = "#5E5192",
        ["text-quaternary"] = "#5E5192",
    });

    // The card as it is now. It is changed under the lock, and the reactive values follow it
    private readonly Lock _gate = new();
    private Card? _card;
    private Keys _keys = new("", "", "");

    // What the pages are drawn from. Whom the card is for must not see any of it early, so none of it goes to the browsers by itself
    [ServerOnly]
    private readonly Reactive<Card?> _shown = new(null);

    [ServerOnly]
    private readonly Reactive<Phase> _phase = new(Phase.Signing);

    [ServerOnly]
    private readonly Reactive<IReadOnlyList<Signer>> _signers = new([]);

    [ServerOnly]
    private readonly ClientReactive<Place> _place = new(Place.Unknown);

    /// <summary>The signature that somebody writes on, or nothing.</summary>
    [ServerOnly]
    private readonly ClientReactive<string> _me = new("");

    private readonly ClientReactive<string?> _problem = new(null);

    // The clock that every browser opens the card by
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>A person on the card, as the maker sees them in a list.</summary>
    private sealed record Signer(string Id, string UserId, string Name, bool IsBare);

    private double Now => _clock.Elapsed.TotalMilliseconds;

    private string? CardId => app.SessionIdentity.Card is { Length: > 0 and <= 40 } id ? id : null;

    public async Task Main()
    {
        UI.ActionFailedAsync += async args =>
        {
            if (args.Exception is UserException refused)
            {
                _problem.Value = refused.Message;
                return;
            }

            Log.Instance.Error($"A press failed on card {CardId}: {args.Exception}");
            _problem.Value = "That didn't work. Try again.";
        };

        app.OnStarting(OpenAsync);
        app.OnClientJoined(async (context, parameters) => await ArriveAsync(context.ClientSessionId, context.UserId, parameters.Key));
        app.OnClientLeft(async context => Leave(context.ClientSessionId));
        app.OnMessage<SignedClock>(async (clock, client) => await app.SendMessageAsync(new SignedClock { Sent = clock.Sent, Now = Now }, client));
        app.OnMessage<SignedHello>(async (_, client) => SendAllAsync(client).ObserveInBackground());
        app.OnMessage<SignedInk>(async (ink, client) => TakeInk(ink, client));
        app.OnMessage<SignedSheet>(async (sheet, client) => TakeSheet(sheet, client));
        app.OnMessage<SignedPhoto>(async (photo, client) => TakePhotoAsync(photo.Data, client).ObserveInBackground());

        UI.Root([Page.Default], content: Render);
    }

    private async Task OpenAsync()
    {
        await CreateTablesAsync();
        SomebodyForgotten.Subscribe(HearForgotten, onMissed: () => ForgetMissedAsync().ObserveInBackground());

        if (CardId is { } id && await LoadAsync(id) is { } found)
        {
            (_card, _keys) = found;
            Show();
            WaitForGiving();
        }
    }

    private async Task ArriveAsync(int client, string userId, string? key)
    {
        if (CardId == null)
        {
            _place.SetFor(client, Place.Front);
            await LoadShelfAsync(client, userId);
            return;
        }

        var place = _card == null || key is not { Length: > 0 } ? Place.Nowhere : key == _keys.Make ? Place.Maker : key == _keys.Sign ? Place.Signer : key == _keys.Gift ? Place.Whom : Place.Nowhere;

        // Somebody who comes back goes on with the signature they began
        if (place is Place.Maker or Place.Signer && _card?.Signatures.LastOrDefault(s => s.UserId == userId) is { } mine)
        {
            _me.SetFor(client, mine.Id);
        }

        _places[client] = place;
        _place.SetFor(client, place);
        await SendAllAsync(client);
        _presence.Ask(SendHereAsync);
    }

    /// <summary>Changes the card, unless something speaks against it.</summary>
    /// <param name="whyNot">Says why it can't be changed, or null.</param>
    /// <param name="isShown">Draws the pages anew. Otherwise the caller does it with <see cref="Show"/>.</param>
    /// <exception cref="UserException">It can't be changed, with the reason.</exception>
    private Card Change(Func<Card, string?> whyNot, Func<Card, Card> change, bool isShown = true)
    {
        Card card;

        lock (_gate)
        {
            card = _card ?? throw new UserException("This card isn't here any more.");

            if (whyNot(card) is { } reason)
            {
                throw new UserException(reason);
            }

            _card = card = change(card);
        }

        if (isShown)
        {
            Show();
        }

        return card;
    }

    /// <summary>Changes one signature. Nothing happens when it was taken off the card meanwhile.</summary>
    private Card Change(string signature, Func<Signature, Signature> change) =>
        Change(c => CardRules.WhyNotChange(c, DateTimeOffset.UtcNow), c => CardRules.Settled(c with { Signatures = [.. c.Signatures.Select(s => s.Id == signature ? change(s) : s)] }, DateTimeOffset.UtcNow));

    /// <summary>Draws the pages from the card as it is now.</summary>
    private void Show()
    {
        var card = _card;
        _shown.Value = card == null ? null : card with { Signatures = [] };
        _phase.Value = card?.PhaseAt(DateTimeOffset.UtcNow) ?? Phase.Signing;
        var signers = card?.Signatures.Select(s => new Signer(s.Id, s.UserId, s.Name, s.IsBare)).ToList() ?? [];

        if (!signers.SequenceEqual(_signers.Value))
        {
            _signers.Value = signers;
        }
    }

    private static string NewId(int length = 10) => RandomNumberGenerator.GetString(Letters, length);
}
