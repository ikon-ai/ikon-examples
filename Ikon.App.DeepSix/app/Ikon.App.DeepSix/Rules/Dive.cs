/// <summary>A hole in the hull of one compartment.</summary>
public sealed class Leak(Space where, double size)
{
    public Space Where { get; } = where;

    public double Size { get; } = size;

    /// <summary>How much of the patch is on, 0 to 1.</summary>
    public double Patched { get; set; }
}

/// <summary>Something in the sea as the dive knows it.</summary>
public sealed class Contact(Thing thing)
{
    public Thing Thing { get; } = thing;

    public double X { get; set; } = thing.X;

    public double Y { get; set; } = thing.Y;

    public bool IsNamed { get; set; }

    /// <summary>Seconds for which a ping still shows where it is.</summary>
    public double Ranged { get; set; }

    /// <summary>How well the hydrophones hear it. Above 0 it can be heard.</summary>
    public double Signal { get; set; }

    public double Bearing { get; set; }

    public double Range { get; set; }

    public bool IsOutbound { get; set; } = true;
}

/// <summary>
/// One dive of the boat. Everything that is true about it is decided here, 20 steps a second, with no clock of its own and no random source but the seed.
/// The numbers to tune are in Feel.
/// </summary>
public sealed class Dive
{
    public const double Dt = 0.05;

    public static class Feel
    {
        public const double TopKnots = 12;
        public const double MotorPower = 60;
        public const double PumpPower = 25;
        public const double SonarPower = 10;
        public const double AirPower = 15;
        public const double BatteryPower = 40;
        public const double SafeDepth = 200;
        public const double CrushDepth = 320;
        public const double ScramHeat = 100;
        public const double ScramSeconds = 22;
        public const double ReachOfLeg = 90;
        public const double ReachOfHold = 160;
        public const double WaterWeight = 0.28;
        public const double LeakFlow = 0.008;
        public const double PumpFlow = 0.03;
        public const double CrankStroke = 0.012;
        public const double ThinAir = 10;
        public const double HearsAt = 30;
        public const double LayerHush = 12;
        public const double ChargeReach = 260;

        // Seconds between two depth charges, and how often one holes the hull. With 7 and 1 a careless crew never got past a patrol boat
        public const double ChargeEvery = 11;
        public const double ChargeHoles = 0.5;

        // How much faster than on its beat a patrol boat comes after what it has heard
        public const double HuntPace = 1.2;

        // After the mission's time plus this, the dive is called off wherever the boat is, so that every dive ends
        public const double Overtime = 180;
    }

    // How loud each Kind is. With the hydrophones at full power a patrol boat is heard from two kilometres, and a wreck from half of one
    private static readonly double[] Sources = [30, 24, 12, 14];

    private readonly Random _random;
    private readonly List<Happening> _events = [];
    private readonly bool[] _sprung;
    private double _groanAt;
    private double _chargeAt;
    private double _crankAt = -1;
    private double _pingAt = -100;
    private double _held;
    private bool _isStormOn;

    public Dive(Mission mission, int seed)
    {
        Mission = mission;
        _random = new Random(seed);
        _sprung = new bool[mission.Hazards.Count];
        Contacts = [.. mission.Things.Select(t => new Contact(t))];
        (Depth, Battery, Air) = (mission.StartDepth, mission.StartBattery, mission.StartAir);
        Heading = mission.Legs.Count > 0 ? Angles.Bearing(0, 0, mission.Legs[0].X, mission.Legs[0].Y) : 0;
        Set(Control.Telegraph, 2);
        Set(Control.Rods, 0.5);
        Set(Control.Motors, 1);
        Set(Control.Hydrophones, 1);
        Set(Control.Air, 0.6);
        Set(Control.Bearing, Heading);
        Set(Control.GoTo, (int)Space.Aft);
        Set(Control.PumpAt, (int)Space.Aft);
        Speed = 5;
        RepairsAt = (int)Space.Aft;
        Listen();
    }

    public Mission Mission { get; }

    public double Time { get; private set; }

    public Ending Ending { get; private set; }

    public int LegIndex { get; private set; }

    public Leg Leg => Mission.Legs[Math.Min(LegIndex, Mission.Legs.Count - 1)];

    /// <summary>What the hands have set, by Control.</summary>
    public double[] Levers { get; } = new double[Controls.Count];

    public double X { get; private set; }

    public double Y { get; private set; }

    public double Depth { get; private set; }

