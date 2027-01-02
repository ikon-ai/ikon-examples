/// <summary>Kept rooms store the number, so a new one goes last. The same holds for Ground and Goods.</summary>
public enum Premises
{
    Kiosk,
    Stall,
    Truck,
    Shop,
    Salon,
    Studio,
    Workshop,
    Camp,
    House,
    Lighthouse,
    Hall,
    Boat,
    Outdoors,
    Cabins,
}

public enum Ground
{
    Street,
    Beach,
    Park,
    Forest,
    Harbour,
    Square,
    Island,
    Mountain,
    Water,
}

public enum Goods
{
    IceCream,
    Coffee,
    Food,
    Bread,
    Flowers,
    Bag,
    Parcel,
    Bicycle,
    Haircut,
    Mat,
    Suitcase,
    Drink,
    Papers,
}

/// <summary>What a business looks like. It never changes a number.</summary>
/// <param name="Awning">With Wall: one of the colours in frontend-node/src/lib/place/look.ts.</param>
public sealed record Look(Premises Premises, Ground Ground, Goods Goods, int Awning, int Wall)
{
    public const int Colours = 8;

    /// <summary>The premises that a kind of business can be shown in. The first one says least about what it is, and stands in when none is given.</summary>
    public static IReadOnlyList<Premises> For(Mode mode) => mode switch
    {
        Mode.Classes => [Premises.Studio, Premises.Hall, Premises.Boat, Premises.Outdoors],
        Mode.Stays => [Premises.House, Premises.Camp, Premises.Cabins, Premises.Lighthouse],
        Mode.Orders => [Premises.Workshop],
        _ => [Premises.Shop, Premises.Kiosk, Premises.Stall, Premises.Truck, Premises.Salon],
    };

    /// <param name="trade">Some things say what is sold and belong to one trade: mats to exercise, and mirrors and a striped pole to a barber.</param>
    public Look Fit(Mode mode, Trade trade = Trade.Other)
    {
        var premises = For(mode).Contains(Premises) ? Premises : For(mode)[0];
        return this with
        {
            Premises = premises,

            // Only a boat floats
            Ground = premises == Premises.Boat ? Ground.Water : Ground == Ground.Water || !Enum.IsDefined(Ground) ? Ground.Harbour : Ground,
            Goods = Goods switch
            {
                Goods.Mat when premises != Premises.Studio || trade is not (Trade.YogaStudio or Trade.Gym) => Goods.Bag,
                Goods.Haircut when trade != Trade.Hairdresser => Goods.Bag,
                _ => Enum.IsDefined(Goods) ? Goods : Goods.Bag,
            },
            Awning = (Awning % Colours + Colours) % Colours,
            Wall = (Wall % Colours + Colours) % Colours,
        };
    }
}
