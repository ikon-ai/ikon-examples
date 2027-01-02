/// <summary>What the captain's AI is told about the boat. The brief may say that there is a patrol boat, a wreck or rocks, but nothing says which contact is which.</summary>
public static class Facts
{
    private static string N(double value) => Math.Round(value).ToString(CultureInfo.InvariantCulture);

    public static string Of(Dive dive)
    {
        var leg = dive.Leg;
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Mission: {dive.Mission.Brief}");
        text.AppendLine(leg.Kind switch
        {
            LegKind.Transit => $"Now: under way to the next point, ordered depth {N(leg.DepthMin)} to {N(leg.DepthMax)} metres.",
            LegKind.Hold => dive.IsWaypointKnown ? $"Now: hover beside the wreck at {N(leg.DepthMin)} to {N(leg.DepthMax)} metres." : "Now: the wreck is somewhere ahead, and sonar has not found it yet.",
            LegKind.Snorkel => "Now: stay on the surface so that the diesel can charge the battery.",
            _ => "Now: the job is done, and the boat should surface.",
        });
        text.AppendLine(CultureInfo.InvariantCulture, $"Depth {N(dive.Depth)} metres (safe down to {N(dive.SafeDepth)}), heading {N(dive.Heading)}, speed {N(dive.Speed)} knots.");
        text.AppendLine(CultureInfo.InvariantCulture, $"Reactor heat {N(dive.Heat)} of 100{(dive.ScramLeft > 0 ? ", tripped" : "")}, battery {N(dive.Battery)} percent, air {N(dive.Air)} percent oxygen{(dive.IsScrubberSpent ? ", scrubbers spent" : "")}.");

        for (var i = 0; i < 4; i++)
        {
            var space = Captain.NameOf((Space)i);

            if (dive.Fire[i] > 0)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"Fire in the {space}.");
            }

            if (dive.WorstLeak((Space)i) != null || dive.Water[i] > 0.05)
            {
                text.AppendLine(CultureInfo.InvariantCulture, $"The {space} is {N(dive.Water[i] * 10)}0 percent full of water{(dive.WorstLeak((Space)i) != null ? " and leaking" : "")}.");
            }
        }

        foreach (var contact in dive.Contacts.Where(c => c.IsNamed))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Sonar has named {Captain.OneOf(contact.Thing.Kind)}.");
        }

        if (dive.Contacts.Any(c => c is { IsNamed: false, Signal: > 0 }))
        {
            text.AppendLine("Sonar can hear something that nobody has named yet. You do not know what it is.");
        }

        if (dive.IsHunted)
        {
            text.AppendLine("A patrol boat is hunting the boat with depth charges.");
        }

        if (dive.IsStorm)
        {
            text.AppendLine("There is a storm on the surface.");
        }

        var orders = Captain.Orders(dive).Take(4).Select(o => $"{o.To}: {Captain.Ready(o, new Random(1))}");
        text.AppendLine("What you want from the crew now, most urgent first:");
        text.AppendLine(string.Join("\n", orders.DefaultIfEmpty("Nothing. All is well.")));
        return text.ToString();
    }
}
