using System.Buffers.Binary;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Ikon.App.Gridlock.Test")]

/// <summary>
/// The traffic simulation. One thread steps it; other threads change it through <see cref="Post"/>.
/// </summary>
internal sealed class City(int size, Random random)
{
    // Every length is a fraction of one block, so streets, cars and stop lines have the
    // same proportions in a 3x3 city and an 8x8 city.
    private const int SmallestSize = 3;
    public const float IntersectionHalf = 0.05f;
    private const float CarLength = 0.042f;
    private const float MinCarGap = 0.016f;
    private const float TopSpeed = 0.33f;
    private const float Acceleration = 0.9f;
    private const float Braking = 2.6f;
    private const float ComfortDeceleration = 1.0f;
    private const float QueueWindow = 0.55f;

    // A car waiting at the line stands on it to within rounding. Without this slack, half of them
    // would count as past the line and drive through the red.
    private const float StopLineSlack = 0.001f;

    private const float FixedGreenSeconds = 7.0f;
    private const float PlanLifetimeSeconds = 4.0f;

    // How long a green must hold before anything may take it away, the AI
    // included. The AI decides several times a second, and without this limit
    // every junction would be changing all the time and no car would get through.
    public const float MinGreenSeconds = 4.0f;
    public const float ChangeoverSeconds = 0.55f;

    // How long the amber lasts. A car too close to the line to stop when the light changes
    // would otherwise drive through the red. The amber has to outlast the time such a car
    // needs to reach the stop line, TopSpeed / (2 * ComfortDeceleration). The all-red after
    // it gives the car time to leave the junction.
    private const float YellowSeconds = 0.4f;

    private const int MaxCars = 4000;

    // Each mean speed covers about this many of its latest seconds. A mean over
    // the whole run would still count the time when the city was nearly empty.
    private const int FlowWindowSeconds = 30;
    private const int MinFlowSeconds = 3;

    // Averaged over completed trips, not over the cars in the city now. Most of those have
    // not stopped yet, and counting their zeroes would hide the queues.
    private const int TripWindow = 240;

    private readonly Random _random = random;
    private readonly ConcurrentQueue<Action> _simCommands = new();
    private readonly float[] _tripWaits = new float[TripWindow];

    private Light[] _lights = [];
    private List<Car>[] _lanes = [];
    private int[] _approachQueue = [];
    private float[] _approachWait = [];
    private int[] _queueDepth = [];
    private bool[] _boxOccupied = [];

    private int _size = size;

    // Mean speed as a fraction of what the cars on the grid could be doing if
    // nothing was in their way. It changes within a second of the lights, while
    // the stopped time per trip changes only when trips finish.
    private float _flow;
    private double _flowMeanOn;
    private int _flowCountOn;
    private double _flowMeanOff;
    private int _flowCountOff;
    private float _simTime;
    private float _lastPlan;
    private float _flowSampleAccum;
    private float _spawnAccum;
    private float _avgWait;
    private int _liveCars;
    private int _stoppedCars;
    private int _tripCount;
    private int _tripNext;
    private ushort _nextCarId = 1;
    private uint _tick;

    public bool AiDrives { get; set; }
    public bool Paused { get; set; }
    public float Traffic { get; set; } = 10f;

    public int Size => _size;
    public float Time => _simTime;
    public int LiveCars => _liveCars;
    public int StoppedCars => _stoppedCars;
    public double StoppedSecondsPerTrip => _avgWait;

    /// <summary>Mean speed under the timers and under the AI, 0 to 1, or null before it has been measured.</summary>
    public double? TimerSpeed => _flowCountOff >= MinFlowSeconds ? _flowMeanOff : null;
    public double? AiSpeed => _flowCountOn >= MinFlowSeconds ? _flowMeanOn : null;

    public IReadOnlyList<Light> Lights => _lights;
    public IReadOnlyList<IReadOnlyList<Car>> Lanes => _lanes;

    /// <summary>Queues a change for the start of the next step, so nothing changes the city during one.</summary>
    public void Post(Action<City> change) => _simCommands.Enqueue(() => change(this));

