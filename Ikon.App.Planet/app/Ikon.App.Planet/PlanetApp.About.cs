using Planet.Rooms;

// The notice on the first screen, and forgetting what was said in a room.
public partial class PlanetApp
{
    private readonly ClientReactive<bool> _forgotten = new(false);

    // How often "Forget" was pressed in this room. A request remembers the number it began with.
    private int _forgets;

    private static readonly string[] Notice =
    [
        "What you type or say goes to Anthropic, whose AI works out what you mean, and a question about the world goes to a web search at SerpApi. Speech is written down by Groq, and answers are read aloud by Microsoft Azure.",
        "Before anybody else in your room sees your words or an answer, OpenAI checks them. None of these companies trains on what you send. Anthropic keeps it for up to 30 days, or up to two years when it flags a request as abuse, and SerpApi keeps searches for 31 days. Groq, Microsoft and OpenAI keep nothing.",
        "Planet saves nothing you say or type. The last few requests, with what the globe did and answered, stay in this room's memory for five minutes, so that “and closer” works. During those minutes they are sent to Anthropic again with each new request its AI reads. No other room gets them. The only thing saved about you is a count of how much you used today, which is deleted two days later.",
        "The stories are found by the app from NASA's event records and news searches, and are the same for everybody. An AI writes their captions, so they can be wrong. Imagery is from NASA GIBS.",
    ];

    private void RenderAbout(IView view)
    {
        view.Dialog(
            title: "About Planet",
            contentStyle: ["default", "max-w-md"],
            trigger: view => view.Button([Button.GhostSm, "font-normal text-tertiary"], text: "About"),
            content: view => view.Column(["gap-3"], content: view =>
            {
                foreach (var paragraph in Notice)
                {
                    view.Text(["text-sm leading-relaxed text-secondary"], paragraph);
                }

                view.Button([Button.OutlineMd, "self-start"], text: _forgotten.Value ? "Forgotten" : "Forget what was said here", onClick: async () =>
                {
                    Forget();
                    _forgotten.Value = true;
                    await Task.CompletedTask;
                });
            }));
    }

    // Everything this room holds of what people said: the words on screen, the answer, the subject
    // being followed and the turns kept for follow-up questions. Nothing of it was ever saved, so
    // there is nothing else to delete: the count of use is the only row about a person, it must
    // outlive this button, and deleting an account removes it through [PersonalData].
    //
    // A request still being read or looked up when the button is pressed began before it, and shows
    // and says nothing more (Exchange).
    private void Forget()
    {
        Interlocked.Increment(ref _forgets);
        Hush();
        _recentTurns.Clear();
        ClearWords();
        ClearAsked();

        if (_focusTopic.Value.Length > 0)
        {
            ApplyFocus(_focus.Value, "");
        }
    }
}
