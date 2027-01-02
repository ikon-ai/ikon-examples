/// <summary>A plan the solver made, with the proof of what it keeps.</summary>
/// <param name="Breaks">Every rule the plan breaks, from <see cref="Model.Check"/>. Empty means every rule holds. The solver never gives a person a shift that a labour rule or a must forbids, so what can be here is a shift left short, or a shift somebody must work and does not have.</param>
/// <param name="Points">What the plan pays for preferences not kept and for unfair shares. The price of changes from the plan before is not in it.</param>
/// <param name="Tries">How many changes the solver tried.</param>
/// <param name="HitTimeLimit">The solver stopped at its time limit before it had made all its tries. The plan is still checked; it may not be the same plan on a faster machine.</param>
public sealed record Solved(sbyte[][] Rows, List<Break> Breaks, double Points, int Tries, double Milliseconds, bool HitTimeLimit, int Seed)
{
    public bool IsProven => Breaks.Count == 0;
}

/// <summary>
/// Builds a plan. It fills the shifts that the fewest people can take first, then tries a fixed number of small changes (one person for another, two people trading days or kinds),
/// keeping a change that makes the plan better and, less and less often as it goes, one that makes it a little worse. It never gives a person a shift that a labour rule or a must forbids.
/// A shift somebody must work counts as a missing person until they have it. Last it goes through every cell until no single replacement makes the plan better.
/// The same team, wishes, plan before and seed give the same plan, unless the time limit was hit.
/// </summary>
public static class Solver
{
    /// <summary>The app's solver stops here, in the search or in the last pass, whatever it has left to try.</summary>
    public const double LongestMilliseconds = 3000;

    /// <summary>The points a plan pays for each person or skill that a shift lacks. It is more than any preference costs, so that filling a shift comes before keeping preferences.</summary>
    private const double ShortPoints = 1000;

    public static int TriesFor(Model model) => Math.Clamp(model.People * model.Days * 400, 4_000, 700_000);