    /// <summary>Cars waiting on one approach of one junction and their stopped time together.</summary>
    public (int Cars, float Seconds) Approach(int light, bool northSouth)
    {
        // A resize can replace the arrays between the caller's reads
        var queue = _approachQueue;
        var waits = _approachWait;
        int slot = light * 4 + (northSouth ? 2 : 0);
        return slot + 1 < queue.Length && slot + 1 < waits.Length
            ? (queue[slot] + queue[slot + 1], waits[slot] + waits[slot + 1])
            : (0, 0f);
    }

    /// <summary>Moves the city ahead at once, leaving queued changes for the next step.</summary>
    public void Run(float seconds, float step)
    {
        for (float at = 0f; at < seconds; at += step)
        {
            Advance(step);
        }
    }

    public void Step(float dt)
    {
        while (_simCommands.TryDequeue(out var command))
        {
            command();
        }

        Advance(dt);
    }

    private void Advance(float dt)
    {
        if (Paused)
        {
            return;
        }

        _simTime += dt;
        _tick++;

        CommitDueYellows();
        StepLights();
        SpawnCars(dt);
        StepCars(dt);
        HoldChangeoverUntilBoxIsClear();
        SampleFlow(dt);
    }

    public void Build(int size)
    {
        _size = size;
        _lights = new Light[size * size];

        for (int row = 0; row < size; row++)
        {
            for (int col = 0; col < size; col++)
            {
                // A checkerboard start, so a fresh city is never uniformly wrong.
                _lights[row * size + col] = new Light { Go = (row + col) % 2, Since = _simTime };
            }
        }

        _lanes = new List<Car>[size * 4];

        for (int i = 0; i < _lanes.Length; i++)
        {
            _lanes[i] = [];
        }

        _approachQueue = new int[_lights.Length * 4];
        _approachWait = new float[_lights.Length * 4];
        _queueDepth = new int[_lights.Length];
        _boxOccupied = new bool[_lights.Length];

        Array.Clear(_tripWaits);
        _flow = 1f;
        ResetComparison();
        _liveCars = 0;
        _stoppedCars = 0;
        _tripCount = 0;
        _tripNext = 0;
        _avgWait = 0f;
        _spawnAccum = 0f;
        _flowSampleAccum = 0f;
    }

    private void StepLights()
    {
        // The timers also cover for an AI that has stopped answering, or one hung call would jam the city
        if (AiDrives && _simTime - _lastPlan < PlanLifetimeSeconds)
        {
            return;
        }

        for (int i = 0; i < _lights.Length; i++)
        {
            if (_simTime - _lights[i].Since >= FixedGreenSeconds)
            {
                SetPhase(i, 1 - _lights[i].Go);
            }
        }
    }

    // A car that entered the box on a green is still in it when the phase flips —
    // a fixed changeover cannot know how slowly it entered, so a car that crawled
    // off the stop line is still crossing when the cross street goes green. The
    // all-red therefore holds until the box is empty rather than for a set time.
    private void HoldChangeoverUntilBoxIsClear()
    {
        for (int i = 0; i < _lights.Length; i++)
        {
            var light = _lights[i];

            if (_simTime < light.AllRedUntil && _boxOccupied[i])
            {
                light.AllRedUntil = _simTime + ChangeoverSeconds;
            }
        }
    }

    // Starts a change of phase with an amber, so that cars too close to stop can still pass.
    // The new phase begins when the amber ends.
    public bool SetPhase(int index, int go, bool evenIfNew = false)
    {
        // The city may have been rebuilt smaller since the AI was asked, so an answer for a
        // light that no longer exists is skipped.
        if (index < 0 || index >= _lights.Length)
        {
            return false;
        }

        var light = _lights[index];

        // An amber that has started always completes. The AI repeats its choice several times a
        // second, and restarting the amber each time would keep cars stopping for a change that
        // never comes.
        if (light.Go == go || light.Pending >= 0 || (!evenIfNew && _simTime - light.Since < MinGreenSeconds))
        {
            return false;
        }

        light.Pending = go;
        light.YellowUntil = _simTime + YellowSeconds;
        return true;
    }

    private void CommitDueYellows()
    {
        for (int i = 0; i < _lights.Length; i++)
        {
            var light = _lights[i];

            if (light.Pending < 0 || _simTime < light.YellowUntil)
            {
                continue;
            }

            light.Go = light.Pending;
            light.Pending = -1;
            light.Since = _simTime;
            light.AllRedUntil = _simTime + ChangeoverSeconds;
        }
    }

