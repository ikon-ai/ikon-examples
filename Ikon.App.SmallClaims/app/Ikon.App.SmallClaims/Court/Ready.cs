/// <summary>A case that the court keeps for somebody who comes alone, with what a puppet says for either side.</summary>
/// <param name="Evidence">What the puppet of each side puts in, claim first.</param>
/// <param name="Answer">What the puppet of each side answers when it is questioned, claim first.</param>
/// <param name="Script">Lines for both lawyers, for the trial that plays on the first page. Null when the lawyers have to think for themselves.</param>
public sealed record ReadyCase(Case Case, IReadOnlyList<string> Evidence, IReadOnlyList<string> Answer, IReadOnlyDictionary<(StepKind Kind, Side Side), string>? Script = null);

/// <summary>The court's own lines. They carry a trial when an AI is slow, fails a check or has done enough for the day, and they are the whole trial on the first page. None says anything about a case that people brought, so each is spoken once and kept.</summary>
public static class Ready
{
    public static readonly IReadOnlyList<ReadyCase> Cases =
    [
        new(new Case("The Hot Dog Question", "A hot dog is a sandwich", "A hot dog is not a sandwich", [], "Is a hot dog a sandwich?"),
            ["Bread on the outside, filling on the inside. I have eaten many, and every one was a sandwich.", "Nobody has ever asked for a sausage sandwich at a ball game and been handed a hot dog."],
            ["If I cut the bun all the way through, it is still a hot dog, and still a sandwich. I checked.", "A taco is not a sandwich either, and I will not be taking questions about tacos."],
            new Dictionary<(StepKind, Side), string>
            {
                [(StepKind.Opening, Side.Claim)] = "Your Honour, bread embraces a filling. That is the definition of a sandwich, and my client did not write the dictionary. The hot dog qualifies, magnificently.",
                [(StepKind.Opening, Side.Defence)] = "Lovely speech. One small thing: a sandwich has two slices. A hot dog bun has a hinge. We are here to discuss a door.",
                [(StepKind.Present, Side.Claim)] = "You heard my client. Bread outside, filling inside. I put it to you that a submarine roll has a hinge too, and nobody calls that a door.",
                [(StepKind.Present, Side.Defence)] = "My client asks a simple thing. Order a sandwich, receive a hot dog, and tell me you would not feel a little surprised.",
                [(StepKind.Question, Side.Claim)] = "I put it to you: if the bun splits in two halfway through lunch, does your hot dog become a sandwich at that very moment?",
                [(StepKind.Retort, Side.Claim)] = "The witness retreats into tacos. Let the record show that nobody mentioned tacos, and that the bun question stands unanswered.",
                [(StepKind.Question, Side.Defence)] = "Just one tiny question. When you make sandwiches at home, how often do you reach for the sausages?",
                [(StepKind.Retort, Side.Defence)] = "Cut all the way through. So to make it a sandwich, first you had to break it. Thank you, that was all I wanted.",
                [(StepKind.Closing, Side.Claim)] = "Members of the jury, do not be dazzled by hinges. Bread, filling, lunch. It was a sandwich when it was grilled and it is a sandwich now.",
                [(StepKind.Closing, Side.Defence)] = "A hot dog is a hot dog. It has its own stand, its own mustard and its own name. Let it be itself.",
            }),
        new(new Case("Cereal v. Soup", "Cereal is a soup", "Cereal is not a soup", [], "Is cereal a soup?"),
            ["It is bits in liquid, in a bowl, eaten with a spoon. I rest my spoon.", "Soup is cooked. Nobody has ever simmered a cornflake on purpose."],
            ["Cold soups exist. Gazpacho has been getting away with it for years.", "If cereal is soup, then tea with a biscuit in it is soup, and I am not ready for that."],
            new Dictionary<(StepKind, Side), string>
            {
                [(StepKind.Opening, Side.Claim)] = "Your Honour, I rise for breakfast itself. Solids, adrift in liquid, served in a bowl. Science calls that a soup, and so shall this court.",
                [(StepKind.Opening, Side.Defence)] = "Soup is made. Cereal is poured. If pouring counts as cooking, I have been a chef since I was four.",
                [(StepKind.Present, Side.Claim)] = "Bowl. Spoon. Liquid. Bits. My client has described soup so exactly that I am now hungry, and I suspect His Honour is too.",
                [(StepKind.Present, Side.Defence)] = "Nobody simmers a cornflake. My client has put the whole case in five words, and I would like to frame it.",
                [(StepKind.Question, Side.Claim)] = "I put it to you: when you come in from the cold and someone brings you a warm bowl, are you ever disappointed that it is not cornflakes?",
                [(StepKind.Retort, Side.Claim)] = "The witness fears the biscuit. Fear is not an argument. The biscuit question may be heard another day.",
                [(StepKind.Question, Side.Defence)] = "A tiny question. Which goes in your bowl first, the cereal or the milk, and have you ever built a soup in that order?",
                [(StepKind.Retort, Side.Defence)] = "Gazpacho. So your best witness is a soup that had to change its name to be taken seriously. Interesting.",
                [(StepKind.Closing, Side.Claim)] = "A soup does not stop being soup because it is cold, sweet and eaten in pyjamas. Find for breakfast. Find for soup.",
                [(StepKind.Closing, Side.Defence)] = "If cereal is a soup, a swimming pool is a broth. Somewhere there has to be a line, and I suggest it goes here.",
            }),
        new(new Case("The Pineapple Problem", "Pineapple belongs on pizza", "Pineapple has no business on pizza", [], "Does pineapple belong on pizza?"),
            ["Sweet and salty is the whole idea of ketchup, and nobody objects to ketchup.", "A pizza is a warm place. Pineapple is a beach fruit. It is plainly lost."],
            ["I have eaten it cold for breakfast and I would do it again.", "I pick it off, and then the slice has holes, and then I am sad. That is my answer."]),
        new(new Case("The Toilet Roll Direction", "The roll hangs over the front", "The roll hangs down the back", [], "Should the toilet roll hang over or under?"),
            ["The end is where your hand is. Over the front, you can find it in the dark.", "Down the back, the cat cannot unroll the whole thing in one go. I have seen what happens otherwise."],
            ["I have turned rolls around in other people's bathrooms, and I am not sorry.", "It looks tidier against the wall, and tidiness is its own reward."]),
        new(new Case("Milk First", "The milk goes in before the tea", "The tea goes in before the milk", [], "Does the milk go in before the tea?"),
            ["Milk first, and the cup never gets a shock. My grandmother said so, and she had very calm cups.", "How do you know how much milk, when there is no tea yet to look at? You are guessing."],
            ["I have never once measured. The cup tells me.", "I watch the colour change, like a sunset. You can't watch a sunset backwards."]),
        new(new Case("The Thermostat Dispute", "The room is too cold", "The room is exactly right", [], "Is this room too cold?"),
            ["I can see my breath, and I am indoors. I am wearing two jumpers, and one of them is not mine.", "Put on a third jumper. Jumpers are free once you own them, and warm air just leaves through the window."],
            ["My fingers are too cold to count the jumpers. That is how cold it is.", "I am comfortable, and I was here first. The room and I have an understanding."]),
    ];

