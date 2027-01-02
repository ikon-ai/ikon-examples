/// <summary>
/// The book of an invented person, so that anybody can see what a book is without a microphone. Elsie Marrow never lived.
/// Her sentences go through the same rule as everybody's: each is traced to the words she "said".
/// </summary>
public static class Sample
{
    public const string Name = "Elsie Marrow";

    private const int Year = 2026;

    private sealed record Told(int Sitting, string Asked, Chapter About, string Spoken, Draft[] Tidied);

    private static readonly Told[] All =
    [
        new(1, Ready.Opener(Chapter.Childhood), Chapter.Childhood,
            "Um, I was born in Whitby, in nineteen forty one, in a house on Henrietta Street. Well, it was, it was my grandmother's house really. You could smell the smokehouse from the back step, kippers, every morning, and er, the gulls woke you before the light did.",
            [
                new("I was born in Whitby, in nineteen forty one, in a house on Henrietta Street.", "Childhood", "Whitby"),
                new("It was my grandmother's house really.", "Childhood"),
                new("You could smell the smokehouse from the back step, kippers, every morning, and the gulls woke you before the light did.", "Childhood", null, true),
            ]),
        new(1, "Who else was there with you?", Chapter.Family,
            "My brother Tom and me, and my mother, and my gran. Dad was away at sea, you know, he was on the trawlers. Tom was, um, three years older and he never let me forget it.",
            [
                new("My brother Tom and me, and my mother, and my gran.", "Family"),
                new("Dad was away at sea, he was on the trawlers.", "Family"),
                new("Tom was three years older and he never let me forget it.", "Family", null, true),
            ]),
        new(1, Ready.Opener(Chapter.School), Chapter.School,
            "Oh, I loved it. I loved it, mostly. We had Miss Pargeter, who, er, who kept a cane on the piano and never once used it. I left at fifteen, in nineteen fifty six, because there was a job going at the bakery.",
            [
                new("I loved it, mostly.", "School"),
                new("We had Miss Pargeter, who kept a cane on the piano and never once used it.", "School", null, true),
                new("I left at fifteen, in nineteen fifty six, because there was a job going at the bakery.", "School"),
            ]),
        new(2, Ready.Opener(Chapter.Work), Chapter.Work,
            "The bakery on Flowergate. I started at five in the morning, um, and my hands were never warm again until I retired, I think. The smell of the bread got into your hair, your coat, everything. Mr Hale, the foreman, he'd say you could tell a baker's girl in the dark.",
            [
                new("The bakery on Flowergate.", "Work", "Flowergate"),
                new("I started at five in the morning, and my hands were never warm again until I retired, I think.", "Work"),
                new("The smell of the bread got into your hair, your coat, everything.", "Work"),
                new("Mr Hale, the foreman, he'd say you could tell a baker's girl in the dark.", "Work", null, true),
            ]),
        new(2, Ready.Opener(Chapter.Love), Chapter.Love,
            "At a dance, at the Spa, in nineteen fifty nine. Arthur. He, he trod on my foot twice and then asked if he could walk me home to make up for it. I said he could walk behind me.",
            [
                new("At a dance, at the Spa, in nineteen fifty nine.", "Love", "Spa"),
                new("Arthur.", "Love"),
                new("He trod on my foot twice and then asked if he could walk me home to make up for it.", "Love"),
                new("I said he could walk behind me.", "Love", null, true),
            ]),
        new(2, "What happened next?", Chapter.Love,
            "We were married in nineteen sixty two, at St Mary's, up the hundred and ninety nine steps. Um, it rained. My mother said rain on a wedding was lucky, and I said, well, it was lucky for the umbrella man.",
            [
                new("We were married in nineteen sixty two, at St Mary's, up the hundred and ninety nine steps.", "Love", "St Mary's"),
                new("It rained.", "Love"),
                new("My mother said rain on a wedding was lucky, and I said it was lucky for the umbrella man.", "Love"),
            ]),
        new(3, Ready.Opener(Chapter.Moving), Chapter.Moving,
            "In nineteen seventy one we moved to Leeds for Arthur's work. I cried all the way to Pickering, and then, um, then I stopped, because the children were watching. You couldn't smell the sea any more. That was the thing. You don't know you can smell it till it's gone.",
            [
                new("In nineteen seventy one we moved to Leeds for Arthur's work.", "Moving", "Leeds"),
                new("I cried all the way to Pickering, and then I stopped, because the children were watching.", "Moving"),
                new("You couldn't smell the sea any more.", "Moving"),
                new("That was the thing.", "Moving"),
                new("You don't know you can smell it till it's gone.", "Moving", null, true),
            ]),
        new(3, "Maya asks: What was Grandad like when you first met him?", Chapter.Family,
            "Thin. Thin as a rake, and he had, er, he had a laugh you could hear from the other side of the harbour. He was shy until he laughed.",
            [
                new("Thin as a rake, and he had a laugh you could hear from the other side of the harbour.", "Love"),
                new("He was shy until he laughed.", "Love"),
            ]),
        new(3, Ready.Opener(Chapter.Later), Chapter.Later,
            "We came back, in nineteen ninety eight, when Arthur retired. Same street, would you believe, four doors down from my gran's. I, um, I walk down to the harbour most mornings. The gulls still wake me before the light.",
            [
                new("We came back, in nineteen ninety eight, when Arthur retired.", "Later"),
                new("Same street, would you believe, four doors down from my gran's.", "Later"),
                new("I walk down to the harbour most mornings.", "Later"),
                new("The gulls still wake me before the light.", "Later", null, true),
            ]),
    ];

    public static IReadOnlyList<Said> Saids { get; } = [.. All.Select((t, i) => new Said($"sample{i}", $"sitting{t.Sitting}", i, t.Spoken, t.Asked, null, Check.Passed, new DateOnly(Year, 11, 2 + (t.Sitting - 1) * 7), false))];

    /// <summary>Whether every passage of the sample kept the rule as written. The tests hold it to that: a passage that failed would be shown in the app's own plain tidying.</summary>
    public static bool IsAsWritten { get; private set; } = true;

    public static IReadOnlyList<Sentence> Sentences { get; } = [.. All.SelectMany((t, i) =>
    {
        var held = Faithful.Hold(t.Spoken, t.Tidied, t.About, Year);
        IsAsWritten &= held != null;
        return (held ?? Faithful.Plainly(t.Spoken, t.About, Year)).Select((s, n) => new Sentence($"sample{i}-{n}", $"sample{i}", n, s.Text, s.Span.First, s.Span.Last, s.Chapter, s.Year, s.Place, s.IsQuote, false));
    })];

    public static BookView Book { get; } = Books.Compose(Name, Saids, Sentences, forReader: true);

    public static Source? Trace(string sentenceId) =>
        Sentences.FirstOrDefault(s => s.Id == sentenceId) is { } sentence && Saids.FirstOrDefault(s => s.Id == sentence.SaidId) is { } said ? Books.Trace(sentence, said, said.Asked, forReader: true) : null;

    /// <summary>The sentences that stand alone in the sample, for the first page.</summary>
    public static IReadOnlyList<string> Quotes => [.. Book.Chapters.Where(c => c.Quote != null).Select(c => c.Quote!)];
}
