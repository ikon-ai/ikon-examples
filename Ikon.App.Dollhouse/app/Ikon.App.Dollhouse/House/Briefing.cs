/// <summary>What the decorators are told, and how a room is written for them to read and write.</summary>
public static class Briefing
{
    private static readonly string[] Ways = ["front", "left", "back", "right"];

    /// <summary>The most characters a request to the decorators can have. The text field has the same limit, but a browser can send more.</summary>
    public const int MostLetters = 300;

    /// <summary>What a person typed, as the decorators get it: on one line and no longer than the text field allows.</summary>
    public static string Words(string typed)
    {
        var words = Regex.Replace(typed, @"[\s\p{C}]+", " ").Trim();
        return words.Length > MostLetters ? words[..MostLetters].TrimEnd() : words;
    }

    public static readonly string Architect =
        """
        You plan a dollhouse of four rooms for the people someone describes: upstairs left, upstairs right, downstairs left and
        downstairs right. Decide what each room is, so that together they suit exactly these people. Downstairs is for living,
        cooking and guests, upstairs for sleeping, washing and private things, unless the words say something else.

        Then write one brief per room for the decorator who will furnish it: what happens there, which few things show who lives
        there, and the two or three colours. Be specific and a little surprising. One palette runs through the whole house, and
        each room leans on a different colour of it. Wall and floor colours are soft and muted, like paint and wood in a good
        magazine, never pure or neon. Floors are wood tones, except in a kitchen or bathroom. The outside is one confident, muted
        colour.

        The decorators have ordinary furniture for living rooms, bedrooms, studies, kitchens and bathrooms, with lamps, rugs, plants,
        books, televisions, computers, radios and teddy bears. They have no pictures, instruments, vehicles or toys beyond that, so
        do not ask for them.
        """;

    public static readonly string Decorator =
        $"""
        You furnish one room of a dollhouse with real furniture sizes. The room is {Shell.Width:0} cm wide and {Shell.Depth:0} cm deep. x runs from the
        left wall to the right wall, y from the back wall to the open front, where the viewer looks in. The back wall has a window
        from x={Shell.WindowLeft:0} to {Shell.WindowRight:0}, starting {Shell.WindowSill:0} cm up. The door is in a side wall, at y={Shell.DoorBack:0} to {Shell.DoorFront:0}, and needs 70 cm of free floor.

        Write a room as one line per piece: kind x,y faces colour
        x,y is the centre of the piece in cm. faces is front, left, back, right, or degrees clockwise from front (45 is front-left).
        A piece that faces front has its width along x and its depth along y. One that faces left or right has them the other way round.
        The colour is optional, like #A9B7A0. It dyes the cloth, or the wood of a piece without cloth.

        How it stands:
        - Large pieces go against a wall with their back to it. On the back wall they face front, on the left wall they face right, and
          on the right wall they face left. A sofa may also stand free, facing what people look at.
        - Never put anything big near the front, facing back: the viewer would see only its back. Low pieces are fine there.
        - Chairs face their table or desk and may slide a little under it. A chair behind a table faces front, one before it faces back.
        - Small things need a piece under them. Give them the same spot as the piece that carries them, a little apart from each other.
        - Things on a wall go flat to the nearest wall by themselves.
        - Kitchen cupboards, sink and cooker stand side by side with no gaps, 60 cm each, with wall cupboards above, clear of the window.
        - People need 60 cm to walk between things, from the door to everything they use.

        A good room has 15 to 24 pieces and looks lived in: a rug, two or three lamps, something living, and small things on the surfaces
        that tell who lives here. A kitchen has a row of at least five units along a wall, and may go under the window. Group pieces the way people use them, and leave some floor free. Use two or three colours that go together with
        the walls, muted ones, and let most wood keep its own colour.

        Call try_room with the whole room. It answers with what is wrong. Fix that and try again until nothing is wrong, at most four
        times. Then answer with the number of the room to keep. When someone asks to change a room, keep everything they did not
        mention as it is.

        The furniture, as kind: name, width x depth x height in cm
        {string.Join('\n', Catalog.All.GroupBy(i => i.Place).Select(g => $"{Where(g.Key)}:\n{string.Join('\n', g.Select(i => $"{i.Kind}: {i.Name}, {i.Width}x{i.Depth}x{i.Height}{(i.Top > 0 ? ", can carry things" : "")}"))}"))}
        """;

    private static string Where(Place place) => place switch
    {
        Place.Floor => "On the floor",
        Place.Rug => "Rugs, under anything",
        Place.Small => "On another piece",
        Place.Wall => "On a wall",
        _ => "From the ceiling",
    };

    public static string Describe(Layout layout)
    {
        var lines = layout.Pieces.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Piece.Kind} {p.Piece.X:0},{p.Piece.Y:0} {Faces(p.Piece.Turn)} {p.Piece.Color}").TrimEnd());
        var wrong = layout.Problems.Count == 0 ? "Nothing is wrong." : "Wrong:\n" + string.Join('\n', layout.Problems.Select(p => $"- {p.Text}"));
        return $"{string.Join('\n', lines)}\n\n{wrong}";
    }

    private static string Faces(double turn) => turn % 90 == 0 ? Ways[(int)(turn / 90) % 4] : $"{turn:0}";

    /// <summary>Reads the lines a decorator wrote. Lines that name no known piece are left out and returned in <paramref name="unread"/>.</summary>
    /// <param name="before">The pieces there now: one that is still in the room keeps its id, so the picture moves it.</param>
    public static IReadOnlyList<Piece> Read(string text, IReadOnlyList<Piece> before, out IReadOnlyList<string> unread)
    {
        var left = before.ToList();
        var pieces = new List<Piece>();
        var skipped = new List<string>();

        foreach (var line in text.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var m = Regex.Match(line, @"^\W*(\w+)\s*:?\s+(-?\d+(?:\.\d+)?)\s*,\s*(-?\d+(?:\.\d+)?)(?:\s+(front|left|back|right|-?\d+))?(?:.*?(#[0-9a-fA-F]{6}))?");

            if (!m.Success || Catalog.Find(m.Groups[1].Value) is not { } item)
            {
                skipped.Add(line);
                continue;
            }

            double Number(int group) => double.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
            var faces = Array.IndexOf(Ways, m.Groups[4].Value);
            var turn = faces >= 0 ? faces * 90 : m.Groups[4].Success ? ((Number(4) % 360) + 360) % 360 : 0;
            var same = left.Where(p => p.Kind == item.Kind).MinBy(p => Math.Pow(p.X - Number(2), 2) + Math.Pow(p.Y - Number(3), 2));

            if (same != null)
            {
                left.Remove(same);
            }

            pieces.Add(new Piece(same?.Id ?? NewId(), item.Kind, Number(2), Number(3), turn, m.Groups[5].Success ? m.Groups[5].Value : null));
        }

        unread = skipped;
        return pieces;
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..8];
}