    /// <summary>Metres a second, down is positive.</summary>
    public double Sink { get; private set; }

    public double Heading { get; private set; }

    public double Speed { get; private set; }

    /// <summary>Degrees, bow up is positive.</summary>
    public double Pitch { get; private set; }

    public double Roll { get; private set; }

    /// <summary>How full the ballast tanks are. At 0.5 a dry boat neither rises nor sinks.</summary>
    public double Tanks { get; private set; } = 0.5;

    public double Heat { get; private set; } = 40;

    public double Battery { get; private set; }

    public double Air { get; private set; }

    public double Integrity { get; private set; } = 1;

    public double ScramLeft { get; private set; }

    /// <summary>What the consumers ask for together, and how much of it they get, 0 to 1.</summary>
    public double Demand { get; private set; }

    public double Supplied { get; private set; } = 1;

    public double Output { get; private set; }

    public double MotorPower { get; private set; }

    public double PumpPower { get; private set; }

    public double SonarPower { get; private set; }

    public double AirPower { get; private set; }

    public double[] Water { get; } = new double[4];

    public double[] Fire { get; } = new double[4];

    public List<Leak> Leaks { get; } = [];

    public List<Contact> Contacts { get; }

    public double Noise { get; private set; }

    /// <summary>How sure the patrol is that somebody is down here, 0 to 1.2. From 1 it hunts.</summary>
    public double Suspicion { get; private set; }

    public bool IsHunted { get; private set; }

    public double PingLeft { get; private set; }

    /// <summary>Seconds for which a wrong name keeps the operator from naming again.</summary>
    public double SonarLock { get; private set; }

    /// <summary>Where the repairs hand is, 0 (bow) to 3 (aft), on the way to the compartment of Control.GoTo.</summary>
    public double RepairsAt { get; private set; }

    public double SafeDepth => Feel.SafeDepth * Integrity;

    public double CrushDepth => Feel.CrushDepth * Integrity;

    /// <summary>How long the boat has done what the leg asks for.</summary>
    public double Held => _held;

    public bool IsStorm => _isStormOn;

    public bool IsScrubberSpent => Time > Mission.Par + 60;

    public double this[Control control] => Levers[(int)control];

    /// <summary>Whether the helm knows where the leg's point is. The wreck is only somewhere ahead until sonar has named it.</summary>
    public bool IsWaypointKnown => Leg.Kind != LegKind.Hold || !Contacts.Any(c => c.Thing.Kind == Kind.Wreck) || Contacts.Any(c => c is { Thing.Kind: Kind.Wreck, IsNamed: true });

    public double WaterIn(Space space) => Water[(int)space];

    public bool IsRepairsThere => Math.Abs(RepairsAt - this[Control.GoTo]) < 0.05;

    public Leak? WorstLeak(Space space) => Leaks.Where(l => l.Where == space).MaxBy(l => l.Size);

    /// <summary>A hand moves something. What is out of range is brought into it, and what is not a number is ignored.</summary>
    public void Set(Control control, double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return;
        }

