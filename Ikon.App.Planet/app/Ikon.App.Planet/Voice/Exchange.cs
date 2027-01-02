using Planet.Fusion;
using Planet.Rooms;

namespace Planet.Voice;

// One request, typed or spoken, from the words to what the room sees. The order is the rule:
// the person sees their own words at once, the others in the room see them only after they turned out
// to be an instruction and passed the check, and nothing a model wrote is shown or said before it
// passed too. What could not be checked is treated as refused. A request that was under way when
// somebody pressed "Forget what was said here" shows and says nothing after the press.
public sealed class Exchange(Exchange.IRoom room)
{
    public const string NotAnInstruction = "Try a place, a date or a kind of imagery";
    public const string RefusedLine = "I will not put that on the globe";
    public const string NotCheckedLine = "I could not check that just now. Try again";
    public const string AnswerNotCheckedLine = "I found an answer and could not check it. Try again";
    public const string LookupFailedLine = "I could not look that up just now";

    // The app's own sentences, offered as buttons.
    public static readonly string[] Suggestions = ["Show me the Baltic", "Night lights", "Show the rain"];

    public interface IRoom
    {
        // True once somebody in the room asked it to forget what was said, after this request began.
        bool IsForgotten { get; }

        // Only on that person's pages.
        void ShowToAsker(string userId, string words, string note);

        // On every page of the room.
        void ShowToRoom(string userId, string words);

        Task<Fit> CheckAsync(string words);

        Task ActAsync(string userId, VoiceCommand command);

        // Null when the search or the reading failed.
        Task<LookupResult?> LookUpAsync(string userId, string question);

        Task AnswerAsync(string userId, string question, LookupResult found);

        Task SayAsync(string userId, string line);
    }

    // True when the words were an instruction and the room acted on it.
    public async Task<bool> RunAsync(string userId, string words, Func<Task<VoiceCommand>> interpret)
    {
        room.ShowToAsker(userId, words, "");

        try
        {
            var command = await interpret();

            if (room.IsForgotten)
            {
                return false;
            }

            // Talk the microphone overheard stays with whoever's microphone it was.
            if (command.Intent == VoiceIntent.None)
            {
                room.ShowToAsker(userId, words, NotAnInstruction);
                return false;
            }

            if (!IsOwnPhrase(words))
            {
                var fit = await room.CheckAsync(ToCheck(words, command));

                if (room.IsForgotten)
                {
                    return false;
                }

                if (fit != Fit.Fine)
                {
                    room.ShowToAsker(userId, words, fit == Fit.Refused ? RefusedLine : NotCheckedLine);
                    return false;
                }
            }

            room.ShowToRoom(userId, words);

            if (command.Intent != VoiceIntent.Research || string.IsNullOrWhiteSpace(command.Reply))
            {
                await room.ActAsync(userId, command);
                return true;
            }

            var found = await room.LookUpAsync(userId, command.Reply);

            if (room.IsForgotten)
            {
                return false;
            }

            if (found == null)
            {
                await room.SayAsync(userId, LookupFailedLine);
                return true;
            }

            // The answer was written from pages strangers made, so it is checked like anybody's words.
            var answerFit = await room.CheckAsync($"{found.Answer}\n{found.Place}");

            if (room.IsForgotten)
            {
                return false;
            }

            if (answerFit != Fit.Fine)
            {
                await room.SayAsync(userId, AnswerNotCheckedLine);
                return true;
            }

            await room.AnswerAsync(userId, command.Reply, found);
            return true;
        }
        catch (UsedUpException ex)
        {
            if (!room.IsForgotten)
            {
                room.ShowToAsker(userId, words, ex.Message);
            }

            return false;
        }
    }

    // Every word in the commands that code recognises without a model. A sentence can hold such a command
    // and other words too, so a sentence skips the check only when all its words are on this list.
    private static readonly HashSet<string> OwnWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "zoom", "in", "closer", "move", "go", "tighter", "out", "back", "wider", "pull", "further", "larger", "view",
        "bigger", "picture", "wide", "shot", "pan", "shift", "to", "the", "north", "south", "east", "west", "up", "down",
        "left", "right", "ok", "okay", "and", "next", "one", "story", "on", "what", "else", "please", "previous", "last",
        "that", "hold", "it", "there", "here", "stay", "this", "stop", "moving", "rotating", "cycling", "wait", "carry",
        "keep", "going", "resume", "continue", "start", "again", "quiet", "be", "talking", "mute", "silence", "are",
        "you", "watching", "what's", "list", "watchlist", "we", "anything", "happening", "a", "bit", "little",
        "slightly", "touch", "tad", "hair", "lot", "much", "way", "far", "all", "completely", "whole", "world",
        "planet", "earth", "as", "now", "just", "more",
    };

    private static readonly char[] BetweenWords = [' ', ',', '.', '!', '?', ';', ':'];

    // A sentence made only of the app's own words needs no check, and the camera moves at once.
    public static bool IsOwnPhrase(string words)
    {
        if (Suggestions.Contains(words.Trim(), StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return CommandInterpreter.FastPath(words) != null
               && words.Split(BetweenWords, StringSplitOptions.RemoveEmptyEntries).All(OwnWords.Contains);
    }

    // The person's words, and whatever the model made of them that is not already in them or one of
    // the app's own place names.
    public static string ToCheck(string words, VoiceCommand command)
    {
        string?[] written =
        [
            command.Place is { } place && Gazetteer.Find(place) == null ? place : null,
            command.Topic,
            command.BriefingQuery,
            command.Reply,
        ];

        var added = written
            .Where(w => !string.IsNullOrWhiteSpace(w) && !words.Contains(w, StringComparison.OrdinalIgnoreCase))
            .Select(w => w!);

        return string.Join("\n", added.Prepend(words));
    }
}
