/// <summary>Missions: the ready ones, and those an AI designs from a wish and the rules then build, prove and, if need be, repair or refuse.</summary>
public partial class DeepSixApp
{
    private const int LongestWish = 160;
    private static readonly TimeSpan LongestDesign = TimeSpan.FromSeconds(15);

    private readonly ClientReactive<bool> _isMissions = new(false);
    private readonly ClientReactive<string> _wish = new("");
    private readonly ClientReactive<bool> _isMaking = new(false);

    /// <summary>What became of the last wish: the mission, or why there is none.</summary>
    private readonly ClientReactive<string?> _made = new(null);

    [ServerOnly]
    private readonly ClientReactive<IReadOnlyList<MissionCard>> _missions = new([]);

    private async Task LoadMissionsAsync(int client, string userId)
    {
        try
        {
            var missions = await ReadMissionsAsync(userId).WaitAsync(LongestRead);

            if (app.Clients[client] != null)
            {
                _missions.SetFor(client, [.. missions.Select(m => new MissionCard(m.Id, m.Name, m.Brief))]);
            }
        }
        catch (Exception e)
        {
            // The ready missions are there anyway
            Log.Instance.Error($"The missions of user {userId} could not be read: {e.GetType().Name}");
        }
    }

    /// <returns>A ready mission, or one that somebody made, or null when it is gone or can't be read, after the page has been told.</returns>
    private async Task<Mission?> FindMissionAsync(int client, string id)
    {
        if (ReadyMissions.All.FirstOrDefault(m => m.Id == id) is { } ready)
        {
            return ready;
        }

        try
        {
            if (await ReadMissionAsync(id).WaitAsync(LongestRead) is { } mission)
            {
                return mission;
            }

            _problem.SetFor(client, "That mission is gone. The ready ones are still here.");
        }
        catch (Exception e)
        {
            Log.Instance.Error($"Mission {Short(id)} could not be read: {e.GetType().Name}");
            _problem.SetFor(client, "That mission couldn't be loaded. The ready ones are still here.");
        }

        return null;
    }

    /// <summary>An AI fills in a form from the wish, the rules build the dive from it, and a computer crew has to survive it before anybody may play it.</summary>
    private async Task MakeMissionAsync()
    {
        var (client, userId) = (ReactiveScope.ClientId, ReactiveScope.UserId);
        var wish = _wish.Value.Trim();
        wish = (wish.Length > LongestWish ? wish[..LongestWish] : wish).Replace('«', '"').Replace('»', '"');

        if (wish.Length == 0 || _isMaking.Value)
        {
            return;
        }

        if (await WhyNotAsync(userId, Costly.Mission) is { } reason)
        {
            _made.Value = reason;
            return;
        }

        _isMaking.Value = true;
        _made.Value = null;
        var since = DateTimeOffset.UtcNow;

        try
        {
            var design = await Emerge.Run<MissionDesign>(Mind, pass =>
            {
                pass.SystemPrompt = Script.Mission;
                pass.Command = $"The wish: «{wish}»";
                pass.ReasoningEffort = ReasoningEffort.None;
                pass.MaxWallTime = LongestDesign;
            }).AsTask().WaitAsync(LongestDesign);
            var id = NewId();

            // A few thousand steps of the dive for each of several crews: off the thread that the pages are served from
            var mission = await Task.Run(() => Proof.Repair(MissionMaker.Build(design, Random.Shared.Next(), id)));

            if (mission == null)
            {
                _made.SetFor(client, "No crew could survive that dive, so it was thrown away. Try another wish.");
                return;
            }

            // Nothing is kept for somebody who has deleted their data since they asked
            if (await _keeping.KeepAsync(userId, since, async () => await SaveMissionAsync(userId, mission, since) ? mission : null) == null || app.Clients[client] == null)
            {
                return;
            }

            _missions.SetFor(client, [new MissionCard(mission.Id, mission.Name, mission.Brief), .. _missions.ValueFor(client).Take(11)]);
            _made.SetFor(client, $"{mission.Name} is ready.");
            _wish.SetFor(client, "");
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"No mission from a wish of user {userId}: {e.GetType().Name}");

            if (app.Clients[client] != null)
            {
                _made.SetFor(client, "The mission couldn't be made. Try again.");
            }
        }
        finally
        {
            if (app.Clients[client] != null)
            {
                _isMaking.SetFor(client, false);
            }
        }
    }
}
