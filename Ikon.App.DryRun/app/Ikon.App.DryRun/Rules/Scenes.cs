/// <summary>Which way the other side wants the number to go.</summary>
public enum Wants
{
    Lower,
    Higher,
}

/// <summary>Something the other side knows and tells only when asked.</summary>
/// <param name="Title">What the card says once it is turned over.</param>
/// <param name="About">What the fact is about, without the fact itself. A model that may not tell it yet gets only this.</param>
/// <param name="Text">The fact as the other side would put it. It is also the ready line for telling it.</param>
/// <param name="Asks">Words that a question has to touch for the fact to be asked for. A word also matches its longer forms: "deliver" matches "delivery".</param>
/// <param name="Hints">
/// Words and phrases that hint at the fact. The other side says none of them before the fact is told. A word of four letters or more also matches its longer forms,
/// and "supplier+deliver" means both words in one line.
/// </param>
/// <param name="Must">What a line has to say to tell the fact: one word or phrase from each group. A line that also says "no", "not" or "never" where the fact does not tells its opposite.</param>
/// <param name="Trust">How much trust the other side needs before it tells.</param>
public sealed record Secret(string Key, string Title, string About, string Text, string[] Asks, string[] Hints, string[][] Must, int Trust);

/// <summary>A conversation to rehearse: who sits across the table, the one number that is argued about, and what they keep to themselves. The people and companies are invented.</summary>
/// <param name="Pitch">What the scene is, in a few words, for its card.</param>
/// <param name="You">Who the person plays.</param>
/// <param name="Goal">What the person wants, as a ready first draft.</param>
/// <param name="Term">What the number is.</param>
/// <param name="Unit">How the number is written, with {0} where it goes.</param>
/// <param name="UnitWords">Words that mark a number as this one when they follow it. A currency sign also marks it from the front.</param>
/// <param name="Opening">Where the other side starts.</param>
/// <param name="WalkAway">The furthest the other side goes, before a rehearsal moves it by a step either way or leaves it.</param>
/// <param name="Anchor">Where the person would like to end. It is the far end of the line on the table.</param>
/// <param name="Step">The smallest move.</param>
/// <param name="Known">Figures that both sides know, so the other side may say them.</param>
/// <param name="Opener">The other side's first line.</param>
/// <param name="Brief">The other side's situation, for the model that writes its words.</param>
/// <param name="Holds">Lines of the app's own for a turn that gives nothing, said when the model's words were refused. They move nothing and give nothing away.</param>
/// <param name="CutIn">What the other side says when it breaks into a long speech.</param>
public sealed record Scene(
    string Key, string Title, string Pitch, string You, string Goal,
    string Name, string Role, string Company, string VoiceId, double Pace,
    string Term, string Unit, string[] UnitWords, Wants Wants, decimal Opening, decimal WalkAway, decimal Anchor, decimal Step, decimal[] Known,
    string Opener, string Brief, Secret[] Secrets, string[] Holds, string CutIn, string Walk, string Deal)
{
    /// <summary>What may stand between a price and the thing it is for: "forty a thousand", "46 per thousand". Empty when the number is no price.</summary>
    public string[] Per { get; init; } = [];

    /// <summary>The lowest and the highest number that can be an offer in this scene: from the other side's opening to the person's wish, and as much again on either side.</summary>
    public (decimal Low, decimal High) Range
    {
        get
        {
            var span = Math.Abs(Anchor - Opening);
            return (Math.Max(0, Math.Min(Anchor, Opening) - span), Math.Max(Anchor, Opening) + span);
        }
    }

    public string Say(decimal value) => string.Format(CultureInfo.InvariantCulture, Unit, Figures.Plain(value));

    public Secret? Secret(string? key) => Secrets.FirstOrDefault(s => s.Key == key);

    /// <summary>Whether a number is at least as good for the other side as another.</summary>
    public bool IsAsGood(decimal value, decimal than) => Wants == Wants.Lower ? value <= than : value >= than;

    /// <summary>Where a number lies on the line between the other side's opening (0) and the person's own wish (1).</summary>
    public double Place(decimal value) => Anchor == Opening ? 0 : Math.Clamp((double)((value - Opening) / (Anchor - Opening)), -0.08, 1.08);
}

