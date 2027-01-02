public sealed record Purchase(Material Material, int Amount);

/// <summary>A change that waits for a person.</summary>
/// <param name="Sequence">The orders to put first, or empty.</param>
/// <param name="Before">What is late without it.</param>
/// <param name="After">What is late with it.</param>
public sealed record Proposal(string Why, IReadOnlyList<int> Sequence, IReadOnlyList<Purchase> Purchases, Late Before, Late After);

/// <summary>
/// The planner: an agent that tries running orders and purchases in the simulation when orders are late, and proposes
/// the best it found. The simulation says what a plan does, and a person decides whether to use it.
/// </summary>
public partial class SawdustApp
{
    private const int MostTries = 10;

    // Waits, so that several changes in one request start the planner only once
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(3);

    private readonly Reactive<Proposal?> _proposal = new(null);

    // What people asked the desk to buy. It has a place of its own, so that the planner's plan doesn't replace it
    private readonly Reactive<Proposal?> _purchase = new(null);
    private readonly Reactive<bool> _planning = new(false);
    private CancellationTokenSource _plan = new();

    public sealed class Plan
    {
        [Description("Order numbers in the order they should go to the saw. Empty to keep the present order")]
        public List<int> Sequence { get; set; } = [];

        [Description("What to buy. Empty for nothing")]
        public List<PlannedPurchase> Purchases { get; set; } = [];

        [Description("One plain sentence of at most 16 words, as one says it on the floor, such as \"Make the red tables right after the red stools, and Bar Tuuli gets theirs in time\". Customers by name, no order numbers")]
        public string Why { get; set; } = "";
    }

    public sealed class PlannedPurchase
    {
        public Material Material { get; set; }

        [Description("Pieces, and litres for paint")]
        public double Amount { get; set; }
    }

    /// <summary>The plan of a new workshop, which was made beforehand and is run like any other before it is shown.</summary>
    private static Proposal? OpeningProposal()
    {
        Purchase[] purchases = [.. Rules.OpeningPurchases.Select(p => new Purchase(p.Material, p.Amount))];
        var why = Rules.Sentence("", null, Rules.Opening, Rules.OpeningSequence, [.. purchases.Select(p => Names.Of(p.Material, p.Amount))]);
        var proposal = new Proposal(why, Rules.OpeningSequence, purchases, default, default);
        return why.Length > 0 && Helps(Rules.Opening, ref proposal) ? proposal : null;
    }

    /// <summary>Drops a proposal that no longer helps, and looks for a new one when orders are late.</summary>
    /// <param name="by">The person whose change it follows. Without one no planner starts, so that opening a page costs nothing.</param>
    /// <param name="isAsked">Whether the person asked for a plan, and so is told when there is none for them today.</param>
    private void Replan(By? by, bool isAsked = false)
    {
        CancellationToken stop;

        lock (_gate)
        {
            _plan.Cancel();
            _plan = new CancellationTokenSource();
            stop = _plan.Token;
            _planning.Value = false;

            if (_proposal.Value is { } proposal)
            {
                _proposal.Value = Helps(_factory.Value, ref proposal) ? proposal : null;
            }

            if (_purchase.Value is { } purchase)
            {
                _purchase.Value = Helps(_factory.Value, ref purchase) ? purchase : null;
            }
        }

        if (by is { } who && _proposal.Value == null && Rules.Lateness(_factory.Value) > 0)
        {
            PlanAsync(who, isAsked, stop).ObserveInBackground();
        }
    }

    private string AskPlanner(By by)
    {
        if (Rules.Lateness(_factory.Value) == 0)
        {
            return "No order is late, so there is nothing to plan.";
        }

        _proposal.Value = null;
        Replan(by, isAsked: true);
        return "The planner is looking. Its plan comes to the screen if it finds a better one.";
    }