    /// <param name="within">Milliseconds this solve may take, in the search and in the last pass together. Without it there is no limit, and the same input gives the same plan on any machine: the app passes <see cref="LongestMilliseconds"/>.</param>
    /// <param name="elapsed">The milliseconds since the solve began, for a test that moves the clock itself. Without it, a stopwatch.</param>
    public static Solved Solve(Model model, int seed = 1, int? tries = null, double within = double.PositiveInfinity, Func<double>? elapsed = null)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var clock = elapsed ?? (() => watch.Elapsed.TotalMilliseconds);
        var longest = within;
        var search = new Search(model, seed);
        search.Seed();
        search.Fill();
        var (made, hitLimit) = search.Anneal(tries ?? TriesFor(model), clock, longest);
        hitLimit |= search.Polish(clock, longest);
        var rows = search.Rows;
        return new Solved(rows, model.Check(rows), model.Cost(rows).Points, made, watch.Elapsed.TotalMilliseconds, hitLimit, seed);
    }

    private sealed class Search(Model model, int seed)
    {
        private readonly int[][] _count = [.. Enumerable.Range(0, model.Days).Select(_ => new int[Model.Kinds])];
        private readonly int[][][] _skilled = [.. Enumerable.Range(0, model.Days).Select(_ => Enumerable.Range(0, Model.Kinds).Select(_ => new int[model.Skills.Length]).ToArray())];
        private readonly double[] _cost = new double[model.People];
        private readonly (int Person, int Day, sbyte Was)[] _undo = new (int, int, sbyte)[8];
        private readonly int[] _touched = new int[model.People];
        private readonly int[] _stamp = new int[model.People];
        private ulong _random = (ulong)seed * 0x9E3779B97F4A7C15UL + 0x1234567UL;
        private int _undoCount;
        private int _touchedCount;
        private int _round;

        /// <summary>By how many missing people and skills, and shifts somebody must work and does not have, the plan has changed since <see cref="Begin"/>.</summary>
        private int _shortChange;

        public sbyte[][] Rows { get; private set; } = model.Empty();

        /// <summary>Starts from the plan before: each person's whole row first, then without the cells that break a rule, so that a row which is still allowed stays as it was.</summary>
        public void Seed()
        {
            if (model.Before is not { } before)
            {
                return;
            }

            var breaks = new List<Break>();

            for (var p = 0; p < model.People; p++)
            {
                for (var d = 0; d < model.Days; d++)
                {
                    var k = before[p][d];

                    if (k >= 0 && k < Model.Kinds && _count[d][k] < model.Need[d][k])
                    {
                        Set(p, d, k);
                    }
                }

                for (var taken = 0; taken < model.Days; taken++)
                {
                    breaks.Clear();

                    if (model.PersonOk(p, Rows[p], Rows, breaks))
                    {
                        break;
                    }

                    // A must that keeps two people apart is told from the other person's side: then the last shift goes
                    var day = breaks.Count > 0 ? breaks[0].Day : Array.FindLastIndex(Rows[p], k => k >= 0);
                    Set(p, day, Model.Off);
                }
            }
        }

        /// <summary>Fills each shift with whoever it costs the least, the shifts that the fewest people can take first.</summary>
        public void Fill()
        {
            // Whoever must work a shift gets it first, where the rules let them
            for (var p = 0; p < model.People; p++)
            {
                foreach (var (_, d, k) in model.Wants(p))
                {
                    var was = Rows[p][d];

                    if (was == k || _count[d][k] >= model.Need[d][k])
                    {
                        continue;
                    }

                    Set(p, d, k);

                    if (!model.PersonOk(p, Rows[p], Rows))
                    {
                        Set(p, d, was);
                    }
                }
            }

            for (var p = 0; p < model.People; p++)
            {
                Recount(p);
            }

            var slots = new List<(int Slack, int Day, int Kind)>();

            for (var d = 0; d < model.Days; d++)
            {
                for (var k = 0; k < Model.Kinds; k++)
                {
                    slots.Add((Enumerable.Range(0, model.People).Count(p => !model.IsClosed(p, d, k)) - model.Need[d][k], d, k));
                }
            }

            foreach (var (_, d, k) in slots.OrderBy(s => s.Slack).ThenByDescending(s => s.Kind).ThenBy(s => s.Day))
            {
                while (_count[d][k] < model.Need[d][k])
                {
                    var lacks = Enumerable.Range(0, model.Skills.Length).Where(s => _skilled[d][k][s] < Math.Min(model.SkillNeed[s], model.Need[d][k])).ToList();
                    var (best, bestCost, bestHelps) = (-1, double.MaxValue, false);

                    for (var q = 0; q < model.People; q++)
                    {
                        if (Rows[q][d] >= 0)
                        {
                            continue;
                        }

                        Begin();
                        Change(q, d, (sbyte)k);
                        var isOk = model.PersonOk(q, Rows[q], Rows);
                        var cost = isOk ? Cost(q) - _cost[q] : 0;
                        Revert();

                        if (!isOk)
                        {
                            continue;
                        }

                        // While the shift lacks a skill, somebody who has it goes first
                        var helps = lacks.Any(s => model.Has[q][s]);

                        if ((helps && !bestHelps) || (helps == bestHelps && cost < bestCost - 1e-9))
                        {
                            (best, bestCost, bestHelps) = (q, cost, helps);
                        }
                    }

                    if (best < 0)
                    {
                        break;
                    }

                    Set(best, d, (sbyte)k);
                    Recount(best);
                }
            }

            // A pair's wish is counted for its owner, whose points moved when the other person got a shift
            for (var p = 0; p < model.People; p++)
            {
                Recount(p);
            }
        }

        /// <returns>How many changes were tried, and whether the time ran out first.</returns>
        public (int Made, bool HitLimit) Anneal(int tries, Func<double> clock, double longest)
        {
            var best = Model.Copy(Rows);
            var (now, bestTotal) = (Total(), Total());
            var (heat, coolest) = (8.0, 0.05);
            var cooling = Math.Pow(coolest / heat, 1.0 / Math.Max(1, tries));
            var made = 0;

            for (; made < tries; made++)
            {
                if ((made & 2047) == 2047 && clock() > longest)
                {
                    break;
                }

                heat *= cooling;
                Begin();

                if (!Propose())
                {
                    Revert();
                    continue;
                }

                var change = Judge();

                if (double.IsNaN(change) || (change > 0 && Next() >= Math.Exp(-change / heat)))
                {
                    Revert();
                    continue;
                }

                Keep();
                now += change;

                if (now < bestTotal - 1e-9)
                {
                    bestTotal = now;

                    for (var p = 0; p < model.People; p++)
                    {
                        Array.Copy(Rows[p], best[p], model.Days);
                    }
                }
            }

            Load(best);
            return (made, made < tries);
        }

        /// <summary>Goes through every cell until no empty place can be filled and no single replacement or trade of kinds on a day makes the plan better.</summary>
        /// <returns>Whether the time ran out first.</returns>
        public bool Polish(Func<double> clock, double longest)
        {
            for (var pass = 0; pass < 200; pass++)
            {
                var isBetter = false;

                for (var d = 0; d < model.Days; d++)
                {
                    if (clock() > longest)
                    {
                        return true;
                    }

                    for (var q = 0; q < model.People; q++)
                    {
                        for (var k = 0; k < Model.Kinds && Rows[q][d] < 0; k++)
                        {
                            if (_count[d][k] < model.Need[d][k])
                            {
                                Begin();
                                Change(q, d, (sbyte)k);
                                isBetter |= KeepIfBetter();
                            }
                        }

                        for (var p = 0; p < model.People; p++)
                        {
                            var (mine, theirs) = (Rows[p][d], Rows[q][d]);

                            if (p == q || mine < 0 || theirs == mine || (theirs >= 0 && p > q))
                            {
                                continue;
                            }

                            Begin();
                            Change(p, d, theirs);
                            Change(q, d, mine);
                            isBetter |= KeepIfBetter();
                        }
                    }
                }

                if (!isBetter)
                {
                    return false;
                }
            }

            return false;
        }

        private bool KeepIfBetter()
        {
            var change = Judge();

            if (double.IsNaN(change) || change >= -1e-9)
            {
                Revert();
                return false;
            }

            Keep();
            return true;
        }

        /// <summary>Makes one random change in the rows. It is judged afterwards.</summary>
        /// <returns>False when the random choice gave nothing that can be changed.</returns>
        private bool Propose()
        {
            var d = Next(model.Days);
            var k = Next(Model.Kinds);
            var kind = Next(100);

            if (kind < 35 && Mend(kind < 12))
            {
                return true;
            }

            // No shift lacks anybody, or the random choice gave nobody who fits: any change is taken back, and a replacement is tried
            Revert();

            var p = Occupant(d, k);

            if (p < 0)
            {
                return false;
            }

            if (kind < 75)
            {
                // Somebody else takes the shift, or the two trade kinds on that day
                var q = Next(model.People);

                if (q == p || Rows[q][d] == k)
                {
                    return false;
                }

                var theirs = Rows[q][d];
                Change(p, d, theirs);
                Change(q, d, (sbyte)k);
                return true;
            }

            // Two people trade days: each takes the other's shift on a day they had off
            var other = Next(model.People);
            var day = Next(model.Days);

            if (other == p || day == d || Rows[other][day] < 0 || Rows[p][day] >= 0 || Rows[other][d] >= 0)
            {
                return false;
            }

            var taken = Rows[other][day];
            Change(p, d, Model.Off);
            Change(other, day, Model.Off);
            Change(p, day, taken);
            Change(other, d, (sbyte)k);
            return true;
        }

        /// <summary>
        /// Picks a shift that lacks somebody and puts a random person on it: one with the missing skill, or anybody when no skill is missing. When the shift is full, they take the place of
        /// somebody without the skill. Mostly they also hand one of their other shifts of that week to somebody who is free then, because a person who is already at their hours can take nothing more.
        /// </summary>
        /// <param name="isPlain">Only the first step, with no shift handed on.</param>
        /// <returns>False when no shift lacks anybody, or the random choice gave nobody who could go there.</returns>
        private bool Mend(bool isPlain)
        {
            var slots = model.Days * Model.Kinds;
            var slot = Next(slots);
            var (d, k) = (-1, -1);

            for (var i = 0; i < slots && d < 0; i++, slot = (slot + 1) % slots)
            {
                if (Short(slot / Model.Kinds, slot % Model.Kinds) > 0)
                {
                    (d, k) = (slot / Model.Kinds, slot % Model.Kinds);
                }
            }

            if (d < 0)
            {
                return false;
            }

            var skill = -1;

            for (var s = 0; s < model.Skills.Length && skill < 0; s++)
            {
                skill = _skilled[d][k][s] < Math.Min(model.SkillNeed[s], model.Need[d][k]) ? s : -1;
            }

            var q = Next(model.People);

            if (Rows[q][d] == k || (skill >= 0 && !model.Has[q][skill]) || model.Barred(q, d, k) != null)
            {
                return false;
            }

            if (_count[d][k] >= model.Need[d][k])
            {
                var start = Next(model.People);
                var leaving = -1;

                for (var i = 0; i < model.People && leaving < 0; i++)
                {
                    var p = (start + i) % model.People;
                    leaving = Rows[p][d] == k && !model.Has[p][skill] ? p : -1;
                }

                if (leaving < 0)
                {
                    return false;
                }

                Change(leaving, d, Rows[q][d]);
            }

            Change(q, d, (sbyte)k);

            if (isPlain)
            {
                return true;
            }

            var week = d - d % 7;
            var given = week + Next(Math.Min(7, model.Days - week));
            var taker = Next(model.People);

            if (given == d || Rows[q][given] < 0 || Rows[taker][given] >= 0 || taker == q)
            {
                return true;
            }

            var handed = Rows[q][given];
            Change(q, given, Model.Off);
            Change(taker, given, handed);
            return true;
        }

        private int Occupant(int d, int k)
        {
            var start = Next(model.People);

            for (var i = 0; i < model.People; i++)
            {
                var p = (start + i) % model.People;

                if (Rows[p][d] == k)
                {
                    return p;
                }
            }

            return -1;
        }

        private void Begin() => (_undoCount, _touchedCount, _round, _shortChange) = (0, 0, _round + 1, 0);

        private void Change(int p, int d, sbyte k)
        {
            _undo[_undoCount++] = (p, d, Rows[p][d]);
            Set(p, d, k);
        }

        private void Set(int p, int d, sbyte k)
        {
            var was = Rows[p][d];

            if (was == k)
            {
                return;
            }

            _shortChange -= (was >= 0 ? Short(d, was) : 0) + (k >= 0 ? Short(d, k) : 0) + model.Wanting(p, Rows[p]);

            if (was >= 0)
            {
                _count[d][was]--;

                for (var s = 0; s < model.Skills.Length; s++)
                {
                    _skilled[d][was][s] -= model.Has[p][s] ? 1 : 0;
                }
            }

            Rows[p][d] = k;

            if (k >= 0)
            {
                _count[d][k]++;

                for (var s = 0; s < model.Skills.Length; s++)
                {
                    _skilled[d][k][s] += model.Has[p][s] ? 1 : 0;
                }
            }

            _shortChange += (was >= 0 ? Short(d, was) : 0) + (k >= 0 ? Short(d, k) : 0) + model.Wanting(p, Rows[p]);
        }

        private void Revert()
        {
            for (var i = _undoCount - 1; i >= 0; i--)
            {
                Set(_undo[i].Person, _undo[i].Day, _undo[i].Was);
            }

            _undoCount = 0;
        }

        /// <summary>By how much the change that was just made moves the plan's total, or NaN when it breaks a rule about a person. The costs it worked out are kept by <see cref="Keep"/>.</summary>
        private double Judge()
        {
            for (var i = 0; i < _undoCount; i++)
            {
                var p = _undo[i].Person;

                if (!model.PersonOk(p, Rows[p], Rows))
                {
                    return double.NaN;
                }

                Touch(p);

                foreach (var linked in model.Linked[p])
                {
                    Touch(linked);
                }
            }

            var change = ShortPoints * _shortChange;

            for (var i = 0; i < _touchedCount; i++)
            {
                change += Cost(_touched[i]) - _cost[_touched[i]];
            }

            return change;
        }

        private int Short(int d, int k)
        {
            var missing = Math.Max(0, model.Need[d][k] - _count[d][k]);

            for (var s = 0; s < model.Skills.Length; s++)
            {
                missing += Math.Max(0, Math.Min(model.SkillNeed[s], model.Need[d][k]) - _skilled[d][k][s]);
            }

            return missing;
        }

        private void Touch(int p)
        {
            if (_stamp[p] != _round)
            {
                _stamp[p] = _round;
                _touched[_touchedCount++] = p;
            }
        }

        private void Keep()
        {
            for (var i = 0; i < _touchedCount; i++)
            {
                Recount(_touched[i]);
            }

            _undoCount = 0;
        }

        private void Recount(int p) => _cost[p] = Cost(p);

        /// <summary>What a person's row pays in the search: the points of the page, and the price of the cells it changes from the plan before.</summary>
        private double Cost(int p) => model.PersonCost(p, Rows[p], Rows) + model.ChangeCost(p, Rows[p]);

        private double Total()
        {
            var total = 0.0;

            for (var p = 0; p < model.People; p++)
            {
                total += _cost[p] + ShortPoints * model.Wanting(p, Rows[p]);
            }

            for (var d = 0; d < model.Days; d++)
            {
                for (var k = 0; k < Model.Kinds; k++)
                {
                    total += ShortPoints * Short(d, k);
                }
            }

            return total;
        }

        private void Load(sbyte[][] rows)
        {
            for (var p = 0; p < model.People; p++)
            {
                for (var d = 0; d < model.Days; d++)
                {
                    if (Rows[p][d] != rows[p][d])
                    {
                        Set(p, d, rows[p][d]);
                    }
                }
            }

            for (var p = 0; p < model.People; p++)
            {
                Recount(p);
            }
        }

        private double Next()
        {
            _random ^= _random >> 12;
            _random ^= _random << 25;
            _random ^= _random >> 27;
            return (_random * 0x2545F4914F6CDD1DUL >> 11) / (double)(1UL << 53);
        }

        private int Next(int below) => (int)(Next() * below);
    }
}
