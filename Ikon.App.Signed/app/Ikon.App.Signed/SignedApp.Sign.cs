public partial class SignedApp
{
    private const string PhotoPrefix = "photo-";

    /// <summary>The ink is checked when the pen has rested for this long.</summary>
    private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(650);

    /// <summary>While somebody goes on drawing, the ink is checked at least this often.</summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(2.5);

    // At most this many drawings are checked at once
    private readonly SemaphoreSlim _readers = new(48);
    private readonly ConcurrentDictionary<string, Desk> _desks = new();
    private readonly ConcurrentDictionary<int, bool> _joining = new();
    private readonly ClientReactive<string> _nameDraft = new("");
    private readonly ClientReactive<bool> _isSameName = new(false);
    private readonly ClientReactive<string> _wordsDraft = new("");
    private readonly ClientReactive<bool> _isWriting = new(false);

    /// <summary>Somebody is writing on their signature, and not only looking at the card.</summary>
    private readonly ClientReactive<bool> _isAtDesk = new(false);

    private readonly ClientReactive<bool> _isChecking = new(false);

    /// <summary>What was taken from each person's checks of the day, for this card.</summary>
    private readonly Allowance _checks = new(ChecksAtOnce);

    /// <summary>The work on what somebody is drawing now.</summary>
    private sealed class Desk(IReadOnlyList<Stroke> drawn)
    {
        public Drawing Drawing { get; } = new(drawn);

        /// <summary>Held while the others are sent what changed, so that they get it in the order it happened.</summary>
        public SemaphoreSlim Showing { get; } = new(1, 1);
        public Lock Gate { get; } = new();

        /// <summary>The check that is waiting or running for this drawing.</summary>
        public Task Watch { get; set; } = Task.CompletedTask;
        public bool IsChanged { get; set; }
        public Stopwatch SinceLast { get; } = Stopwatch.StartNew();
        public Stopwatch SinceFirst { get; } = Stopwatch.StartNew();

        /// <summary>Counts what was sent, so that an answer about words or a photo that were replaced meanwhile isn't used.</summary>
        public int WordsTurn;
        public int PhotoTurn;
    }

    /// <summary>Gives somebody a place on the card.</summary>
    private async Task BeginAsync(string name, bool isAnother)
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        name = CardRules.Clean(name, CardRules.LongestName);

        if (_card is { } card && !isAnother && CardRules.IsWhomItIsFor(card, name))
        {
            _isSameName.Value = true;
            return;
        }

        if (!_joining.TryAdd(client, true))
        {
            return;
        }

        try
        {
            if (_card is { } now && CardRules.WhyNotSign(now, name, userId, isAnother, DateTimeOffset.UtcNow) is { } reason)
            {
                throw new UserException(reason);
            }

            await UseCheckAsync(userId);

            if (!await Guard.IsGoodTextAsync(name))
            {
                throw new UserException("That name can't be on the card. Try another.");
            }

            // Whoever left meanwhile doesn't leave an empty name on the card
            if (_places.ContainsKey(client))
            {
                await JoinAsync(name, isAnother, client, userId);
            }
        }
        finally
        {
            _joining.TryRemove(client, out _);
        }
    }

    private async Task JoinAsync(string name, bool isAnother, int client, string userId)
    {
        _problem.Value = null;
        var id = NewId();
        Change(c => CardRules.WhyNotSign(c, name, userId, isAnother, DateTimeOffset.UtcNow), c => c with { Signatures = [.. c.Signatures, new Signature(id, userId, name, c.Signatures.Select(s => s.Number).DefaultIfEmpty(0).Max() + 1) { Color = RandomNumberGenerator.GetInt32(CardRules.Colors - 1), Hand = RandomNumberGenerator.GetInt32(CardRules.Hands) }] });

        try
        {
            await AddSignatureAsync(id);
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Signature {id} of card {CardId} was not added: {e.Message}");

            // Nobody could go on with a signature that isn't in the database. Saving it deletes the row, in case it got there after all
            Change(_ => null, c => CardRules.Without(c, id, DateTimeOffset.UtcNow));
            await SaveSignatureAsync(id);
            throw new UserException("Your name couldn't be saved. Try again.");
        }

        _me.SetFor(client, id);
        _isSameName.SetFor(client, false);
        _wordsDraft.SetFor(client, "");
        _isAtDesk.SetFor(client, true);
        _isWriting.SetFor(client, true);
        await SendAllAsync(client);
        await SendSheetAsync(id, except: client);
        _layout.Ask(SendSpotsAsync);
    }

    /// <returns>The signature that a client writes on, when it still may.</returns>
    private Signature? MineOf(int client) =>
        _places.GetValueOrDefault(client) is Place.Maker or Place.Signer && _card is { } card && CardRules.WhyNotChange(card, DateTimeOffset.UtcNow) == null ? card.Find(_me.ValueFor(client)) : null;

    /// <summary>Whether a signature is still there to be written on.</summary>
    private bool IsChanging(string id) => _card is { } card && CardRules.WhyNotChangeSignature(card, id, DateTimeOffset.UtcNow) == null;

    /// <exception cref="UserException">The signature or the person has had enough checks, with the reason.</exception>
    private async Task CountCheckAsync(Signature mine)
    {
        var id = mine.Id;
        Change(c => c.Find(id) is { } s ? CardRules.WhyNotCheck(s) : null, c => c with { Signatures = [.. c.Signatures.Select(s => s.Id == id ? s with { Checks = s.Checks + 1 } : s)] });
        await UseCheckAsync(mine.UserId);
    }

    private Desk DeskOf(Signature mine) => _desks.GetOrAdd(mine.Id, _ => new Desk(Ink.Read(mine.Ink) ?? []));

    private void TakeInk(SignedInk ink, int client)
    {
        // Only one page of a person draws at a time (see GoToDeskAsync), because lines are counted from the first
        if (!_isAtDesk.ValueFor(client) || MineOf(client) is not { } mine || Ink.Read(ink.Data) is not { } strokes)
        {
            return;
        }

        var desk = DeskOf(mine);
        var taken = desk.Drawing.Take(ink.From, strokes);

        if (taken is Taken.Unknown or Taken.Full)
        {
            if (taken == Taken.Full)
            {
                _problem.SetFor(client, "There is no room for more lines on this signature.");
            }

            // The page has lines that nobody will see, so it gets those that are here
            app.SendMessageAsync(new SignedInk { Id = mine.Id, From = 0, Data = Ink.Write(desk.Drawing.Lines) }, client).AsTask().ObserveInBackground();
            return;
        }

        lock (desk.Gate)
        {
            if (!desk.IsChanged)
            {
                desk.SinceFirst.Restart();
            }

            desk.IsChanged = true;
            desk.SinceLast.Restart();

            if (desk.Watch.IsCompleted)
            {
                desk.Watch = Task.Run(() => WatchAsync(desk, mine, client));
            }
        }

        if (taken == Taken.Back)
        {
            KeepInkAsync(desk, mine.Id, [], read: null).ObserveInBackground();
        }
    }

    /// <summary>Checks what somebody draws, and shows it to the others, until there is nothing new.</summary>
    private async Task WatchAsync(Desk desk, Signature mine, int client)
    {
        _isChecking.SetFor(client, true);

        for (var failures = 0; ;)
        {
            while (desk.SinceLast.Elapsed < Rest && desk.SinceFirst.Elapsed < LongestWait)
            {
                await Task.Delay(100);
            }

            lock (desk.Gate)
            {
                // Nobody waits for the check when the signature was taken off, or the card given
                if (!desk.IsChanged || !IsChanging(mine.Id))
                {
                    // Set under the lock, so that the next line of the pen begins a new watch
                    desk.Watch = Task.CompletedTask;
                    break;
                }

                desk.IsChanged = false;
                desk.SinceFirst.Restart();
            }

            var drawn = desk.Drawing.Lines;

            try
            {
                var reading = new Guard.Reading { Fine = true };

                if (drawn.Count > 0)
                {
                    await CountCheckAsync(mine);
                    reading = await ReadInkAsync(drawn);
                }

                if (reading.Fine)
                {
                    await KeepInkAsync(desk, mine.Id, drawn, reading.Text);
                }
                else
                {
                    await RefuseInkAsync(desk, mine.Id, client, "That drawing can't be on the card, so nobody saw it. Try something else.");
                }

                failures = 0;
            }
            catch (UserException e) when (e is not Guard.NotCheckedException)
            {
                // There are no checks left, or nothing on the card changes any more. Trying again would end the same way
                await RefuseInkAsync(desk, mine.Id, client, e.Message);
            }
            catch (Exception e)
            {
                failures++;
                Log.Instance.Warning($"The ink of signature {mine.Id} on card {CardId} was not checked, try {failures}: {e.Message}");
                _problem.SetFor(client, "Your drawing couldn't be checked yet, so the others don't see it.");

                lock (desk.Gate)
                {
                    desk.IsChanged = true;

                    if (failures == 4)
                    {
                        // The next line of the pen tries again
                        desk.Watch = Task.CompletedTask;
                        break;
                    }
                }

                await Task.Delay(TimeSpan.FromSeconds(3 * failures));
            }
        }

        _isChecking.SetFor(client, false);
    }

    /// <summary>Takes the lines that nobody will see from the writer's own paper too, and says why.</summary>
    private async Task RefuseInkAsync(Desk desk, string id, int client, string why)
    {
        await app.SendMessageAsync(new SignedInk { Id = id, From = desk.Drawing.Refuse(), Data = [] }, client);
        _problem.SetFor(client, why);
    }

    private async Task<Guard.Reading> ReadInkAsync(IReadOnlyList<Stroke> drawn)
    {
        await _readers.WaitAsync();

        try
        {
            return await Guard.ReadInkAsync(Ink.ToPicture(drawn));
        }
        finally
        {
            _readers.Release();
        }
    }

    /// <summary>Shows the checked lines of a drawing to the others, and saves them.</summary>
    /// <param name="judged">The lines that were just found fine. Empty after lines were only taken back.</param>
    /// <param name="read">What they say, or null when nobody has read them anew.</param>
    private async Task KeepInkAsync(Desk desk, string id, IReadOnlyList<Stroke> judged, string? read)
    {
        await desk.Showing.WaitAsync();

        try
        {
            if (!IsChanging(id))
            {
                return;
            }

            var song = _card?.Song;
            var ink = desk.Drawing.Keep(judged, ink => Change(id, s => CardRules.Draw(s, ink, read)));
            await app.SendMessageAsync(new SignedInk { Id = id, From = ink.From, Data = ink.Added, IsLive = true }, Readers(exceptWriterOf: id));
            await ForgetSongAsync(song);
        }
        finally
        {
            desk.Showing.Release();
        }

        // The next lines don't wait for the database
        SaveSignatureAsync(id).ObserveInBackground();
    }

    /// <summary>Clears up after a change that may have taken the song off the card, because it sang words that aren't there any more.</summary>
    /// <param name="before">The song before the change.</param>
    private async Task ForgetSongAsync(Song? before)
    {
        if (before == null || _card is not { Song: null })
        {
            return;
        }

        await SaveCardAsync();
        await ForgetFileAsync(before.File);
        await app.SendMessageAsync(new SignedSong(), Readers());

        // On a card that was given, a line on the page says it to everybody
        foreach (var maker in _places.Where(p => p.Value == Place.Maker && _card is { IsSongTaken: false }))
        {
            _problem.SetFor(maker.Key, "Words in the song were changed or taken off, so the song was deleted. You can make it again.");
        }
    }

    /// <summary>Takes the stickers, the hand, the color and the height. They come from fixed sets, so there is nothing to check.</summary>
    private void TakeSheet(SignedSheet sheet, int client)
    {
        if (MineOf(client) is not { } mine)
        {
            return;
        }

        var stickers = CardRules.Tidy(sheet.Stickers.Chunk(5).Where(s => s.Length == 5).Select(s => new Sticker(s[0], s[1], s[2], s[3], s[4] / 100.0)));
        Change(mine.Id, s => s with
        {
            Hand = Math.Clamp(sheet.Hand, 0, CardRules.Hands - 1),
            Color = Math.Clamp(sheet.Color, 0, CardRules.Colors - 1),
            Height = CardRules.Within(sheet.Height, CardRules.LowestPiece, CardRules.HighestPiece),
            Stickers = stickers,
        });
        _layout.Ask(SendSpotsAsync);
        Task.Run(async () =>
        {
            await SendSheetAsync(mine.Id, except: client);
            await SaveSignatureAsync(mine.Id);
        }).ObserveInBackground();
    }

    private async Task TakePhotoAsync(byte[] jpeg, int client)
    {
        if (MineOf(client) is not { } mine)
        {
            return;
        }

        _isChecking.SetFor(client, true);
        var desk = DeskOf(mine);
        var turn = Interlocked.Increment(ref desk.PhotoTurn);
        var name = "";

        try
        {
            if (jpeg.Length > 0)
            {
                if (CardRules.WhyNotPhoto(jpeg.Length) is { } reason)
                {
                    throw new UserException(reason);
                }

                await CountCheckAsync(mine);

                // Written anew, so that nothing but the picture is kept, whatever the browser sent
                var clean = ImageUtils.EncodeJpeg(jpeg, 900, 84).Bytes;

                if (!await Guard.IsGoodPhotoAsync(clean))
                {
                    throw new UserException("That photo can't be on the card. Choose another.");
                }

                name = $"{PhotoPrefix}{NewId()}.jpg";
                await app.Files.Private.WriteBytesAsync(FileOf(name), clean, MimeTypes.ImageJpeg);
            }

            // Another photo was chosen while this one was looked at
            if (desk.PhotoTurn != turn)
            {
                await ForgetFileAsync(name);
                return;
            }

            var old = _card?.Find(mine.Id)?.Photo ?? "";
            Change(c => CardRules.WhyNotChangeSignature(c, mine.Id, DateTimeOffset.UtcNow), c => c with { Signatures = [.. c.Signatures.Select(s => s.Id == mine.Id ? s with { Photo = name } : s)] });
            await SaveSignatureAsync(mine.Id);
            await ForgetFileAsync(old);
            await SendSheetAsync(mine.Id);
        }
        catch (Exception e)
        {
            if (_card?.Find(mine.Id)?.Photo != name)
            {
                await ForgetFileAsync(name);
            }

            if (e is not UserException)
            {
                Log.Instance.Error($"A photo for signature {mine.Id} on card {CardId} was not taken: {e}");
            }

            _problem.SetFor(client, e is UserException ? e.Message : "That photo couldn't be read. Choose another.");
            await SendSheetAsync(mine.Id, only: client);
        }
        finally
        {
            _isChecking.SetFor(client, false);
        }
    }

    /// <summary>Puts typed or spoken words on the card.</summary>
    private async Task WriteWordsAsync(string words)
    {
        _problem.Value = null;
        var client = ReactiveScope.ClientId;
        words = CardRules.Clean(words, CardRules.LongestWords);

        if (MineOf(client) is not { } mine)
        {
            return;
        }

        // What was said is shown as text, so that it can be corrected when it was refused
        _wordsDraft.Value = words;
        var desk = DeskOf(mine);
        var turn = Interlocked.Increment(ref desk.WordsTurn);

        if (words.Length > 0)
        {
            await CountCheckAsync(mine);

            if (!await Guard.IsGoodTextAsync(words))
            {
                throw new UserException("That can't be on the card. Say it another way.");
            }
        }

        // Other words were sent while these were checked
        if (desk.WordsTurn != turn)
        {
            return;
        }

        var song = _card?.Song;
        Change(mine.Id, s => CardRules.Write(s, words) with { Height = Math.Max(s.Height, Layout.HeightFor(words)) });
        _isWriting.SetFor(client, false);
        _layout.Ask(SendSpotsAsync);
        await SendSheetAsync(mine.Id);
        await SaveSignatureAsync(mine.Id);
        await ForgetSongAsync(song);
    }

    /// <summary>Waits until the last line of the pen has been checked.</summary>
    private async Task FinishAsync()
    {
        var client = ReactiveScope.ClientId;
        _isWriting.Value = false;

        if (_desks.TryGetValue(_me.Value, out var desk))
        {
            await Task.WhenAny(desk.Watch, Task.Delay(TimeSpan.FromSeconds(12)));
        }

        if (MineOf(client) is { IsBare: true })
        {
            throw new UserException("Write or draw something first.");
        }

        _isAtDesk.SetFor(client, false);
        _presence.Ask(SendHereAsync);
    }

    /// <summary>Goes on as somebody else who signed on this device.</summary>
    private async Task ChangeSignerAsync(string id)
    {
        var client = ReactiveScope.ClientId;

        if (_card?.Find(id)?.UserId != ReactiveScope.UserId)
        {
            return;
        }

        _isSameName.SetFor(client, false);
        _me.SetFor(client, id);
        await SendAllAsync(client);
    }

    /// <summary>Takes a signature off the card: the signer their own, or the maker anybody's.</summary>
    private async Task RemoveAsync(string id)
    {
        var (mine, isMaker) = (_me.Value, _place.Value == Place.Maker);
        await TakeOffAsync(id, c => CardRules.WhyNotTakeOff(c, id, mine, isMaker, DateTimeOffset.UtcNow));
    }

    private async Task TakeOffAsync(string id, Func<Card, string?> why)
    {
        var now = DateTimeOffset.UtcNow;
        var (photo, song) = (_card?.Find(id)?.Photo ?? "", _card?.Song);
        Change(why, c => CardRules.Without(c, id, now));
        _desks.TryRemove(id, out _);
        await ForgetFileAsync(photo);
        await app.SendMessageAsync(new SignedGone { Id = id }, Readers());

        await ForgetSongAsync(song);

        foreach (var client in _places.Keys.Where(c => _me.ValueFor(c) == id))
        {
            _me.SetFor(client, "");
            _isAtDesk.SetFor(client, false);
        }

        _layout.Ask(SendSpotsAsync);
        await SaveSignatureAsync(id);
    }
}
