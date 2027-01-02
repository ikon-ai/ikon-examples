/// <summary>
/// A whole case with its truth. It stays on the server: pages get a <see cref="Screen"/>, and the AI that speaks as a suspect gets only that suspect's <see cref="Story"/>.
/// Suspects, places and times are named by their position in the lists.
/// </summary>
/// <param name="Id">The language and a name, such as "en-cake". It is in the link that shares the case.</param>
/// <param name="Happened">The one line that opens the case. It names the place and the time of the deed.</param>
/// <param name="Picture">Where the drawing of the room is, in the app's public files. Empty when it could not be drawn.</param>
/// <param name="Times">Four moments of the day, in order.</param>
/// <param name="Ending">What really happened, told once the case is solved.</param>
public sealed record Case(string Id, string Language, string Title, string Happened, string Picture, Plot Plot, IReadOnlyList<string> Times, IReadOnlyList<string> Places,
    IReadOnlyList<Suspect> Suspects, IReadOnlyList<Thing> Things, string Ending);

/// <param name="Manner">How they talk, for the AI that speaks as them.</param>
/// <param name="Confession">What they say when their lie is caught. Empty for somebody who doesn't lie.</param>
/// <param name="Offended">What they say when they are named and didn't do it.</param>
public sealed record Suspect(string Name, string Role, Look Look, string Voice, string Manner, string Confession, string Offended);

/// <summary>Something that lies in the room. What it proves is in the plot, at the same position.</summary>
public sealed record Thing(string Name, ThingKind Kind, string Text);

/// <summary>The bones of a case, without a word in them: who was where when, who lies, and what each thing proves.</summary>
/// <param name="Paths">Where each suspect really was, at each time.</param>
/// <param name="Lies">At most one for each suspect. The culprit's is about the time of the deed.</param>
/// <param name="Touchy">For each suspect the time they don't like to be asked about. Honest people have one too, so that nerves alone prove nothing.</param>
public sealed record Plot(int Culprit, int Scene, int Time, int Places, IReadOnlyList<IReadOnlyList<int>> Paths, IReadOnlyList<Lie> Lies, IReadOnlyList<Proof> Proofs, IReadOnlyList<int> Touchy)
{
    public const int Times = 4;

    public int People => Paths.Count;

    public Lie? LieOf(int suspect) => Lies.FirstOrDefault(l => l.Suspect == suspect);

    /// <summary>What a suspect says about one time. They stick to it until their lie is caught, and tell the truth from then on.</summary>
    public Story StoryOf(int suspect, int time, bool isCaught)
    {
        if (!isCaught && LieOf(suspect) is { } lie && lie.Time == time)
        {
            // Somebody who wasn't there can't say who was
            return new Story(suspect, time, lie.Place, []);
        }

        var place = Paths[suspect][time];
        return new Story(suspect, time, place, [.. Enumerable.Range(0, People).Where(p => p != suspect && Paths[p][time] == place)]);
    }
}

/// <param name="Place">Where they say they were.</param>
public sealed record Lie(int Suspect, int Time, int Place);

/// <summary>What a thing proves: that somebody was in a place at a time, or that nobody was.</summary>
public sealed record Proof(int Time, int Place, int? Who);

/// <summary>What somebody says about one time: where they were, and everybody else who was there.</summary>
public sealed record Story(int Suspect, int Time, int Place, IReadOnlyList<int> With);

/// <summary>What can lie in the room. Each has a drawing in frontend-node/src/lib/alibi/things.tsx.</summary>
public enum ThingKind
{
    Note, Photo, Ticket, Receipt, Key, Boot, Glove, Hat, Umbrella, Watch, Cup, Spoon, Book, Bucket, Feather, Flower, Bag, Camera, Bell, Paintbrush, Bottle, Scarf,
}
