using Ikon.App.Pointer.Protocol;

/// <summary>A finished help as numbered steps, as it is kept.</summary>
/// <param name="Steps">The sentences. A step has a picture when its file is there.</param>
public sealed record KeptGuide(string Title, List<GuideStep> Steps);

public sealed record GuideStep(string Say, bool HasPicture);

/// <param name="Path">What stands in the link.</param>
/// <param name="Pictures">An address per step, or null.</param>
public sealed record OpenGuide(string Path, bool IsOwn, KeptGuide Guide, IReadOnlyList<string?> Pictures);

public sealed record GuideName(string Path, string Title);

/// <summary>Guides are the only part of a help that is kept, and only when somebody presses Save. Each is a folder of files in its maker's folder.</summary>
public partial class PointerApp
{
    private const int MostGuides = 50;
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(90);

    private readonly ClientReactive<IReadOnlyList<GuideName>> _guides = new([]);
    private readonly ClientReactive<OpenGuide?> _guide = new(null);
    private readonly ClientReactive<string?> _link = new(null);
    private readonly ClientReactive<bool> _isDeleting = new(false);

    private static string FolderOf(string userId) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"pointer:{userId}")))[..24];

    [GeneratedRegex("^([0-9a-f]{24})-([0-9a-f]{16})$")]
    private static partial Regex GuidePath();

    /// <summary>Keeps the guide with the pictures that the person has seen and approved.</summary>
    private async Task SaveGuideAsync(PointerGuide approved, int client, string userId)
    {
        string title;
        List<string> steps;

        lock (_gate)
        {
            (title, steps) = (_title.ValueFor(client), StepsDone());
        }

        var pictures = approved.Pages.Where(p => p.Picture.Length is > 0 and <= LargestPicture && p.Number >= 1 && p.Number <= steps.Count).DistinctBy(p => p.Number).ToDictionary(p => p.Number, p => p.Picture);

        if (steps.Count == 0)
        {
            return;
        }

        var (folder, id) = (FolderOf(userId), RandomNumberGenerator.GetHexString(16, lowercase: true));

        // The link of an earlier guide must not look like this one's
        _link.SetFor(client, null);
        _problem.SetFor(client, null);

        try
        {
            if (_guides.ValueFor(client).Count >= MostGuides)
            {
                throw new UserException("You have fifty guides. Delete one first.");
            }

            if (!await IsFitAsync(userId, $"{title}\n{string.Join('\n', steps)}", pictures.Values))
            {
                throw new UserException("The safety check found something that others shouldn't see, so the guide wasn't saved.");
            }

            var until = DateTimeOffset.UtcNow + KeptFor;

            foreach (var (number, picture) in pictures)
            {
                await app.Files.Private.WriteBytesAsync($"guides/{folder}/{id}/{number}.jpg", picture, new AppFileWriteOptions { MimeType = "image/jpeg", ExpiresAt = until });
            }

            // Written last: a guide opens and is listed only when this file is there
            var guide = new KeptGuide(title, [.. steps.Select((say, i) => new GuideStep(say, pictures.ContainsKey(i + 1)))]);
            await app.Files.Private.WriteTextAsync($"guides/{folder}/{id}/guide.json", JsonSerializer.Serialize(guide), new AppFileWriteOptions { ExpiresAt = until });
        }
        catch (UserException refused)
        {
            _problem.SetFor(client, refused.Message);
            return;
        }
        catch (Exception e)
        {
            Log.Instance.Warning($"Guide {id} of {folder} was not saved, the person can press Save again: {e.Message}");
            await RemovePartsAsync($"guides/{folder}/{id}");
            _problem.SetFor(client, "The guide wasn't saved. Try again.");
            return;
        }

        _link.SetFor(client, app.JoinUrl(new { guide = $"{folder}-{id}" }));
        await LoadGuidesAsync(client, userId);
    }

    /// <summary>Pictures of a guide that wasn't saved must not stay behind.</summary>
    private async Task RemovePartsAsync(string folder)
    {
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                await app.Files.Private.DeleteFolderAsync(folder, permanently: true);
                return;
            }
            catch (Exception e)
            {
                // After the last attempt the pictures stay until they expire. No page lists or links them
                Log.Instance.Warning($"Attempt {attempt} to delete the parts of {folder} failed: {e.Message}");
                await Task.Delay(TimeSpan.FromSeconds(attempt));
            }
        }
    }

    private async Task LoadGuidesAsync(int client, string userId)
    {
        try
        {
            var folder = FolderOf(userId);
            var files = await app.Files.Private.ListAsync($"guides/{folder}");
            var guides = new List<GuideName>();

            foreach (var file in files.Where(f => f.Path.EndsWith("/guide.json", StringComparison.Ordinal)))
            {
                var id = file.Path.Split('/')[^2];

                try
                {
                    guides.Add(new GuideName($"{folder}-{id}", JsonSerializer.Deserialize<KeptGuide>(await app.Files.Private.ReadTextAsync(file.Path))!.Title));
                }
                catch (Exception e)
                {
                    // It may have been deleted meanwhile. The others are still listed
                    Log.Instance.Warning($"Guide {id} of {folder} could not be read for the list: {e.Message}");
                }
            }

            _guides.SetFor(client, guides);
        }
        catch (Exception e)
        {
            // The help works without the list, and the links still open
            Log.Instance.Warning($"The guides of {FolderOf(userId)} could not be listed: {e.Message}");
        }
    }

    private async Task OpenGuideAsync(int client, string userId, string path)
    {
        if (GuidePath().Match(path) is not { Success: true } match)
        {
            return;
        }

        var (owner, id) = (match.Groups[1].Value, match.Groups[2].Value);
        var folder = $"guides/{owner}/{id}";

        if (!await app.Files.Private.ExistsAsync($"{folder}/guide.json"))
        {
            return;
        }

        var guide = JsonSerializer.Deserialize<KeptGuide>(await app.Files.Private.ReadTextAsync($"{folder}/guide.json"))!;
        var pictures = await Task.WhenAll(guide.Steps.Select(async (step, i) => step.HasPicture ? await app.Files.Private.GetUrlAsync($"{folder}/{i + 1}.jpg") : null));
        _guide.SetFor(client, new OpenGuide(path, owner == FolderOf(userId), guide, pictures));
    }

    /// <summary>Only the maker of a guide can delete it. Its link and its pictures stop working at once.</summary>
    private async Task DeleteGuideAsync(string path)
    {
        if (GuidePath().Match(path) is not { Success: true } match || match.Groups[1].Value != FolderOf(ReactiveScope.UserId))
        {
            throw new UserException("Only the person who made this guide can delete it.");
        }

        await app.Files.Private.DeleteFolderAsync($"guides/{match.Groups[1].Value}/{match.Groups[2].Value}", permanently: true);
        _isDeleting.Value = false;
        _guide.Value = null;
        _guides.Value = [.. _guides.Value.Where(g => g.Path != path)];
    }

    /// <summary>What is kept of a person is their guides, in one folder, and how much they have used today.</summary>
    [Trigger(TriggerEventType.UserErased)]
    internal async Task EraseUserDataAsync(UserDataErasureEventArgs args)
    {
        ForgetUse(args.UserId);
        await app.Files.Private.DeleteFolderAsync($"guides/{FolderOf(args.UserId)}", permanently: true);
    }
}