    private static readonly IReadOnlyDictionary<(StepKind, Side), string[]> Lawyer = new Dictionary<(StepKind, Side), string[]>
    {
        [(StepKind.Opening, Side.Claim)] =
        [
            "Your Honour, rarely has this court seen a matter of such gravity. My client is right, has always been right, and I shall prove it at considerable length.",
            "May it please the court. I have read the case twice and wept once. My client's position is not merely correct, it is monumental.",
            "Your Honour, I rise. I shall remain risen for some time. My client's cause is just, and I intend to be magnificent about it.",
        ],
        [(StepKind.Opening, Side.Defence)] =
        [
            "What a lovely speech. I only have a few small questions, and by the end of them I think we will all feel differently.",
            "Good afternoon. My friend over there has many words. I have one loophole, and it is a beauty.",
            "I will be brief, because the facts are brief. My client is in the right, and the other side knows it. Watch their faces.",
        ],
        [(StepKind.Present, Side.Claim)] =
        [
            "You have heard it from my client's own lips. I could add to it. I shall not. It stands before you, unanswerable, like a cathedral.",
            "I put it to the court that this evidence is devastating. I have seen stronger men than my friend crumble before less.",
            "Let the record show what my client has just said, and let it be underlined. Twice. In red.",
        ],
        [(StepKind.Present, Side.Defence)] =
        [
            "There it is. Short, simple and rather hard to get around. I would like to see my friend try.",
            "My client has said it better than I could, which is annoying. I have nothing to add, except a small, satisfied smile.",
            "Notice how neatly that fits. I love it when evidence is tidy. It leaves so little room to wriggle.",
        ],
        [(StepKind.Question, Side.Claim)] =
        [
            "I put it to you, plainly: can you look this court in the eye and say that you believe your own side of this?",
            "One question, and I want the truth. When did you first begin to suspect that my client was right?",
            "I put it to you: if you were so sure, why did you let it come to a courtroom made of cardboard?",
        ],
        [(StepKind.Question, Side.Defence)] =
        [
            "Just one tiny question. If you are so certain, what would it take to change your mind? Take your time.",
            "A small thing I am curious about. Have you always thought this, or only since you started losing the argument?",
            "Help me understand. If everyone in this room disagreed with you, would you say that all of them were wrong?",
        ],
        [(StepKind.Retort, Side.Claim)] =
        [
            "The court will note that answer. I certainly have. It is the sound of a case collapsing, politely.",
            "Hah! I thank the witness. I could not have made my client's argument better if I had written that answer myself.",
            "An answer, of a kind. I shall let it hang in the air, where everybody can see how thin it is.",
        ],
        [(StepKind.Retort, Side.Defence)] =
        [
            "Thank you. That was exactly the answer I hoped for, and you gave it so willingly.",
            "Interesting. Very interesting. I am going to write that down and enjoy it again later.",
            "How helpful. I asked a small question and got my whole case back, gift-wrapped.",
        ],
        [(StepKind.Closing, Side.Claim)] =
        [
            "Members of the jury, history is watching. So is lunch. Find for my client, and let justice, at long last, be done.",
            "I have argued before greater juries, but none so handsome. You know what is right. My client knows. Even my friend knows.",
            "I rest. Not because I am tired, I could go on for hours, but because the case is won. Find for my client.",
        ],
        [(StepKind.Closing, Side.Defence)] =
        [
            "You have heard a great many grand words today. Count the facts instead. It will not take you long.",
            "I only ask you to do the sensible thing. It happens to be the thing my client wants. Funny how that works.",
            "Thank you for listening. My friend made a speech, I made a point. Vote for the point.",
        ],
    };

