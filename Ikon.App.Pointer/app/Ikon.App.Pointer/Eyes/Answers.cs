/// <summary>What the first look at a whole screen says. The model writes it in this order, and <see cref="Looker"/> starts the second look when it has the place.</summary>
public sealed class FirstLook
{
    [Description("One of: point (there is a next thing to press on this screen), wait (the step you gave last is not done yet), finished (what the person asked for is done, or their question is answered), ask (the way to it is not on this screen, or you are not sure)")]
    public string What { get; set; } = "";

    [Description("point: the control as somebody would describe it who sees it: the words on it, or what its icon shows, and what is next to it. In English")]
    public string Control { get; set; } = "";

    [Description("point: where the control begins, across the picture")]
    public int Left { get; set; }

    [Description("Where the control begins, down the picture")]
    public int Top { get; set; }

    [Description("Where the control ends, across the picture")]
    public int Right { get; set; }

    [Description("Where the control ends, down the picture")]
    public int Bottom { get; set; }

    [Description("How sure you are that this is the right control, 0 to 100")]
    public int Sure { get; set; }

    [Description("The language of the person's question, as a locale such as en-US, fi-FI or es-ES")]
    public string Language { get; set; } = "";

    [Description("Only when the step you gave last is done: two or three words that say so, such as \"That's it.\" Otherwise empty. In the person's language")]
    public string Praise { get; set; } = "";

    [Description("point: what to press and nothing else, at most 12 words. finished: one short sentence. ask: one short sentence that says what you can't find and asks the person for one thing. wait: empty. In the person's language")]
    public string Say { get; set; } = "";

    [Description("What pressing this control does at once that can't be taken back, as one of: deletes, pays, sends, publishes, other. Empty when it can be taken back, when it only opens something, or when the program will ask again first")]
    public string Danger { get; set; } = "";

    [Description("Only with a danger: what will happen, in one short sentence in the person's language")]
    public string Warning { get; set; } = "";

    [Description("What the person wants, in at most 8 words, as they would write it themselves")]
    public string Title { get; set; } = "";

    [Description("point: what you say if you turn out not to be sure of the place after all: one short sentence that names the control, says that you can't find it for sure and asks whether they see it. In the person's language")]
    public string Doubt { get; set; } = "";
}

/// <summary>What the second look at an enlarged piece says.</summary>
public sealed class SecondLook
{
    [Description("What is written or drawn on the control that fits the description best")]
    public string Reads { get; set; } = "";

    [Description("True when that control fits the description and is right for the step. False when it is another control, or when there is none")]
    public bool IsIt { get; set; }

    [Description("Where the control begins, across the picture")]
    public int Left { get; set; }

    [Description("Where the control begins, down the picture")]
    public int Top { get; set; }

    [Description("Where the control ends, across the picture")]
    public int Right { get; set; }

    [Description("Where the control ends, down the picture")]
    public int Bottom { get; set; }
}
