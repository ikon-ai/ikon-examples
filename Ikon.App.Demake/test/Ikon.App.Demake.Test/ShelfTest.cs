using Ikon.App.Demake;

namespace Ikon.App.Demake.Test;

public class ShelfTest
{
    public static TheoryData<string> Games => new(BuiltIn.Ids);

    /// <summary>
    /// A game builds its tiles, colours and surfaces in its constructor, so a wrong colour or a
    /// name that does not exist fails only when it starts. The boot test also plays it twice for
    /// five seconds and compares the two runs.
    /// </summary>
    [Theory]
    [MemberData(nameof(Games))]
    public void EveryGameOnTheShelfBootsAndRepeatsItself(string id)
    {
        var shelf = BuiltIn.Ids.Select(name => new CartSlot(name, name.ToUpperInvariant(), "", 0, "")).ToList();

        CartForge.BootTest(() => BuiltIn.Create(id)!, shelf);
    }

    [Theory]
    [MemberData(nameof(Games))]
    public void AGameReportsTheIdItIsListedUnder(string id)
    {
        // Saves and scores are stored under the listed id
        Assert.Equal(id, BuiltIn.Create(id)!.Id);
    }
}