    private static readonly IReadOnlyDictionary<int, string[]> Calls = new Dictionary<int, string[]>
    {
        [0] =
        [
            "Order, order. Court is in session, and lunch is in forty minutes, so let us all be quick and reasonably honest.",
            "Sit down, everybody. The sooner we start, the sooner there is soup. Opening statements, please.",
            "This court is now in session. I have a sandwich waiting, and it is not getting any younger. Begin.",
        ],
        [3] =
        [
            "Evidence. One piece each, and keep it short. I can hear my stomach from here.",
            "Now the evidence. A sentence or a photo, and no essays, please.",
            "Show me what you have. One thing each. I am thinking about a cheese toastie, so impress me.",
        ],
        [8] =
        [
            "Cross-examination. One question for each side. Answer aloud, and answer what was asked.",
            "Questions now. One each, and no speeches dressed up as questions.",
            "Time to ask each other things. One question. Witnesses will answer aloud, and briefly, I beg you.",
        ],
        [15] =
        [
            "Last words. One sentence from each side, and then the lawyers wrap it up. The soup is nearly cold.",
            "One last sentence each, and then closing statements. I can smell the canteen.",
            "A last word from each side, please, and I do mean last. Then the lawyers.",
        ],
    };

    private static readonly string[] Summings =
    [
        "I have heard a great deal, and understood most of it. One side says yes, the other says no. Jury, that is the whole case.",
        "To sum up: both sides are very sure, and only one of them can be right. I know which I would choose, but I am mostly thinking about soup.",
        "Members of the jury, you have heard two fine speeches and some evidence. Weigh them as you would weigh a sandwich: carefully, and soon.",
    ];