    /// <summary>Applies the AI's answer: the street that gets the green at each junction, or null to leave it.</summary>
    public void ApplyPlan(Func<int, int?> greenAt)
    {
        _lastPlan = _simTime;

        for (int i = 0; i < _lights.Length; i++)
        {
            if (greenAt(i) is { } go)
            {
                SetPhase(i, go);
            }
        }
    }

    public void FlipLight(int index)
    {
        if (index >= 0 && index < _lights.Length)
        {
            // A tap that did nothing would look broken, so a person may end a green early
            SetPhase(index, 1 - _lights[index].Go, evenIfNew: true);
        }
    }

    private void SpawnCars(float dt)
    {
        float spacing = Spacing;
        float rate = Traffic * 0.35f * _size;
        _spawnAccum += rate * dt;

        while (_spawnAccum >= 1f)
        {
            _spawnAccum -= 1f;

            if (_liveCars >= MaxCars)
            {
                continue;
            }

            int axis = _random.Next(2);
            int lane = _random.Next(_size);
            int dir = _random.Next(2) == 0 ? 1 : -1;
            var bucket = _lanes[BucketIndex(axis, lane, dir)];

            int roll = _random.Next(100);
            byte kind = roll < 12 ? (byte)1 : roll < 26 ? (byte)2 : (byte)0;
            float lengthFactor = kind switch { 1 => 1.55f, 2 => 0.85f, _ => 1f };
            float speedFactor = kind switch { 1 => 0.82f, 2 => 1.22f, _ => 1f };
            float length = CarLength * spacing * lengthFactor;

            if (bucket.Count > 0)
            {
                var first = bucket[0];
                float firstProgress = first.Dir > 0 ? first.S : 1f - first.S;

                if (firstProgress < (length + first.Len) * 0.5f + MinCarGap * spacing)
                {
                    // There is no room at the edge of the city, so the car is dropped. Cars queued outside
                    // the picture would count as waiting where nobody can see them.
                    continue;
                }
            }

            float top = TopSpeed * spacing * speedFactor * (0.9f + _random.NextSingle() * 0.2f);

            bucket.Insert(0, new Car
            {
                Id = _nextCarId++,
                Axis = axis,
                Lane = lane,
                Dir = dir,
                S = dir > 0 ? 0f : 1f,
                V = top,
                VMax = top,
                Len = length,
                Kind = kind,
                Hue = CarHues[_random.Next(CarHues.Length)],
            });

            _liveCars++;
        }
    }

