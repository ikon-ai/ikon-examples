/// <summary>The cheat writer: a language model that turns any wish into code for the running game.</summary>
public partial class CheatcodeApp
{
    private const int LongestWish = 400;
    private const int MostTries = 3;

    [Description("A cheat for the game")]
    public sealed class WrittenCheat
    {
        [Description("What the cheat's button says, in the player's language: one to three words, at most 18 characters")]
        public string Name { get; set; } = "";

        [Description("The body of the function that gets g, in plain JavaScript")]
        public string Code { get; set; } = "";

        [Description("Only when the wish changes a cheat that is there already, such as \"bigger\" or \"two of them\": that cheat's id, and Code is then the whole new version. Otherwise empty")]
        public string Replaces { get; set; } = "";
    }

    private void Wish(string words)
    {
        var (client, begun) = (ReactiveScope.ClientId, _keeper.Now);
        words = words.Trim();

        if (words.Length == 0 || _busy.Value)
        {
            return;
        }

        _busy.Value = true;
        _problem.Value = null;
        _note.Value = null;

        // WriteAsync catches what goes wrong itself
        _ = Task.Run(() => WriteAsync(client, begun, words.Length > LongestWish ? words[..LongestWish] : words));
    }

    /// <summary>Takes what the person said into the microphone. Turning speech into text costs money, so it is counted before the words become a wish.</summary>
    private async Task SaidAsync(string words)
    {
        if (await _keeper.UseAsync(UserId, Use.Talk) is { } enough)
        {
            _canTalk.Value = false;
            _note.Value = enough;
            return;
        }

        _canTalk.Value = !await _keeper.IsEnoughAsync(UserId, Use.Talk);
        Wish(words);
    }

    private async Task WriteAsync(int client, DateTimeOffset begun, string words)
    {
        var id = Guid.NewGuid().ToString("N")[..8];

        try
        {
            await using var hold = await app.BackgroundWork.StartAsync(TimeSpan.FromMinutes(2), "writing a cheat");
            var clock = Stopwatch.StartNew();
            var mistake = "";

            for (var turn = 1; turn <= MostTries; turn++)
            {
                if (await _keeper.UseAsync(UserId, Use.Write) is { } enough)
                {
                    _note.SetFor(client, enough);
                    return;
                }

                // A cheat from a link has no words, only a name, because the words stay with the person who asked for the cheat
                var there = _cheats.ValueFor(client);
                var known = string.Join("\n\n", there.Select(c => $"{c.Id} \"{(c.Words.Length > 0 ? c.Words : c.Name)}\"{(c.On ? "" : " (switched off)")}:\n{c.Code}"));
                var command = $"""
                    Cheats that are there already:
                    {(known.Length > 0 ? known : "None")}

                    The player's wish: {words}
                    {mistake}
                    """;

                var written = await Emerge.Run<WrittenCheat>(LLMModel.Gemini38Flash, pass =>
                {
                    pass.SystemPrompt = Cheats.Guide;
                    pass.Command = command;
                    pass.ReasoningEffort = ReasoningEffort.Low;
                }).AsTask();
                Log.Instance.Debug($"Cheat code of {written.Code.Length} characters came after {clock.Elapsed.TotalSeconds:0.0} s");

                if (written.Code.Length > Cheats.LongestCode)
                {
                    mistake = $"\nYou wrote {written.Code.Length} characters, and a cheat has at most {Cheats.LongestCode}. Write it again, much shorter.";
                    continue;
                }

                // They may have switched one off or started over in the meantime
                there = _cheats.ValueFor(client);

                // The database takes no NUL in a text
                var cheat = new Cheat(id, Cheats.NameOf(written.Name), words, written.Code.Replace("\0", ""));
                var after = Cheats.With(there, cheat, written.Replaces);
                var before = clock.Elapsed;
                var wrong = Trial.Run([.. after.Where(c => c.On)]);

                if (wrong == null)
                {
                    Log.Instance.Info($"Wrote cheat {cheat.Id} for user {UserId} in {clock.Elapsed.TotalSeconds:0.0} s and {turn} tries, {(clock.Elapsed - before).TotalSeconds:0.0} s of it in the last trial");
                    await ChangeAsync(client, begun, cheats => Cheats.With(cheats, cheat, written.Replaces));
                    return;
                }

                // The error may quote the cheat, and the cheat may quote the person, so the error is not logged
                Log.Instance.Debug($"Cheat {cheat.Id} of user {UserId} failed trial {turn}");
                mistake = $"\nYou wrote this, and it failed with \"{wrong}\". Write it again, right this time:\n{written.Code}";
            }

            _problem.SetFor(client, "That cheat kept breaking. Try other words.");
        }
        catch (Exception e)
        {
            // The error message may quote the wish, so only the kind of error is logged
            Log.Instance.Error($"No cheat {id} could be written for user {UserId}: {e.GetType().Name}");
            _problem.SetFor(client, "Couldn't write the cheat. Try again.");
        }
        finally
        {
            _busy.SetFor(client, false);
        }
    }
}