    private static readonly string[] VoteCalls =
    [
        "Jury, it is your turn. Vote on your phones, and vote quickly. Lunch waits for no one.",
        "Members of the jury, you have heard enough, and so have I. Vote now.",
        "Over to the jury. Pick a side. There are no wrong answers, only one.",
    ];

    private static readonly IReadOnlyDictionary<Ground, string[]> Rulings = new Dictionary<Ground, string[]>
    {
        [Ground.Insult] =
        [
            "Sustained. We argue about lunch in here, not about each other. Strike it.",
            "Sustained. Be rude to the argument, never to the person. Struck from the record.",
        ],
        [Ground.Repetition] =
        [
            "Sustained. We heard that the first time, and it has not improved. Struck.",
            "Sustained. Repetition. Saying it twice does not make it twice as true.",
        ],
        [Ground.Relevance] =
        [
            "Sustained. I fail to see what that has to do with anything. Struck.",
            "Sustained. Relevance. Lovely story, wrong courtroom.",
        ],
        [Ground.None] =
        [
            "Overruled. It was fair, and you know it. Carry on.",
            "Overruled. Nice try. Sit down.",
            "Overruled. I will allow it, mostly because objecting to it would take longer.",
        ],
    };

    private static readonly IReadOnlyDictionary<Side, string[]> Verdicts = new Dictionary<Side, string[]>
    {
        [Side.Claim] =
        [
            "The jury has spoken, and so has my stomach. The claim wins. The loser's sentence is on the certificate. Court is adjourned.",
            "The claim wins. Somebody was always going to. The loser will do a small, friendly chore. I am going to lunch.",
        ],
        [Side.Defence] =
        [
            "The jury has spoken, and so has my stomach. The defence wins. The loser's sentence is on the certificate. Court is adjourned.",
            "The defence wins. A bold claim, bravely lost. The loser will do a small, friendly chore. I am going to lunch.",
        ],
    };

    /// <summary>Sentences for when no AI writes one. Each begins with a verb, and the loser's name goes in front.</summary>
    public static readonly IReadOnlyList<string> Chores =
    [
        "makes the winner a cup of tea every morning for a week",
        "does the washing-up tonight",
        "carries the shopping next time",
        "says \"you were right\" in a very solemn voice",
        "lets the winner choose the film next time",
        "fetches the winner's slippers this evening",
        "gives the winner the good chair for a week",
        "takes the bins out next time",
    ];

    /// <summary>What a puppet says for its side when the case is not one of the court's own.</summary>
    private static readonly string[] HouseEvidence =
    [
        "I have a note from my grandmother, and it says that I am right. She has never been wrong about anything.",
        "I asked three people on the way here, and two of them agreed with me. The third was a pigeon.",
        "I have thought about this for a very long time, mostly in the bath, and I am completely sure.",
    ];

    private static readonly string[] HouseAnswer =
    [
        "I stand by everything I have said, including the parts I have not said yet.",
        "That is a very good question, and I would rather not answer it. But yes. Probably.",
        "I would say the same thing again tomorrow, and louder.",
    ];

