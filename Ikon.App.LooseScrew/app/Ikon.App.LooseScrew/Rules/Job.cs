/// <summary>Where a job stands.</summary>
public enum Phase
{
    /// <summary>A model is looking at the photo.</summary>
    Looking,

    /// <summary>The model could not tell what it was looking at. There is no diagnosis and no card.</summary>
    Unsure,

    /// <summary>The model said what it sees and asked one or two questions.</summary>
    Asking,

    /// <summary>A model is writing the job card.</summary>
    Writing,

    /// <summary>The model saw the thing and could not tell what is wrong with it. There is no card.</summary>
    NoCard,

    /// <summary>The card is there: the fault, what is needed, how long, the steps.</summary>
    Card,
    Steps,
    Done,

    /// <summary>The job is one that this app never walks anybody through.</summary>
    Refused,
}

public sealed record Question(string Text, IReadOnlyList<string> Options);

/// <summary>What a model made of the photo.</summary>
/// <param name="Thing">What the thing is, in a few words.</param>
/// <param name="Says">One sentence about what it sees.</param>
public sealed record Seen(string Thing, string Says, IReadOnlyList<Question> Questions);

/// <param name="IsPart">A part to fit, which may have to be bought. Otherwise a tool.</param>
public sealed record Item(string Name, bool IsPart);

/// <param name="Do">The one action of the step.</param>
/// <param name="Result">What it looks like when the step is done. A photo check compares with this.</param>
/// <param name="Caution">A warning for this step, or empty.</param>
public sealed record Step(string Do, string Result, int Minutes, Diagram Diagram, string Caution);

public sealed record Card(string Fault, IReadOnlyList<Item> Items, IReadOnlyList<Step> Steps)
{
    /// <summary>How long the job takes: the steps' minutes added up here, and rounded up to five.</summary>
    public int Minutes => (Steps.Sum(s => s.Minutes) + 4) / 5 * 5;
}

/// <summary>What a photo check found.</summary>
public enum Looks
{
    Right,
    NotYet,
    CantTell,
}

public sealed record Checked(int Step, Looks Looks, string Says);

/// <summary>
/// One repair, from the photo to the last step. It decides what may happen next: a model's answer is only taken in the phase that asked for it,
/// a hazard ends the job whatever else the model said and wherever the person has got to, and a step is only left from the step the person was looking at.
/// It is not safe for two threads at once: the app holds a lock around it.
/// </summary>
public sealed class Job
{
    public const int MostQuestions = 2;

    public required string Id { get; init; }

    /// <summary>When the job began. Nothing of it is saved for somebody who has deleted their data since.</summary>
    public required DateTimeOffset Since { get; init; }

    /// <summary>Which sample job this is, or null for a job from a photo.</summary>
    public string? Sample { get; init; }

    /// <summary>What the person wrote with the photo. Theirs alone: it is never put behind a link.</summary>
    public string Note { get; init; } = "";

    /// <summary>Goes up with every change. The statement that saves the job writes it only over an older version of the same job, so a late save never puts an earlier step back.</summary>
    public long Version { get; set; }

    public Phase Phase { get; set; }

    public Seen? Seen { get; set; }

    public List<string> Answers { get; set; } = [];

    public Card? Card { get; set; }

    /// <summary>The numbers of the tools and parts that the person has ticked as at hand.</summary>
    public SortedSet<int> Have { get; set; } = [];

    public int StepIndex { get; set; }

    public Checked? Check { get; set; }

    public List<Hazard> Hazards { get; set; } = [];

    /// <summary>What the model said when it was not sure, in its own sentence.</summary>
    public string Says { get; set; } = "";

    public static Job Begin(string id, DateTimeOffset now, string note) => new() { Id = id, Since = now, Note = note, Phase = Phase.Looking };

    /// <summary>A sample job: its card is written already, so it needs no camera and no model.</summary>
    public static Job Begin(string id, DateTimeOffset now, Sample sample) => new() { Id = id, Since = now, Sample = sample.Key, Phase = Phase.Asking, Seen = sample.Seen };

