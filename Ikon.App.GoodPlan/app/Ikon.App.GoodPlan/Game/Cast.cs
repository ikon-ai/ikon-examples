/// <summary>The characters a player can be without describing one. Their pictures are in public/cast.</summary>
public static class Cast
{
    /// <param name="Name">What a player is called until they write a name.</param>
    public sealed record Member(string Id, string Name, string Look)
    {
        public Hero Hero => new(Look, $"cast/{Id}.jpg", $"/cast/{Id}.jpg");
    }

    public static IReadOnlyList<Member> All { get; } =
    [
        new("captain", "Old Barnacle", "a very small old sea captain with a huge orange beard, a teal raincoat and yellow rubber boots"),
        new("gran", "Gran Dot", "a sporty grandmother with dark brown skin, a big white bun, huge round glasses and a tomato red tracksuit"),
        new("baker", "Crumb", "a long thin baker with light brown skin, a curly black moustache, a very tall white hat and a yellow apron"),
        new("penguin", "Pim", "a grumpy penguin in a long yellow knitted scarf"),
        new("librarian", "Bram", "an enormous muscular librarian with a bald head, tiny reading glasses, a teal cardigan and red slippers"),
        new("kettle", "Hob", "a small round robot built from a red tea kettle, with a spout for a nose and thin teal legs"),
        new("gardener", "Fern", "a gardener with brown skin and long black braids in a fast red wheelchair, with a straw hat full of sunflowers and teal dungarees"),
        new("knight", "Sir Clank", "a knight in pale blue armour one size too big, with a long red feather on the helmet and rosy cheeks"),
    ];

    /// <summary>A character that nobody in the room plays yet, as long as there are enough characters.</summary>
    public static Member Pick(IReadOnlyCollection<string> taken, Random random)
    {
        var free = All.Where(m => !taken.Contains(m.Hero.Path)).ToArray();
        return random.GetItems(free.Length > 0 ? free : [.. All], 1)[0];
    }
}
