/// <summary>Runs the show: the plans, the comics, the vote and the points.</summary>
public partial class GoodPlanApp
{
    // A comic that isn't ready doesn't stop the evening
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan LongestPictureWait = TimeSpan.FromSeconds(15);

    // The picture and its sound come first, and the narrator a moment later. story.ts has the same numbers
    private const double BeforeWords = 0.55;
    private const double AfterWords = 0.6;
    private const double VerdictHold = 2.6;

    /// <summary>Takes the plan of the person who pressed, and starts their comic at once, so that it is ready when its turn comes.</summary>
    private async Task SendPlanAsync(string words)
    {
        var id = ReactiveScope.UserId;
        var client = ReactiveScope.ClientId;
        words = Rules.Clean(words, Rules.LongestPlan);

        if (Rules.WhyNotPlan(_game.Value, id, words) is { } reason)
        {
            throw new UserException(reason);
        }

        if (_busy.Value != null)
        {
            return;
        }

        _busy.Value = "plan";

        try
        {
            var me = _me.ValueFor(id)!;

            if (!await IsFriendlyAsync($"{me.Name}: {words}"))
            {
                throw new UserException("Keep your plan friendly. Try another one.");
            }

            var storyId = NewId();
            CancellationToken stop;
            Game game;

            lock (_gate)
            {
                if (Rules.WhyNotPlan(_game.Value, id, words) == null)
                {
                    Use(a => a.WhyNotComic(), a => a with { Comics = a.Comics + 1 });
                }

                stop = _run.Token;
                game = Change(g => Rules.Plan(g, storyId, id, me.Name, me.Hero(), words, DateTimeOffset.UtcNow));
            }

            if (game.Stories.FirstOrDefault(s => s.Id == storyId) is not { } story)
            {
                throw new UserException(Rules.WhyNotPlan(game, id, words) ?? "Your plan wasn't sent. Try again.");
            }

            _planDraft.SetFor(client, "");
            _problem.SetFor(client, null);

            // MakeAsync catches what goes wrong itself
            _ = Task.Run(() => MakeAsync(story, game.Situation, stop));

            if (!GoOnIfEveryoneIsIn())
            {
                Play(Sound.Pop);
                StartClock(game, stop);
            }
        }
        finally
        {
            _busy.SetFor(client, null);
        }
    }

    // The first plan starts the clock for everybody else
    private void StartClock(Game game, CancellationToken stop)
    {
        lock (_gate)
        {
            if (_game.Value.Ends != null || _game.Value.Phase != Phase.Plan)
            {
                return;
            }

            Change(g => g with { Ends = DateTimeOffset.UtcNow.AddSeconds(Rules.PlanSeconds) });
        }

        Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(Rules.PlanSeconds), stop);