        switch (control)
        {
            case Control.Planes or Control.Ballast or Control.Rudder:
                Levers[(int)control] = Math.Clamp(value, -1, 1);
                break;

            case Control.Telegraph:
                Levers[(int)control] = Math.Clamp(Math.Round(value), 0, 4);
                break;

            case Control.Bearing:
                Levers[(int)control] = Angles.Wrap(value);
                break;

            case Control.GoTo or Control.PumpAt:
                Levers[(int)control] = Math.Clamp(Math.Round(value), 0, 3);
                break;

            case Control.Vent or Control.Patch or Control.Douse:
                Levers[(int)control] = value > 0.5 ? 1 : 0;
                break;

            case Control.Name:
                Name((int)Math.Round(value));
                break;

            case Control.Ping:
                Ping();
                break;

            case Control.Crank:
                Crank();
                break;

            default:
                Levers[(int)control] = Math.Clamp(value, 0, 1);
                break;
        }
    }

    public IReadOnlyList<Happening> Step()
    {
        if (Ending != Ending.None)
        {
            return [];
        }

        Time += Dt;
        Break();
        Power();
        Warm();
        Move();
        Weather();
        Strain();
        Flood();
        Burn();
        Breathe();
        Sound();
        Listen();
        Patrol();
        Travel();

        if (Time >= Mission.Par + Feel.Overtime)
        {
            End(Ending.OutOfTime);
        }

        if (_events.Count == 0)
        {
            return [];
        }

        // This step also returns what a hand did since the step before
        Happening[] told = [.. _events];
        _events.Clear();
        return told;
    }

    private void Tell(What what, int where = 0, double value = 0) => _events.Add(new Happening(what, where, value));

    private void End(Ending ending)
    {
        if (Ending == Ending.None)
        {
            Ending = ending;
            Tell(What.Ended, (int)ending);
        }
    }

    private void Break()
    {
        for (var i = 0; i < Mission.Hazards.Count; i++)
        {
            var hazard = Mission.Hazards[i];

            if (_sprung[i] || Time < hazard.At)
            {
                continue;
            }

            _sprung[i] = true;

            switch (hazard.Kind)
            {
                case HazardKind.Leak:
                    Spring(hazard.Where, hazard.Size);
                    break;

                case HazardKind.Fire:
                    Ignite(hazard.Where, 0.25 + hazard.Size * 0.3);
                    break;

                case HazardKind.Surge:
                    Heat = Math.Min(Feel.ScramHeat - 4, Heat + 20 + hazard.Size * 30);
                    break;
            }
        }
    }

    private void Spring(Space where, double size)
    {
        var leak = new Leak(where, Math.Clamp(size, 0.1, 1));
        Leaks.Add(leak);

        // The size as the leak has it, which the log knows the leak by when it is patched
        Tell(What.LeakSprung, (int)where, leak.Size);
    }

    private void Ignite(Space where, double size)
    {
        if (Fire[(int)where] <= 0 && Water[(int)where] < 0.6)
        {
            Fire[(int)where] = size;
            Tell(What.FireStarted, (int)where);
        }
    }

    private void Power()
    {
        var wasScram = ScramLeft > 0;
        ScramLeft = Math.Max(0, ScramLeft - Dt);

        if (wasScram && ScramLeft <= 0)
        {
            Tell(What.ScramOver);
        }

        var cap = Mission.ReactorCap * (1 - 0.7 * WaterIn(Space.Reactor)) * (1 - 0.4 * Fire[(int)Space.Reactor]);
        Output = ScramLeft > 0 ? 0 : this[Control.Rods] * 100 * cap;
        var ordered = this[Control.Telegraph] / 4;
        var motors = Math.Min(this[Control.Motors], ordered * ordered) * Feel.MotorPower;
        var pumps = WaterIn((Space)this[Control.PumpAt]) > 0 ? this[Control.Pumps] * Feel.PumpPower : 0;
        var sonar = this[Control.Hydrophones] * Feel.SonarPower;
        var air = this[Control.Air] * Feel.AirPower;
        Demand = motors + pumps + sonar + air;
        var fromBattery = Battery > 0 ? Math.Clamp(Demand - Output, 0, Feel.BatteryPower) : 0;
        Supplied = Demand <= 0 ? 1 : Math.Min(1, (Output + fromBattery) / Demand);
        Battery = Math.Clamp(Battery - fromBattery * Dt / 60 + Math.Max(0, Output - Demand) * Dt / 90, 0, 100);

        // On the surface the diesel runs
        if (Depth < 3)
        {
            Battery = Math.Min(100, Battery + 0.8 * Dt);
        }

        (MotorPower, PumpPower, SonarPower, AirPower) = (motors * Supplied, pumps * Supplied, sonar * Supplied, air * Supplied);
    }

    private void Warm()
    {
        var rods = ScramLeft > 0 ? 0 : this[Control.Rods];
        Heat += (3.2 * rods * rods - 0.75 - 0.02 * (Heat - 20) - (this[Control.Vent] > 0 ? 2.2 : 0) + Fire[(int)Space.Reactor] * 0.8) * Dt;
        Heat = Math.Max(15, Heat);

        if (Heat >= Feel.ScramHeat && ScramLeft <= 0)
        {
            ScramLeft = Feel.ScramSeconds;
            Heat = Feel.ScramHeat - 12;
            Tell(What.Scram);
        }
    }

    private void Move()
    {
        var top = Feel.TopKnots * Math.Sqrt(MotorPower / Feel.MotorPower);
        Speed += Math.Clamp(top - Speed, -0.8 * Dt, 0.5 * Dt);
        var grip = 1 - 0.6 * WaterIn(Space.Control);
        Heading = Angles.Wrap(Heading + this[Control.Rudder] * grip * 3.5 * Math.Clamp(Speed / 6, 0.15, 1.3) * Dt);
        var metres = Speed * 0.5144;
        var radians = Heading * Math.PI / 180;
        var level = Math.Cos(Pitch * Math.PI / 180);
        X += Math.Sin(radians) * metres * level * Dt;
        Y += Math.Cos(radians) * metres * level * Dt;

        Tanks = Math.Clamp(Tanks + this[Control.Ballast] * 0.07 * Dt, 0, 1);
        var lift = (0.5 - Tanks) * 2 - (Water[0] + Water[1] + Water[2] + Water[3]) * Feel.WaterWeight;
        var bowHeavy = (Water[0] + 0.5 * Water[1] - 0.5 * Water[2] - Water[3]) * 10;
        var wanted = this[Control.Planes] * grip * 14 * Math.Clamp(Speed / 5, 0, 1) - bowHeavy;
        Pitch += Math.Clamp(wanted - Pitch, -6 * Dt, 6 * Dt);
        var sink = -lift * 1.6 - metres * Math.Sin(Pitch * Math.PI / 180);
        Sink += Math.Clamp(sink - Sink, -0.6 * Dt, 0.6 * Dt);
        Depth += Sink * Dt;

        if (Depth <= 0)
        {
            (Depth, Sink) = (0, Math.Max(0, Sink));
        }

        if (Depth >= Mission.Seabed)
        {
            if (Sink > 1)
            {
                Integrity -= 0.1;
                Spring(Space.Bow, 0.4);
                Tell(What.BottomHit);
            }

            (Depth, Sink) = (Mission.Seabed, 0);
        }

        foreach (var rocks in Contacts)
        {
            if (rocks.Thing.Kind != Kind.Rocks || rocks.Range >= 45 || Depth <= rocks.Thing.Top)
            {
                continue;
            }

            // Pushed back out of the rocks, so that one touch is one hit
            var away = Angles.Bearing(rocks.X, rocks.Y, X, Y) * Math.PI / 180;
            (X, Y, Speed) = (rocks.X + Math.Sin(away) * 60, rocks.Y + Math.Cos(away) * 60, 0);
            Integrity -= 0.08;
            Spring(Space.Bow, 0.45);
            Tell(What.RockHit);
        }
    }

    private void Weather()
    {
        var isOn = Mission.Storm is { } s && LegIndex >= s.FromLeg && LegIndex <= s.ToLeg;

        if (isOn != _isStormOn)
        {
            _isStormOn = isOn;
            Tell(isOn ? What.StormBegan : What.StormOver);
        }

        if (Mission.Storm is not { } storm || !isOn || Depth > 20)
        {
            Roll *= 1 - 2 * Dt;
            return;
        }

        var near = 1 - Depth / 20;
        var beam = Math.Abs(Math.Sin((Heading - storm.From) * Math.PI / 180));
        Roll = storm.Strength * near * (8 + 22 * beam) * Math.Sin(Time * 1.1);

        // On the surface, water comes down the hatch, and far more with the waves on the beam
        if (Depth < 3)
        {
            Water[(int)Space.Control] = Math.Min(1, Water[(int)Space.Control] + storm.Strength * 0.014 * (0.15 + 0.85 * beam) * Dt);
        }
    }

    private void Strain()
    {
        if (Depth >= CrushDepth || Integrity <= 0.05)
        {
            End(Ending.Crushed);
            return;
        }

        if (Depth <= SafeDepth)
        {
            return;
        }

        var stress = (Depth - SafeDepth) / (CrushDepth - SafeDepth);
        Integrity -= stress * 0.012 * Dt;

        if (Time >= _groanAt)
        {
            _groanAt = Time + 4;
            Tell(What.HullGroan, 0, stress);

            if (_random.NextDouble() < stress * 0.6)
            {
                Spring((Space)_random.Next(4), 0.2 + 0.3 * stress);
            }
        }
    }

    private void Flood()
    {
        var pressure = Math.Sqrt(1 + Depth / 10);

        foreach (var leak in Leaks)
        {
            Fill(leak.Where, leak.Size * (1 - leak.Patched * 0.5) * Feel.LeakFlow * pressure * Dt);
        }

        var suction = (int)this[Control.PumpAt];
        Water[suction] = Math.Max(0, Water[suction] - Feel.PumpFlow * (PumpPower / Feel.PumpPower) * Dt);
        RepairsAt += Math.Clamp(this[Control.GoTo] - RepairsAt, -0.5 * Dt, 0.5 * Dt);

        if (this[Control.Patch] > 0 && IsRepairsThere && WorstLeak((Space)this[Control.GoTo]) is { } hole)
        {
            hole.Patched += Dt / (5 + 10 * hole.Size);

            if (hole.Patched >= 1)
            {
                Leaks.Remove(hole);
                Tell(What.LeakPatched, (int)hole.Where, hole.Size);
            }
        }
    }

    private void Fill(Space space, double amount)
    {
        var before = Water[(int)space];
        Water[(int)space] = Math.Min(1, before + amount);

        if (before < 0.8 && Water[(int)space] >= 0.8)
        {
            Tell(What.Flooded, (int)space);
        }
    }

    private void Burn()
    {
        for (var i = 0; i < 4; i++)
        {
            if (Fire[i] <= 0)
            {
                continue;
            }

            var isDoused = this[Control.Douse] > 0 && IsRepairsThere && (int)this[Control.GoTo] == i;
            Fire[i] = Math.Min(1, Fire[i] + (isDoused ? -0.3 : 0.025) * Dt);

            if (Fire[i] >= 0.99)
            {
                Integrity -= 0.003 * Dt;
            }

            if (Fire[i] <= 0 || Water[i] > 0.6)
            {
                Fire[i] = 0;
                Tell(What.FireOut, i);
            }
        }
    }

    private void Breathe()
    {
        var used = IsScrubberSpent ? 0.08 : 0.02;
        var cleaned = IsScrubberSpent ? 0 : AirPower / Feel.AirPower * 0.03;
        Air = Math.Min(21, Air + (cleaned - used - (Fire[0] + Fire[1] + Fire[2] + Fire[3]) * 0.05 + (Depth < 3 ? 0.5 : 0)) * Dt);

        if (Air < Feel.ThinAir)
        {
            End(Ending.NoAir);
        }
    }

    private void Sound()
    {
        PingLeft = Math.Max(0, PingLeft - Dt);
        SonarLock = Math.Max(0, SonarLock - Dt);
        var isWorking = IsRepairsThere && ((this[Control.Patch] > 0 && WorstLeak((Space)this[Control.GoTo]) != null) || this[Control.Douse] > 0);
        // Sounds add up as powers, not as numbers: two equal ones are three louder, not twice as loud
        var power = Loud(20) + Loud(10 + Speed * Speed * 0.38);
        power += PumpPower > 0.5 ? Loud(30 + PumpPower * 0.8) : 0;
        power += this[Control.Vent] > 0 ? Loud(52) : 0;
        power += isWorking ? Loud(38) : 0;
        power += Time - _crankAt < 0.6 ? Loud(36) : 0;
        power += PingLeft > 0 ? Loud(75) : 0;
        power += ScramLeft > 0 ? Loud(40) : 0;
        Noise = 10 * Math.Log10(power);
    }

    private static double Loud(double level) => Math.Pow(10, level / 10);

    /// <summary>What the hydrophones hear of each thing out there.</summary>
    private void Listen()
    {
        foreach (var contact in Contacts)
        {
            contact.Range = Math.Sqrt((contact.X - X) * (contact.X - X) + (contact.Y - Y) * (contact.Y - Y));
            contact.Bearing = Angles.Bearing(X, Y, contact.X, contact.Y);
            contact.Ranged = Math.Max(0, contact.Ranged - Dt);
            var source = Sources[(int)contact.Thing.Kind] + (contact.Thing.Kind == Kind.Patrol && IsHunted ? 6 : 0);
            var isBehindLayer = Mission.Layer > 0 && Depth > Mission.Layer && contact.Thing.Kind is Kind.Patrol or Kind.Whale;
            contact.Signal = source - 30 * Math.Log10(Math.Max(contact.Range, 50) / 100) - Math.Max(0, Noise - 35) * 0.6 + SonarPower - (isBehindLayer ? 6 : 0) - WaterIn(Space.Bow) * 12;
        }
    }

    /// <summary>The contact that the hydrophone points at, if it can be heard.</summary>
    public Contact? Listened => Contacts.Where(c => c.Signal > 0 && Math.Abs(Angles.Turn(this[Control.Bearing], c.Bearing)) <= 12).MinBy(c => Math.Abs(Angles.Turn(this[Control.Bearing], c.Bearing)));

    private void Name(int kind)
    {
        if (SonarLock > 0 || !Enum.IsDefined((Kind)kind) || Listened is not { IsNamed: false } contact)
        {
            return;
        }

        if (contact.Thing.Kind == (Kind)kind)
        {
            contact.IsNamed = true;
            Tell(What.NamedRight, kind, contact.Range);
        }
        else
        {
            SonarLock = 6;
            Tell(What.NamedWrong, kind);
        }
    }

    private void Ping()
    {
        if (Time - _pingAt < 10)
        {
            return;
        }

        _pingAt = Time;
        PingLeft = 3;

        foreach (var contact in Contacts.Where(c => c.Range < 2000))
        {
            contact.Ranged = 25;
        }

        Tell(What.Pinged);
    }

    private void Crank()
    {
        // A hand makes four strokes a second at most
        if (Time - _crankAt < 0.24)
        {
            return;
        }

        _crankAt = Time;
        var suction = (int)this[Control.PumpAt];
        Water[suction] = Math.Max(0, Water[suction] - Feel.CrankStroke);
    }

    private void Patrol()
    {
        foreach (var contact in Contacts)
        {
            var thing = contact.Thing;

            if (thing.Knots <= 0)
            {
                continue;
            }

            var isAfterUs = thing.Kind == Kind.Patrol && IsHunted;
            var (toX, toY) = isAfterUs ? (X, Y) : contact.IsOutbound ? (thing.ToX, thing.ToY) : (thing.X, thing.Y);
            var far = Math.Sqrt((toX - contact.X) * (toX - contact.X) + (toY - contact.Y) * (toY - contact.Y));
            var pace = thing.Knots * (isAfterUs ? Feel.HuntPace : 1) * 0.5144 * Dt;

            if (far <= pace)
            {
                contact.IsOutbound = isAfterUs ? contact.IsOutbound : !contact.IsOutbound;
            }
            else
            {
                (contact.X, contact.Y) = (contact.X + (toX - contact.X) / far * pace, contact.Y + (toY - contact.Y) / far * pace);
            }
        }

        Contact? patrol = null;

        foreach (var contact in Contacts)
        {
            if (contact.Thing.Kind == Kind.Patrol && (patrol == null || contact.Range < patrol.Range))
            {
                patrol = contact;
            }
        }

        if (patrol == null)
        {
            Suspicion = 0;
            return;
        }

        var isUnderLayer = Mission.Layer > 0 && Depth > Mission.Layer;
        var heard = Noise - 20 * Math.Log10(Math.Max(patrol.Range, 50) / 100) - (isUnderLayer ? Feel.LayerHush : 0);
        var seen = Depth < 5 && patrol.Range < 450 ? 0.5 : 0;
        Suspicion = Math.Clamp(Suspicion + (heard > Feel.HearsAt ? (heard - Feel.HearsAt) * 0.012 : -0.02) * Dt + seen * Dt, 0, 1.2);

        if (!IsHunted && Suspicion >= 1)
        {
            IsHunted = true;
            _chargeAt = Time + 5;
            Tell(What.Heard);
        }
        else if (IsHunted && Suspicion < 0.3)
        {
            IsHunted = false;
            Tell(What.Shaken);
        }

        if (IsHunted && patrol.Range < Feel.ChargeReach && Time >= _chargeAt)
        {
            _chargeAt = Time + Feel.ChargeEvery;
            var close = Math.Clamp(1 - Depth / 200, 0.2, 1);
            Integrity -= 0.05 * close;

            if (_random.NextDouble() < Feel.ChargeHoles)
            {
                Spring((Space)_random.Next(4), 0.3 + 0.4 * close);
            }

            Tell(What.Charge, 0, close);
        }
    }

    private void Travel()
    {
        var leg = Leg;
        var far = Math.Sqrt((leg.X - X) * (leg.X - X) + (leg.Y - Y) * (leg.Y - Y));
        var isDone = false;

        switch (leg.Kind)
        {
            case LegKind.Transit:
                isDone = far < Feel.ReachOfLeg;
                break;

            case LegKind.Hold:
                _held += far < Feel.ReachOfHold && Depth >= leg.DepthMin && Depth <= leg.DepthMax ? Dt : 0;
                isDone = _held >= leg.Seconds;
                break;

            case LegKind.Snorkel:
                _held += Depth < 3 ? Dt : 0;
                isDone = _held >= leg.Seconds;
                break;

            case LegKind.Surface:
                if (Depth < 1)
                {
                    End(Ending.Surfaced);
                }

                break;
        }

        if (isDone && LegIndex < Mission.Legs.Count - 1)
        {
            Tell(What.LegDone, LegIndex);
            LegIndex++;
            _held = 0;
        }
    }
}