    /// <summary>Where the job stands: its phase and, in some phases, the question or the step. A page sends back the moment it showed with every action, so that an answer or a step meant for an earlier moment can be ignored.</summary>
    [JsonIgnore]
    public string Moment => Phase switch { Phase.Asking => $"{Id}:ask:{Answers.Count}", Phase.Steps => $"{Id}:step:{StepIndex}", _ => $"{Id}:{Phase}" };

    /// <summary>Whether a page's action was made for this job, whatever its step. A tick and "End" hold for the whole job.</summary>
    public bool IsFor(string moment) => moment.StartsWith($"{Id}:", StringComparison.Ordinal);

    /// <summary>
    /// Everything the job holds in words: the person's note and answers, and what the models wrote. The safety rules read a new text together with these,
    /// because the car may be named in one and its brake in another.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string> Words =>
    [
        Note, .. Answers, Seen?.Thing ?? "", Seen?.Says ?? "", .. (Seen?.Questions ?? []).SelectMany(q => q.Options.Append(q.Text)),
        Card?.Fault ?? "", .. (Card?.Items ?? []).Select(i => i.Name), .. (Card?.Steps ?? []).SelectMany(s => new[] { s.Do, s.Result, s.Caution }),
    ];

    [JsonIgnore]
    public Question? Asked => Phase == Phase.Asking && Seen is { } seen && Answers.Count < seen.Questions.Count ? seen.Questions[Answers.Count] : null;

    /// <summary>The tools and parts not ticked yet.</summary>
    [JsonIgnore]
    public IReadOnlyList<Item> Missing => Card is { } card ? [.. card.Items.Where((_, i) => !Have.Contains(i))] : [];

    /// <summary>The model has looked at the photo.</summary>
    /// <param name="seen">What it saw, or null when it was not sure what it was looking at.</param>
    /// <returns>False when the job no longer waits for a look, so nothing changed.</returns>
    public bool See(Seen? seen, IReadOnlyList<Hazard> hazards, string says = "")
    {
        if (Phase != Phase.Looking)
        {
            return false;
        }

        if (Stop(hazards))
        {
            return true;
        }

        if (seen == null)
        {
            (Phase, Says) = (Phase.Unsure, says);
        }
        else
        {
            Seen = seen with { Questions = [.. seen.Questions.Take(MostQuestions)] };
            Phase = Seen.Questions.Count == 0 ? Phase.Writing : Phase.Asking;
        }

        Version++;
        return true;
    }

    /// <param name="question">The number of the question that the page showed.</param>
    /// <param name="hazards">What the safety rules found in the answer.</param>
    /// <returns>False when that question is not the one being asked.</returns>
    public bool Answer(int question, string answer, IReadOnlyList<Hazard> hazards)
    {
        if (Asked == null || question != Answers.Count)
        {
            return false;
        }

        Answers.Add(answer);

        if (!Stop(hazards) && Answers.Count == Seen!.Questions.Count)
        {
            Phase = Phase.Writing;
        }

        Version++;
        return true;
    }

    /// <summary>A model has written the card, or could not tell what is wrong.</summary>
    /// <param name="card">Null when it could not tell.</param>
    /// <returns>False when the job no longer waits for a card.</returns>
    public bool Write(Card? card, IReadOnlyList<Hazard> hazards, string says = "")
    {
        if (Phase != Phase.Writing)
        {
            return false;
        }

        if (Stop(hazards))
        {
            return true;
        }

        if (card == null)
        {
            (Phase, Says) = (Phase.NoCard, says);
        }
        else
        {
            (Phase, Card) = (Phase.Card, card);
        }

        Version++;
        return true;
    }

