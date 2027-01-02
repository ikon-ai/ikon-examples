/// <summary>A moment of the dive as numbers, for the pages to draw. The order is that of FIELDS in state.ts.</summary>
public static class Picture
{
    public const int Head = 48;
    public const int PerSpace = 3;
    public const int PerContact = 7;

    public static float[] Of(Dive dive)
    {
        var leg = dive.Leg;
        var storm = dive.Mission.Storm;
        var here = (Space)dive[Control.GoTo];
        var listened = dive.Listened is { } heard ? dive.Contacts.IndexOf(heard) : -1;
        var values = new List<double>(Head + Controls.Count + 4 * PerSpace + 1 + dive.Contacts.Count * PerContact)
        {
            dive.X, dive.Y, dive.Depth, dive.Sink, dive.Heading, dive.Speed, dive.Pitch, dive.Roll, dive.Tanks, dive.Heat, dive.Battery, dive.Air, dive.Integrity, dive.ScramLeft, dive.Supplied, dive.Output, dive.Demand,
            dive.MotorPower, dive.PumpPower, dive.SonarPower, dive.AirPower, dive.Noise, dive.Suspicion, dive.IsHunted ? 1 : 0, dive.PingLeft, dive.SonarLock, dive.RepairsAt, dive.SafeDepth, dive.CrushDepth,
            dive.LegIndex, (int)leg.Kind, leg.X, leg.Y, dive.IsWaypointKnown ? 1 : 0, leg.DepthMin, leg.DepthMax, dive.Held, leg.Seconds, dive.IsStorm && storm != null ? storm.Strength : 0, storm?.From ?? 0,
            dive.Mission.Layer, dive.Mission.Seabed, dive.IsScrubberSpent ? 1 : 0, listened, dive.IsRepairsThere ? 1 : 0, dive.WorstLeak(here)?.Patched ?? 0, dive.Mission.Legs.Count, dive.Mission.Par,
        };
        values.AddRange(dive.Levers);

        for (var i = 0; i < 4; i++)
        {
            values.Add(dive.Water[i]);
            values.Add(dive.Leaks.Where(l => (int)l.Where == i).Sum(l => l.Size));
            values.Add(dive.Fire[i]);
        }

        values.Add(dive.Contacts.Count);

        foreach (var contact in dive.Contacts)
        {
            values.AddRange([(int)contact.Thing.Kind, contact.X, contact.Y, contact.Bearing, contact.Signal, contact.IsNamed ? 1 : 0, contact.Ranged]);
        }

        return [.. values.Select(v => (float)v)];
    }
}
