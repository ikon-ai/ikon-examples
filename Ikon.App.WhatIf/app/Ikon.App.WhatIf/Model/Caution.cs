/// <summary>
/// How many customers a small business may be guessed to have. Somebody who plans one is harmed more by a flattering guess than by a careful one,
/// so a guess above these is lowered. What the person said, or sets on a card, is never touched.
/// </summary>
public static class Caution
{
    /// <summary>How far above the guess the best case may lie.</summary>
    private const double Best = 1.4;

    /// <summary>The share of the places in a group, or of the beds in a season, that is taken.</summary>
    private const double FewestTaken = 0.25, MostTaken = 0.55;

    private const double MostItems = 1.3, MostSessions = 2;

    /// <summary>Customers who buy on an ordinary day, for each person at work.</summary>
    private static (double Few, double Many) Buyers(Trade trade, Mode mode) => trade switch
    {
        Trade.IceCreamKiosk => (30, 85),
        Trade.Bakery or Trade.Grocery => (20, 50),
        Trade.Cafe => (15, 40),
        Trade.FoodTruck => (12, 35),
        Trade.Bar or Trade.Butcher or Trade.Museum => (10, 28),
        Trade.Restaurant or Trade.Laundry => (7, 18),
        Trade.Bookshop or Trade.GiftShop => (7, 18),
        Trade.Florist or Trade.ClothesShop or Trade.EquipmentRental => (4, 11),
        Trade.OnlineShop => (3, 12),
        Trade.Hairdresser => (4, 10),
        Trade.BeautySalon or Trade.Tailor or Trade.PhoneRepair => (2, 6),
        Trade.MassageTherapist or Trade.PetGrooming or Trade.BicycleRepair => (2, 4),
        Trade.CarRepair or Trade.Cleaning or Trade.Gardener => (1, 2.5),
        Trade.Photographer or Trade.Accountant or Trade.Translator => (0.5, 1.5),
        Trade.Consultant or Trade.GraphicDesigner or Trade.SoftwareDeveloper or Trade.Carpenter => (0.3, 0.8),
        _ => mode == Mode.Orders ? (1, 5) : (6, 18),
    };

    /// <summary>What one customer buys at most, where a full basket is usual.</summary>
    private static double Basket(Trade trade) => trade switch
    {
        Trade.Grocery => 5,
        Trade.Bakery or Trade.Butcher or Trade.Restaurant or Trade.OnlineShop => 2,
        _ => MostItems,
    };

    /// <summary>Lowers the guesses that flatter.</summary>
    public static void Apply(Dictionary<Dial, Assumption> dials, Mode mode, Trade trade)
    {
        Cap(Dial.Items, 1, Basket(trade));
        Cap(Dial.Sessions, 1, MostSessions);
        var places = dials.GetValueOrDefault(Dial.Places)?.Value ?? 0;
        var (few, many) = mode switch
        {
            Mode.Classes => (places * FewestTaken, places * MostTaken),
            Mode.Stays => (places * FewestTaken / dials[Dial.StayLength].Value, places * MostTaken / dials[Dial.StayLength].Value),
            _ => (Buyers(trade, mode).Few * Hands(), Buyers(trade, mode).Many * Hands()),
        };
        Cap(Dial.Visitors, few, many);

        double Hands() => Math.Max(1, dials[Dial.Staff].Value - dials[Dial.PartTime].Value / 2);

        void Cap(Dial dial, double low, double most)
        {
            if (dials.GetValueOrDefault(dial) is not { Basis: Basis.Guess } guess)
            {
                return;
            }

            // Rounding must not lift it over the limit again
            var (step, least) = (Dials.Of(dial, mode).Step, Dials.Of(dial, mode).Least);
            var value = Math.Max(least, Math.Min(guess.Value, Math.Floor(most / step + 1e-9) * step));
            var worst = guess.Value > most ? Math.Min(guess.Low, low) : guess.Low;
            dials[dial] = Assumption.Guess(value, Math.Max(least, Math.Min(worst, value)), Math.Max(value, Math.Min(guess.High, value * Best)));
        }
    }
}