    /// <param name="moment">The moment that the page showed. A tick holds for the whole job, so only the job must be the same.</param>
    /// <param name="has">What the tick is set to, so that the same press sent twice changes nothing the second time.</param>
    public bool Tick(string moment, int item, bool has)
    {
        if (!IsFor(moment) || Phase is not (Phase.Card or Phase.Steps) || item < 0 || item >= Card!.Items.Count || Have.Contains(item) == has)
        {
            return false;
        }

        _ = has ? Have.Add(item) : Have.Remove(item);
        Version++;
        return true;
    }

    /// <param name="moment">The moment that the page showed when "Start" was pressed or said.</param>
    public bool Start(string moment)
    {
        if (Phase != Phase.Card || moment != Moment)
        {
            return false;
        }

        (Phase, StepIndex, Check) = (Phase.Steps, 0, null);
        Version++;
        return true;
    }

    /// <param name="moment">The moment that the page showed when "Next" was pressed or said. The voice and the button may both say it for one step, and then it moves one step.</param>
    public bool Next(string moment)
    {
        if (Phase != Phase.Steps || moment != Moment)
        {
            return false;
        }

        if (StepIndex == Card!.Steps.Count - 1)
        {
            Phase = Phase.Done;
        }
        else
        {
            StepIndex++;
        }

        Check = null;
        Version++;
        return true;
    }

    /// <summary>One step back, or from the card's end back to its last step.</summary>
    /// <param name="moment">The moment that the page showed when "Back" was pressed or said.</param>
    public bool Back(string moment)
    {
        if (moment != Moment)
        {
            return false;
        }

        if (Phase == Phase.Done)
        {
            Phase = Phase.Steps;
        }
        else if (Phase == Phase.Steps && StepIndex > 0)
        {
            StepIndex--;
        }
        else if (Phase == Phase.Steps)
        {
            Phase = Phase.Card;
        }
        else
        {
            return false;
        }

        Check = null;
        Version++;
        return true;
    }

    /// <summary>A model has compared a photo with what a step should have achieved.</summary>
    /// <param name="step">The step that the photo was taken for.</param>
    /// <param name="hazards">A hazard ends the job also when the person has gone on to another step, back to the card or to the end: the warning is about the job, not the step.</param>
    /// <returns>False when the person has left that step since and no hazard was found, so the verdict is about nothing they see.</returns>
    public bool Judge(int step, Looks looks, string says, IReadOnlyList<Hazard> hazards)
    {
        if (Phase is Phase.Card or Phase.Steps or Phase.Done && Stop(hazards))
        {
            return true;
        }

        if (Phase != Phase.Steps || step != StepIndex)
        {
            return false;
        }

        Check = new Checked(step, looks, says);
        Version++;
        return true;
    }

    private bool Stop(IReadOnlyList<Hazard> hazards)
    {
        if (hazards.Count == 0)
        {
            return false;
        }

        // The steps go too: what is refused is not kept where a page could show it
        (Phase, Hazards, Card, Check) = (Phase.Refused, [.. hazards], null, null);
        Version++;
        return true;
    }

    private static readonly JsonSerializerOptions Format = new() { Converters = { new JsonStringEnumConverter() } };

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    /// <returns>The job, or null when the text is not one. A job that was waiting for a model when it was saved waits for nothing now, so it is not brought back.</returns>
    public static Job? FromJson(string json)
    {
        try
        {
            var job = JsonSerializer.Deserialize<Job>(json, Format);
            var isWhole = job is { Id.Length: > 0 } && job.Phase switch
            {
                Phase.Looking or Phase.Writing => false,
                Phase.Asking => job.Seen is { Questions.Count: > 0 } && job.Answers.Count < job.Seen.Questions.Count,
                Phase.Card or Phase.Steps or Phase.Done => job.Card is { Steps.Count: > 0 } && job.StepIndex >= 0 && job.StepIndex < job.Card.Steps.Count && job.Hazards.Count == 0,
                Phase.Refused => job.Hazards.Count > 0 && job.Card == null,
                _ => true,
            };
            return isWhole ? job : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