    private async Task PlanAsync(By by, bool isAsked, CancellationToken stop)
    {
        _planning.Value = true;

        try
        {
            await Task.Delay(Settling, stop);

            // The person left while the planner waited, so nothing is paid for them
            if (app.Clients[by.Client] == null)
            {
                return;
            }

            if (await WhyNotAsync(by.UserId, Costly.Plan) is { } enough)
            {
                if (isAsked)
                {
                    _problem.SetFor(by.Client, enough);
                }

                return;
            }

            var factory = _factory.Value;
            var plan = await Emerge.Run<Plan>(LLMModel.Gemini38Flash, pass =>
            {
                pass.SystemPrompt = $"""
                    You plan the work of a small workshop. Some orders will be late. Find the running order, and the purchases if material is missing, with the least lateness in all.

                    - try_plan runs the real workshop ahead and says when each order is ready. Try several plans before you answer, and answer with the best one you tried.
                    - The lathe is the slowest station. A new colour stops the paint booth for {Simulation.ColourChange} minutes, so orders of one colour go well together.
                    - Buy only what is missing. A purchase takes {Clock.Length(Rules.DeliveryTime)} to arrive.
                    - When nothing you try is better, answer with an empty plan.
                    """;
                pass.Command = Books(factory);
                pass.MaxToolCalls = MostTries;
                pass.MaxWallTime = TimeSpan.FromSeconds(60);
                pass.AddTool(Tool.Of("try_plan", "Runs the workshop ahead with a plan and changes nothing. sequence: order numbers, first to the saw first. purchases: such as \"Red 12, Legs 40\", or empty. Paint in litres",
                    (int[] sequence, string purchases) => Try(factory, sequence, purchases)));
            }, stop);

            Purchase[] purchases = [.. plan.Purchases.Select(p => new Purchase(p.Material, ToStock(p.Material, p.Amount)))];

            // Every screen of the workshop shows the sentence, so it is checked like a name
            var why = Rules.Sentence(plan.Why, await Guard.IsFitAsync(plan.Why), factory, plan.Sequence, [.. purchases.Select(p => Names.Of(p.Material, p.Amount))]);
            stop.ThrowIfCancellationRequested();
            Propose(new Proposal(why, plan.Sequence, purchases, default, default));
        }
        catch (Exception) when (stop.IsCancellationRequested)
        {
            // Something changed, and the planner started again with that
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Planning failed in workshop {RoomTag}: {e.GetType().Name}");
        }
        finally
        {
            if (!stop.IsCancellationRequested)
            {
                _planning.Value = false;
            }
        }
    }

    private static string Try(Factory factory, int[] sequence, string purchases)
    {
        try
        {
            var bought = purchases.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(p =>
            {
                var words = p.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return words.Length == 2 && Enum.TryParse<Material>(words[0], ignoreCase: true, out var material) && double.TryParse(words[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount)
                    ? new Purchase(material, ToStock(material, amount))
                    : throw new RefusedException($"Write a purchase as \"Red 12\", not \"{p}\".");
            });
            var after = With(factory, sequence, [.. bought]);
            return $"Late in all: {Rules.Lateness(after)} minutes, now {Rules.Lateness(factory)}.\n{Orders(after)}";
        }
        catch (RefusedException refused)
        {
            return $"Refused: {refused.Message}";
        }
    }

    private static Factory With(Factory factory, IReadOnlyList<int> sequence, IReadOnlyList<Purchase> purchases)
    {
        var ordered = sequence.Count == 0 ? factory : Rules.Sequence(factory, sequence);
        return purchases.Aggregate(ordered, (f, p) => Rules.Buy(f, p.Material, p.Amount));
    }

    /// <summary>Puts a proposal on the screen if it does what it says.</summary>
    private void Propose(Proposal proposal)
    {
        lock (_gate)
        {
            if (Helps(_factory.Value, ref proposal))
            {
                _proposal.Value = proposal;
            }
        }

        if (_proposal.Value == proposal && proposal.Sequence.Count > 0)
        {
            Announce("The planner has a plan.");
        }
    }

    // A purchase that a person asked for may help nothing yet, so only a plan has to make orders less late
    private static bool Helps(Factory factory, ref Proposal proposal)
    {
        try
        {
            var sequence = proposal.Sequence.Where(n => factory.Find(n) is { IsOpen: true }).ToList();
            proposal = proposal with { Sequence = sequence, Before = Rules.LateOrders(factory), After = Rules.LateOrders(With(factory, sequence, proposal.Purchases)) };
            return proposal.After.Minutes < proposal.Before.Minutes || (sequence.Count == 0 && proposal.Purchases.Count > 0);
        }
        catch (RefusedException)
        {
            // The books have changed so that it can't be done any more
            return false;
        }
    }

    private void Approve(Reactive<Proposal?> place)
    {
        Proposal? proposal;

        lock (_gate)
        {
            proposal = place.Value;
            place.Value = null;
        }

        if (proposal == null)
        {
            return;
        }

        var request = Guid.NewGuid();

        try
        {
            Change(f =>
            {
                // Orders of the plan may have been finished while it waited
                var current = proposal;
                return Helps(f, ref current) ? With(f, current.Sequence, current.Purchases) : throw new RefusedException("The workshop has moved on, so that no longer helps.");
            }, request, Me);
        }
        catch (RefusedException)
        {
            Replan(null);
            throw;
        }

        _exchange.Value = new Exchange(proposal.Why, "Done", request);
    }
}