public static class Scenes
{
    public static readonly IReadOnlyList<Scene> All =
    [
        new("price", "The price", "Sell to a buyer who wants it cheaper", "You sell printed boxes for Fennick Packaging.", "Close the yearly order as near to your list price of €52 a thousand as you can.",
            "Marit Oduya", "Buyer", "Harrow & Vale", "en-GB-SoniaNeural", 1.08,
            "price for a thousand boxes", "€{0}", ["euro", "euros", "eur", "€"], Wants.Lower, 38, 46, 52, 1, [52, 38, 1000],
            "Thanks for coming in. I'll be direct: your list price of fifty-two is well above what I have in my budget. I can offer thirty-eight a thousand.",
            "You buy packaging for Harrow & Vale, a maker of kitchenware. You are polite, quick and a little impatient. You want a lower price and you test whether the seller knows their own worth.",
            [
                new("late", "Their supplier was late twice", "your experience with whoever makes your boxes now", "Our present supplier delivered late twice this quarter, and it cost us shelf space.", ["supplier", "current", "present", "deliver", "problem", "happy", "switch", "chang", "why us", "looking"], ["late", "delay", "behind", "shelf space", "let us down", "supplier+deliver", "supplier+problem", "supplier+trouble", "supplier+reliab"], [["late", "delay", "behind"], ["twice", "two", "2", "second", "both"]], 2),
                new("launch", "They launch in March", "when you need the boxes and why", "We launch a new range in March, so the boxes have to be in our warehouse by the end of February.", ["deadline", "when do", "when is", "when are", "when would", "when will", "by when", "timeline", "timing", "launch", "date", "schedule", "urgent", "how soon"], ["march", "february", "spring", "launch"], [["march", "february"]], 2),
                new("volume", "The order may double", "how your orders may change", "If the new range sells, next year's order is twice this one.", ["volume", "quantit", "next year", "grow", "forecast", "future", "long term", "longer", "plans"], ["twice this one", "twice this size", "twice as", "twice the order", "twice the size", "double", "two times", "next year", "bigger order", "larger order"], [["twice", "double", "two times"], ["next year", "order", "volume"]], 3),
            ],
            ["I hear you, but that doesn't change my budget.", "That's a fair point. I still need a better number from you.", "Let's stay with the price for a moment."],
            "Sorry to cut in. I have another meeting, so what is your number?",
            "I don't think we'll get there today. Thank you for your time.",
            "Good. Then we have a deal.") { Per = ["thousand", "1000", "1,000", "k", "box", "boxes"] },

        new("raise", "The raise", "Ask your manager for more pay", "You have led the support team at Northlight for two years.", "Get as near to a 10% raise as you can, after a year in which your team's ratings went up.",
            "Ingrid Solheim", "Your manager", "Northlight", "en-US-AriaNeural", 1.08,
            "raise in percent", "{0}%", ["percent", "%"], Wants.Lower, 3, 8, 10, 0.5m, [3],
            "You asked for this meeting, so let me start. I value your work. The standard raise this year is three percent, and that is what I have planned for you.",
            "You are the head of operations at Northlight, a software company. You like this person and have little room in the budget. You are warm but you defend the budget, and you don't offer more unless you are given a reason.",
            [
                new("friday", "The budget closes on Friday", "the timing of pay decisions", "The pay round closes on Friday. After that I can change nothing until the summer.", ["budget", "when do", "when does", "when is", "when will", "by when", "timing", "cycle", "deadline", "decid", "process", "round"], ["friday", "summer", "pay round", "closes", "this week", "deadline"], [["friday"]], 2),
                new("senior", "A senior title is open", "what other roles exist on the team", "There is an open senior title on the team, and its pay band is higher.", ["title", "promot", "role", "level", "band", "senior", "career", "grow", "next step", "path"], ["senior", "pay band", "title", "promot"], [["senior"], ["open", "title", "role", "position", "band"]], 3),
                new("rated", "You are rated top of the team", "how this person compares with the team", "You are rated at the top of the team this year.", ["perform", "rated", "rating", "review", "stand", "compare", "how am i", "feedback", "see my work"], ["top of", "rated", "highest", "best on the team", "top performer", "number one"], [["top", "highest", "best"], ["rated", "rating", "team", "review"]], 2),
            ],
            ["I understand why you ask. The budget is what it is.", "I hear you. Give me something I can take upstairs.", "Let's be concrete about the number."],
            "Let me stop you there. What number do you have in mind?",
            "I think we should stop here and come back to this another time.",
            "Good. Then that is agreed."),

        new("refund", "The refund", "Calm a customer who wants all the money back", "You answer for customer care at Lumen, which sold an espresso machine that has broken down.", "Keep the customer, and refund as little of the price as you can on top of a free repair.",
            "Tobias Renner", "Customer", "Lumen", "en-GB-RyanNeural", 1.08,
            "refund in percent of the price", "{0}%", ["percent", "%"], Wants.Higher, 100, 60, 30, 5, [100],
            "Finally, a person. Your machine has stopped heating again, and I've had enough. I want all of my money back, one hundred percent.",
            "You bought an espresso machine from Lumen four months ago and it has stopped heating. You are annoyed and tired of waiting on the line, but you are not rude. You calm down when you are listened to.",
            [
                new("second", "It is the second fault", "whether the machine has failed before", "This is the second time it has failed. The first repair took three weeks.", ["before", "first time", "happen", "history", "earlier", "what went wrong", "tell me", "walk me"], ["second time", "three weeks", "first repair", "last repair", "repaired", "happened before", "the first time"], [["second", "twice", "before", "already"], ["time", "repair", "fail", "broke", "fault"]], 1),
                new("weekend", "Guests come on Saturday", "what you need the machine for this week", "I have guests on Saturday and I wanted it working by then.", ["when do", "when would", "when is", "by when", "need it", "urgent", "plans", "how soon", "by what", "how quickly", "in time"], ["saturday", "guests", "weekend", "visitors", "people coming"], [["saturday", "weekend"], ["guest", "visitor", "company", "friends", "family", "people"]], 2),
                new("keep", "He would rather keep it", "what you would like to happen to the machine", "Honestly, I like the machine. If it worked, I'd keep it.", ["keep", "prefer", "repair", "replace", "would you like", "do you want", "ideal", "best outcome", "make this right", "would help"], ["keep it", "keep the machine", "like the machine", "love the machine", "rather keep", "good machine", "would keep"], [["keep", "like", "love", "fond"], ["machine", "it"]], 3),
            ],
            ["That's not good enough for a machine that has failed me.", "I hear that. It still doesn't make my coffee.", "I'd like a clear answer about my money."],
            "Hold on, please. What exactly are you offering me?",
            "This is going nowhere. I'll put it in writing.",
            "All right. I can live with that."),

        new("review", "The review", "Give a hard review to someone who pushes back", "You manage a product team at Corvane. Dana has missed three deadlines this half.", "Agree on a plan to improve, with a first check as near to 4 weeks from now as you can.",
            "Dana Whitlock", "On your team", "Corvane", "en-US-AriaNeural", 1.06,
            "weeks until the first check", "{0} weeks", ["week", "weeks"], Wants.Higher, 12, 6, 4, 1, [12],
            "I've read the review, and I don't think it's fair. If there has to be a plan, give me a quarter, twelve weeks, before anybody checks anything.",
            "You are a designer on a product team at Corvane and have just read a hard review. You feel unseen and you are defensive, but you want to stay on the team. You open up when asked how things have been.",
            [
                new("cover", "Dana covered for a colleague", "what else you had to carry this half", "I covered Milo's project for two months while he was away. Nobody took anything off my plate.", ["workload", "why", "what happened", "cover", "plate", "going on", "how have", "tell me", "walk me", "busy", "else"], ["milo", "two months", "off my plate", "cover", "someone else's project", "colleague"], [["cover", "took over", "filled in", "carried"], ["milo", "colleague", "someone", "project"]], 1),
                new("moved", "Nobody said the dates moved", "what you were told about the deadlines", "Nobody told me the deadlines had moved up. I found out from a forwarded email.", ["told", "inform", "did you know", "knew", "communicat", "deadline", "dates", "aware", "hear about"], ["forwarded", "moved up", "nobody told", "no one told", "found out", "wasn't told", "moved"], [["told", "said", "inform", "knew", "found out", "heard"], ["moved", "changed", "earlier", "deadline", "dates"]], 2),
                new("stay", "Dana wants to stay", "how you see your future here", "I want to stay on this team. I just don't want to be set up to fail.", ["future", "stay", "happy", "feel", "do you want", "need from me", "support", "help you", "see yourself"], ["want to stay", "set up to fail", "stay on", "like this team", "like it here"], [["stay", "remain"]], 3),
            ],
            ["I still don't think that's fair to me.", "I hear what you're saying. It doesn't feel that simple from my side.", "Can we talk about the time I'd get?"],
            "Can I stop you? I'd like to know what you're actually asking of me.",
            "I can't do this right now. I'd like to talk to HR before we go on.",
            "Okay. I can work with that."),

        new("sales", "The first call", "Win a pilot from a busy stranger", "You sell Tallybook, software that plans shifts, and this is your first call with a possible customer.", "Agree on a paid pilot for as near to 25 people as you can.",
            "Priya Raman", "Head of operations", "Brightwell Freight", "en-IN-NeerjaNeural", 1.08,
            "people in a paid pilot", "{0} people", ["people", "seats", "users", "dispatchers", "staff", "licences", "licenses"], Wants.Lower, 5, 20, 25, 1, [5],
            "I have ten minutes. We already have a tool that plans shifts. If you want a trial, I could give you five people for a month, no more.",
            "You run operations at Brightwell Freight, a haulage company. You take the call out of politeness and expect a pitch. You are short on time and warm up only when the caller is curious about your work.",
            [
                new("swaps", "Shift swaps eat their week", "what takes your dispatchers' time", "Swapping shifts by phone takes my dispatchers about six hours a week.", ["problem", "pain", "challenge", "hardest", "frustrat", "works well", "not work", "today", "how do you", "what happens", "tell me", "walk me", "takes time", "most time"], ["six hours", "by phone", "swap", "swapp", "phone calls", "hours a week"], [["swap", "swapp", "chang", "trad"], ["phone", "call", "hours"]], 1),
                new("june", "Their contract ends in June", "how long your present contract runs", "Our contract with the present vendor runs out in June.", ["contract", "current", "present", "vendor", "renew", "using", "tool", "tied", "commit"], ["june", "runs out", "expire", "renewal", "contract+end", "summer"], [["june"]], 2),
                new("finance", "Finance signs above ten", "who else has to approve a purchase", "Anything above ten people needs the finance director's signature.", ["decid", "sign", "approv", "budget", "who else", "involved", "process", "buy"], ["finance", "above ten", "more than ten", "signature", "sign off", "director", "approval"], [["finance", "director"], ["ten", "10", "sign", "approv"]], 3),
            ],
            ["I've heard that from other vendors.", "Maybe. I still don't see why I should change anything.", "I'm short on time. What do you want from me?"],
            "I'm sorry, I have to stop you. What is it you want from me?",
            "I have to go. Send me something by email.",
            "Fine. Let's do that."),
    ];

    public static Scene? Of(string? key) => All.FirstOrDefault(s => s.Key == key);
}