    private static readonly string[] HouseLastWord =
    [
        "Whatever the jury decides, I was right, and I will be right again tomorrow.",
        "I would just like to say that I have behaved beautifully throughout.",
        "My last word is the same as my first one, only louder.",
    ];

    /// <summary>What the judge says to a side that has let most of its turn go by. Short, because the turn goes on while he says it.</summary>
    private static readonly string[] Hurries =
    [
        "Take your time. But not all of mine.",
        "Any moment now. The soup is not getting warmer.",
        "No hurry. Well, a little hurry.",
        "The court is listening. So is my stomach.",
    ];

    private static string Pick(string[] lines, int pick) => lines[(int)((uint)pick % (uint)lines.Length)];

    /// <param name="pick">Any number. The same number gives the same line.</param>
    public static string LawyerLine(StepKind kind, Side side, int pick) => Pick(Lawyer[(kind, side)], pick);

    /// <returns>What the judge says to open a part of the trial.</returns>
    /// <param name="at">The place of the step in Rules.Order.</param>
    public static string Call(int at, int pick) => Rules.Order[at].Kind == StepKind.Vote ? Pick(VoteCalls, pick) : Pick(Calls[at], pick);

    public static string Summing(int pick) => Pick(Summings, pick);

    public static string Hurry(int pick) => Pick(Hurries, pick);

    public static string Ruling(Ground ground, int pick) => Pick(Rulings[ground], pick);

    public static string VerdictLine(Side winner, int pick) => Pick(Verdicts[winner], pick);

    public static string Chore(int pick) => Decency.Sentence(Pick([.. Chores], pick), 1);

    /// <returns>The court's own case that a trial is about, or null when people brought the case.</returns>
    public static ReadyCase? Of(Case? tried) => Cases.FirstOrDefault(c => ReferenceEquals(c.Case, tried) || c.Case == tried);

    public static string Evidence(Case tried, Side side, int pick) => Of(tried) is { } ready ? ready.Evidence[(int)side] : Pick(HouseEvidence, pick + (int)side);

    public static string LastWord(Side side, int pick) => Pick(HouseLastWord, pick + (int)side);

    public static string Answer(Case tried, Side side, int pick) => Of(tried) is { } ready ? ready.Answer[(int)side] : Pick(HouseAnswer, pick + (int)side);

    /// <summary>Every line that the judge and the lawyers can say without an AI, for the tests.</summary>
    public static IEnumerable<string> AllLines =>
        Lawyer.Values.SelectMany(l => l).Concat(Calls.Values.SelectMany(l => l)).Concat(Summings).Concat(VoteCalls).Concat(Rulings.Values.SelectMany(l => l)).Concat(Verdicts.Values.SelectMany(l => l)).Concat(Hurries)
            .Concat(Cases.SelectMany(c => c.Script?.Values ?? []));

    /// <summary>Everything that can be said in a trial of a case that people brought, when no AI writes it: the lines that are translated for a court that sits in another language. The court's own cases are in English, and so is all that belongs to them.</summary>
    public static IReadOnlyList<string> ForAnyCase { get; } =
    [
        .. Lawyer.Values.SelectMany(l => l).Concat(Calls.Values.SelectMany(l => l)).Concat(Summings).Concat(VoteCalls).Concat(Rulings.Values.SelectMany(l => l)).Concat(Verdicts.Values.SelectMany(l => l)).Concat(Hurries)
            .Concat(HouseEvidence).Concat(HouseAnswer).Concat(HouseLastWord).Concat(Enumerable.Range(0, Chores.Count).Select(Chore)).Distinct(StringComparer.Ordinal),
    ];

    /// <summary>Everything that a puppet can say for a side, for the tests.</summary>
    public static IEnumerable<string> AllStatements => Cases.SelectMany(c => c.Evidence.Concat(c.Answer)).Concat(HouseEvidence).Concat(HouseAnswer).Concat(HouseLastWord);
}