            if (_game.Value.Round == game.Round)
            {
                StartTelling();
            }
        }, stop).ObserveInBackground();
    }

    private bool GoOnIfEveryoneIsIn()
    {
        // At a big screen the first phone would otherwise start without the friends who are still scanning the code
        var isJoining = _bigScreens.Count > 0 && Playing().Count < 2;

        if (_game.Value.Phase != Phase.Plan || isJoining || !Rules.IsEveryoneIn(_game.Value, Playing()))
        {
            return false;
        }

        StartTelling();
        return true;
    }

    private void StartTelling()
    {
        CancellationToken stop;

        lock (_gate)
        {
            if (_game.Value.Phase != Phase.Plan || _game.Value.Stories.Count == 0)
            {
                return;
            }

            // Set with the phase, so that the page never shows a comic of the round before
            _beat.Value = new Beat(_game.Value.Stories[0].Id, 0, _beat.Value.Number + 1);
            Change(g => g with { Phase = Phase.Tell, Ends = null });
            stop = _run.Token;
        }

        // RunAsync catches what goes wrong itself
        _ = Task.Run(() => RunAsync(stop));
    }

    private async Task RunAsync(CancellationToken stop)
    {
        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(15), "telling the comics of a round");

            for (var told = new HashSet<string>(); _game.Value.Stories.FirstOrDefault(s => !told.Contains(s.Id)) is { } story;)
            {
                told.Add(story.Id);
                await SkippableAsync(stop, part => TellAsync(story.Id, part));
            }

            if (Rules.CanVote(_game.Value, Playing()))
            {
                Change(stop, g => g with { Phase = Phase.Vote, Ends = DateTimeOffset.UtcNow.AddSeconds(Rules.VoteSeconds) });
                Play(Sound.Drumroll);
                await SkippableAsync(stop, WaitForVotesAsync);
            }

            Change(stop, Rules.Score);
            Play(Sound.Tada);
            await KeepAlbumAsync();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Somebody began another game
        }
        catch (Exception e)
        {
            Log.Instance.Error($"The round in room {app.SessionIdentity.Room} stopped: {e}");

            lock (_gate)
            {
                if (!stop.IsCancellationRequested)
                {
                    Change(Rules.Score);
                }
            }
        }
    }

    private async Task SkippableAsync(CancellationToken stop, Func<CancellationToken, Task> run)
    {
        using var part = CancellationTokenSource.CreateLinkedTokenSource(stop);

        lock (_gate)
        {
            _part = part;
        }

        try
        {
            await run(part.Token);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            // The host skipped this part
        }
    }

    private void Skip()
    {
        OnlyHost();
        SkipPart();
    }

    private void SkipPart()
    {
        lock (_gate)
        {
            if (_game.Value.Phase == Phase.Plan)
            {
                StartTelling();
            }
            else if (_game.Value.Phase is Phase.Tell or Phase.Vote)
            {
                try
                {
                    _part.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // It ended by itself at the same moment
                }
            }
        }
    }

    private async Task TellAsync(string id, CancellationToken stop)
    {
        Story? Now() => _game.Value.Stories.FirstOrDefault(s => s.Id == id);
        void Show(int step) => _beat.Value = new Beat(id, step, _beat.Value.Number + 1);

        // The narrator reads the plan while the comic is still written and drawn
        await UntilAsync(() => Now() is not { Plan.Seconds: 0 }, TimeSpan.FromSeconds(4), stop);
        Show(0);
        await Task.Delay(TimeSpan.FromSeconds(Math.Max(2, BeforeWords + (Now()?.Plan.Seconds ?? 0) + 0.3)), stop);

        if (!IsPanelReady(Now(), 0))
        {
            Play(Sound.Drumroll);
        }

        await UntilAsync(() => Now() is not { IsWritten: false }, LongestWait, stop);

        for (var i = 0; i < Rules.PanelsInStory && Now() is { IsWritten: true } story; i++)
        {
            var panel = i;
            await UntilAsync(() => Now() is not { } told || IsPanelReady(told, panel), LongestPictureWait, stop);
            Show(i + 1);
            await Task.Delay(TimeSpan.FromSeconds(BeforeWords + SecondsOf(Now()?.Panels[panel].Caption ?? story.Panels[panel].Caption) + AfterWords), stop);
        }

        if (Now() is { IsWritten: true } told)
        {
            Show(Rules.PanelsInStory + 1);
            await Task.Delay(TimeSpan.FromSeconds(BeforeWords + SecondsOf(told.Reason) + VerdictHold), stop);
        }
    }

    private static bool IsPanelReady(Story? story, int panel) => story is { IsWritten: true } && story.Panels[panel] is { IsDrawn: true, Caption.Seconds: > 0 };

    // A line without a voice stays long enough to be read
    private static double SecondsOf(Line line) => line.Seconds > 0 ? line.Seconds : 1.2 + (line.Text.Length * 0.055);

    /// <summary>Returns when it is so, or when the time is up.</summary>
    private static async Task UntilAsync(Func<bool> isSo, TimeSpan longest, CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();

        while (!isSo() && clock.Elapsed < longest)
        {
            await Task.Delay(80, stop);
        }
    }

    private async Task WaitForVotesAsync(CancellationToken stop)
    {
        while (DateTimeOffset.UtcNow < _game.Value.Ends && !Rules.HasEveryoneVoted(_game.Value, Playing()))
        {
            await Task.Delay(150, stop);
        }

        // Long enough to see one's own vote land
        await Task.Delay(700, stop);
    }

    private void Vote(string storyId)
    {
        var id = ReactiveScope.UserId;

        if (Rules.WhyNotVote(_game.Value, id, storyId) is { } reason)
        {
            throw new UserException(reason);
        }

        Change(g => Rules.Vote(g, id, storyId));
    }

    private void Next()
    {
        OnlyHost();
        CancellationToken stop;
        Game game;

        lock (_gate)
        {
            if (_game.Value.Phase != Phase.Score)
            {
                return;
            }

            game = Change(g => Rules.Next(g, Fresh(g)));
            stop = _run.Token;
        }

        if (game.Phase == Phase.Final)
        {
            Play(Sound.Tada);
            return;
        }

        Play(Sound.Whoosh);
        _ = Task.Run(() => ReadAloudAsync(game, stop));
    }

    private void Again()
    {
        OnlyHost();
        CancellationToken stop;

        lock (_gate)
        {
            if (_game.Value.Phase != Phase.Final)
            {
                return;
            }

            stop = StartGame(g => Rules.Again(g, Fresh(g)));
        }

        var game = _game.Value;
        Play(Sound.Whoosh);
        _ = Task.Run(() => ReadAloudAsync(game, stop));
    }

    /// <summary>Ends the game that is on and begins another one, with an album of its own.</summary>
    private CancellationToken StartGame(Func<Game, Game> start)
    {
        lock (_gate)
        {
            _run.Cancel();
            _run = new CancellationTokenSource();
            StartAlbum();
            Change(start);
            return _run.Token;
        }
    }

    private void Swap()
    {
        OnlyHost();
        Change(g => Rules.Swap(g, Fresh(g)));
    }

    private void Speak(string language)
    {
        OnlyHost();
        _language.Value = Languages.Find(language).Code;
        Change(g => g.Phase == Phase.Plan ? g with { Situation = _situations.Translate(g.Situation, language) } : g);
    }

    private Situation Fresh(Game game) => _situations.Pick(game.Played, _language.Value, Random.Shared);

    /// <summary>Takes a comic out of the game and the album, with its pictures.</summary>
    private async Task RemoveAsync(string storyId)
    {
        Game game;

        lock (_gate)
        {
            if (!CanRemove(_game.Value.Album.Concat(_game.Value.Stories).FirstOrDefault(s => s.Id == storyId)))
            {
                throw new UserException("Only the host and the one who made the plan can do that.");
            }

            // The pictures that are not drawn yet are not paid for
            _workshop.Stop(storyId);
            game = Change(g => Rules.Remove(g, storyId));

            if (game.Phase == Phase.Tell && _beat.Value.StoryId == storyId)
            {
                SkipPart();
            }
        }

        await _gallery.DropAsync(_albumId.Value, storyId);

        if (game.Phase is Phase.Score or Phase.Final)
        {
            await KeepAlbumAsync();
        }
    }

    private bool CanRemove(Story? story) => IsHost || story?.Who == ReactiveScope.UserId;

    private async Task RemoveWaitingAsync(Situation situation)
    {
        OnlyHost();
        Change(g => g with { Waiting = [.. g.Waiting.Where(s => s.Id != situation.Id)] });
        await _gallery.DiscardAsync(situation.Path);
    }
}
