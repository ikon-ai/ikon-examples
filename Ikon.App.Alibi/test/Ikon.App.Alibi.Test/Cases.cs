/// <summary>A small case written by hand, so that a test can say what should come of it.</summary>
/// <remarks>
/// The deed: Pantry at 2:00, by Bruno, who says Pond. Ada really was at the Pond then, alone, and says Library. Cleo was in the Library, alone.
/// So Cleo's story catches Ada, and Ada's confession catches Bruno. The note at the Greenhouse door isn't about that time.
/// </remarks>
internal static class Cases
{
    public const int Ada = 0, Bruno = 1, Cleo = 2;
    public const int Pantry = 0, Pond = 1, Library = 2, Greenhouse = 3;
    public const int Deed = 1;

    public static readonly IReadOnlySet<int> Nobody = new HashSet<int>();

    public static Plot Plot { get; } = new(Bruno, Pantry, Deed, 4,
        [[Greenhouse, Pond, Pantry, Library], [Greenhouse, Pantry, Library, Pond], [Pantry, Library, Library, Greenhouse]],
        [new Lie(Bruno, Deed, Pond), new Lie(Ada, Deed, Library)],
        [new Proof(0, Pond, null), new Proof(Deed, Library, Cleo), new Proof(3, Pond, Bruno)],
        [Deed, Deed, 2]);

    private static Look Look { get; } = new(Body.Tall, Skin.Peach, Hair.Bun, HairColor.Grey, Hat.None, Glasses.Round, FacialHair.None, Outfit.Dress, Cloth.Teal, Cloth.Cream);

    public static Case Case { get; } = new("test", "en", "The Missing Middle", "Somebody ate the middle of the cake in the pantry at 2:00.", "", Plot, ["1:30", "2:00", "2:30", "3:00"], ["Pantry", "Pond", "Library", "Greenhouse"],
        [
            new Suspect("Ada", "the aunt", Look, "Lily", "", "I was at the pond at 2:00, teaching a duck to bow.", "Me?"),
            new Suspect("Bruno", "the baker", Look, "Bill", "", "Fine, I was in the pantry at 2:00.", "Never."),
            new Suspect("Cleo", "the cellist", Look, "Aria", "", "", "How rude."),
        ],
        [new Thing("Door note", ThingKind.Note, "Pond path shut, nobody at the pond at 1:30."), new Thing("Library card", ThingKind.Ticket, "Library, 2:00, Cleo."), new Thing("Photo", ThingKind.Photo, "Bruno by the pond at 3:00.")],
        "Bruno wanted to know whether the middle was the best part.");
}