    private void StepCars(float dt)
    {
        int size = _size;
        float spacing = Spacing;
        float margin = Margin;
        float half = IntersectionHalf * RoadScale * spacing;
        float minGap = MinCarGap * spacing;
        float accel = Acceleration * spacing;
        float brake = Braking * spacing;
        float comfort = ComfortDeceleration * spacing;
        float window = QueueWindow * spacing;

        Array.Clear(_boxOccupied);
        Array.Clear(_approachQueue);
        Array.Clear(_approachWait);
        Array.Clear(_queueDepth);

        int alive = 0;
        int stopped = 0;
        float speedSum = 0f;

        foreach (var bucket in _lanes)
        {
            // Highest progress first: nobody overtakes on a single-lane road, so
            // the list stays sorted and the car ahead is always the next index.
            for (int i = bucket.Count - 1; i >= 0; i--)
            {
                var car = bucket[i];
                float progress = car.Dir > 0 ? car.S : 1f - car.S;
                float gap = float.MaxValue;

                if (i + 1 < bucket.Count)
                {
                    var ahead = bucket[i + 1];
                    float aheadProgress = ahead.Dir > 0 ? ahead.S : 1f - ahead.S;
                    gap = aheadProgress - progress - (car.Len + ahead.Len) * 0.5f - minGap;
                }

                int step = (int)MathF.Ceiling((progress - margin) / spacing);

                if (step < 0)
                {
                    step = 0;
                }

                // Whether this car is inside an intersection box right now. The
                // changeover reads it to decide whether the junction is clear.
                {
                    int box = (int)MathF.Round((progress - margin) / spacing);

                    // From the stop line to fully clear, not just the box itself: a car
                    // that crept over the line as the phase flipped is committed and
                    // still has the junction to cross, and it is the one that was
                    // arriving on the cross street's green.
                    if (box >= 0 && box < size)
                    {
                        float fromCentre = MathF.Abs(margin + box * spacing - progress);

                        if (fromCentre < half + car.Len * 0.5f - StopLineSlack * spacing)
                        {
                            int occupied = LightIndexFor(car, box);
                            _boxOccupied[occupied] = true;
                        }
                    }
                }

                if (step < size)
                {
                    int lightIndex = LightIndexFor(car, step);
                    var light = _lights[lightIndex];
                    float toStop = margin + step * spacing - half - car.Len * 0.5f - progress;
                    bool canPass = _simTime >= light.AllRedUntil && light.Go != car.Axis;

                    // On amber, a car stops if it still can. One that is closer than its stopping distance
                    // keeps going and is over the line before the red.
                    if (canPass && light.Pending >= 0 && toStop >= car.V * car.V / (2f * comfort))
                    {
                        canPass = false;
                    }

                    if (toStop >= -StopLineSlack * spacing)
                    {
                        bool canClear = canPass && HasRoomBeyond(bucket, i, step);

                        if (!canClear)
                        {
                            gap = MathF.Min(gap, toStop);
                        }

                        if (toStop < window)
                        {
                            int slot = lightIndex * 4 + car.Axis * 2 + (car.Dir > 0 ? 0 : 1);
                            _approachQueue[slot]++;
                            _approachWait[slot] += car.Wait;
                            _queueDepth[lightIndex]++;
                        }
                    }
                }

                float target = gap >= float.MaxValue
                    ? car.VMax
                    : MathF.Min(car.VMax, MathF.Sqrt(2f * comfort * MathF.Max(0f, gap)));

                car.V = target > car.V
                    ? MathF.Min(target, car.V + accel * dt)
                    : MathF.Max(target, car.V - brake * dt);

                // The speed model alone lets a car creep the last fraction of a
                // millimetre and step straight over the stop line, and past the line
                // it counts as committed and accelerates away through a red. Clamp
                // the advance to the gap that produced the speed, so the line holds.
                float advance = car.V * dt;

                if (gap < float.MaxValue)
                {
                    float room = MathF.Max(0f, gap);

                    if (advance > room)
                    {
                        advance = room;
                        car.V = dt > 0f ? room / dt : 0f;
                    }
                }

                if (car.V < car.VMax * 0.12f)
                {
                    car.Wait += dt;
                    stopped++;
                }

                car.S += car.Dir * advance;

                float moved = car.Dir > 0 ? car.S : 1f - car.S;

                if (moved > 1f + car.Len)
                {
                    bucket.RemoveAt(i);
                    RecordTrip(car.Wait);
                    continue;
                }

                alive++;
                speedSum += car.VMax > 0f ? car.V / car.VMax : 0f;
            }
        }

        _liveCars = alive;
        _stoppedCars = stopped;
        _flow = alive > 0 ? speedSum / alive : 1f;
    }

    // A car enters a junction only when the block after it has room for it and for every car already on
    // the way there, even if they all stop at the next light. So no car is ever left standing in a
    // junction, and the light can wait for the junction to empty.
    private bool HasRoomBeyond(List<Car> lane, int index, int step)
    {
        if (step == _size - 1)
        {
            return true;
        }

        float spacing = Spacing;
        float half = IntersectionHalf * RoadScale * spacing;
        float nextStopLine = Margin + (step + 1) * spacing - half;
        float room = spacing - 2f * half - lane[index].Len - MinCarGap * spacing;

        for (int i = index + 1; i < lane.Count; i++)
        {
            var ahead = lane[i];
            float front = (ahead.Dir > 0 ? ahead.S : 1f - ahead.S) + ahead.Len * 0.5f;

            if (front > nextStopLine + StopLineSlack * spacing)
            {
                break;
            }

            room -= ahead.Len + MinCarGap * spacing;
        }

        return room >= 0f;
    }

    private void RecordTrip(float wait)
    {
        _tripWaits[_tripNext] = wait;
        _tripNext = (_tripNext + 1) % TripWindow;

        if (_tripCount < TripWindow)
        {
            _tripCount++;
        }

        float sum = 0f;

        for (int i = 0; i < _tripCount; i++)
        {
            sum += _tripWaits[i];
        }

        _avgWait = sum / _tripCount;
    }

    // One running mean for the timers and one for the AI, so the two are compared on the same city
    // with the same traffic.
    private void SampleFlow(float dt)
    {
        _flowSampleAccum += dt;

        if (_flowSampleAccum < 1f)
        {
            return;
        }

        _flowSampleAccum -= 1f;

        if (AiDrives)
        {
            _flowCountOn++;
            _flowMeanOn += (_flow - _flowMeanOn) / Math.Min(_flowCountOn, FlowWindowSeconds);
        }
        else
        {
            _flowCountOff++;
            _flowMeanOff += (_flow - _flowMeanOff) / Math.Min(_flowCountOff, FlowWindowSeconds);
        }
    }

    // The two means can be compared only on the same city and traffic, so a change to either
    // clears both.
    public void ResetComparison()
    {
        _flowMeanOn = 0.0;
        _flowCountOn = 0;
        _flowMeanOff = 0.0;
        _flowCountOff = 0;
    }

    public CitySnapshot Snapshot()
    {
        float speedScale = 1.3f * TopSpeed * Spacing;
        var cars = new byte[_liveCars * 8];
        int offset = 0;

        foreach (var bucket in _lanes)
        {
            foreach (var car in bucket)
            {
                if (offset + 8 > cars.Length)
                {
                    break;
                }

                BinaryPrimitives.WriteUInt16LittleEndian(cars.AsSpan(offset), car.Id);
                BinaryPrimitives.WriteUInt16LittleEndian(cars.AsSpan(offset + 2), (ushort)Math.Clamp(car.S * 65535f, 0f, 65535f));
                cars[offset + 4] = (byte)Math.Clamp(car.V / speedScale * 255f, 0f, 255f);
                cars[offset + 5] = (byte)car.Lane;
                cars[offset + 6] = (byte)((car.Axis & 1) | ((car.Dir > 0 ? 0 : 1) << 1) | ((car.Kind & 3) << 2));
                cars[offset + 7] = car.Hue;
                offset += 8;
            }
        }

        var lights = new byte[_lights.Length];

        for (int i = 0; i < _lights.Length; i++)
        {
            bool allRed = _simTime < _lights[i].AllRedUntil;
            bool amber = _lights[i].Pending >= 0;
            lights[i] = (byte)((_lights[i].Go & 1) | (allRed ? 2 : 0) | (amber ? 4 : 0) | (Math.Min(_queueDepth[i], 31) << 3));
        }

        return new CitySnapshot
        {
            Tick = _tick,
            Time = _simTime,
            Cols = _size,
            Rows = _size,
            Cars = cars,
            Lights = lights,
            Paused = Paused,
        };
    }

    // Streets are a fixed fraction of a block, so on a big grid they would look very thin.
    // RoadScale widens them as the city grows. The browser uses the same factor, so cars stop
    // where the stop lines are drawn. Margin is the approach road outside the outermost
    // junction, always 0.35 of a block (Spacing).
    private float RoadScale => MathF.Sqrt(_size / (float)SmallestSize);

    private float Spacing => 1f / (_size - 0.3f);

    private float Margin => 0.35f * Spacing;

    private int BucketIndex(int axis, int lane, int dir) => (axis * _size + lane) * 2 + (dir > 0 ? 0 : 1);

    // Which intersection a car meets `step` intersections along its own
    // direction of travel. In progress space the intersections always sit at
    // (step + 0.5) / size, whichever way the car is pointing; this maps that
    // back onto the row-major grid.
    private int LightIndexFor(Car car, int step)
    {
        int along = car.Dir > 0 ? step : _size - 1 - step;
        return car.Axis == 0 ? car.Lane * _size + along : along * _size + car.Lane;
    }

    private static readonly byte[] CarHues = [2, 13, 24, 48, 75, 95, 107, 134, 165];

    public sealed class Car
    {
        public ushort Id;
        public int Axis;
        public int Lane;
        public int Dir;
        public float S;
        public float V;
        public float VMax;
        public float Len;
        public byte Kind;
        public byte Hue;
        public float Wait;
    }

    public sealed class Light
    {
        public int Go;
        public int Pending = -1;
        public float Since;
        public float YellowUntil;
        public float AllRedUntil;
    }
}
