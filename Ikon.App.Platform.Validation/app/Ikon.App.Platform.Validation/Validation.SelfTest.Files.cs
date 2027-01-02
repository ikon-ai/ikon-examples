public partial class Validation
{
    // A public repo file whose name needs URL escaping. Deployed, the app reads it back from its own
    // URL, so this also proves the frontend serves such a name
    private const string SelfTestOddPublicFile = "validation/take #2.txt";
    private const string SelfTestOddPublicText = "validation take #2";

    private static readonly HttpClient _selfTestFilesHttp = new() { Timeout = TimeSpan.FromSeconds(8) };

    private async Task<string> SelfTestRepoFilesAsync()
    {
        var dataFiles = (await app.Files.Private.ListAsync()).Where(entry => entry.IsShipped).Select(entry => entry.Path).ToList();
        Expect(dataFiles.Contains("audio.raw") && dataFiles.Contains("whoosh.mp3"), $"data/ lists {string.Join(", ", dataFiles)}, without audio.raw and whoosh.mp3");
        Expect(!dataFiles.Contains("README.md"), "private/README.md is listed as one of the app's files");

        // audio.raw is offloaded to the Asset store. A deployment or a run that failed to restore it
        // would hand the app the pointer's JSON instead of the audio
        var audio = await app.Files.Private.ReadBytesAsync("audio.raw");
        Expect(audio.Length > 1024 && Ikon.Common.Assets.AssetPointer.TryParse(System.Text.Encoding.UTF8.GetString(audio)) is null, $"private/audio.raw holds {audio.Length} bytes that are not the restored audio");
        var streamedAudio = await ReadStreamedAsync(app.Files.Private, "audio.raw");
        Expect(streamedAudio.AsSpan().SequenceEqual(audio), $"OpenReadAsync gave {streamedAudio.Length} bytes for private/audio.raw, ReadBytesAsync {audio.Length}");

        await ExpectThrowsAsync<InvalidOperationException>(() => app.Files.Private.GetUrlAsync("whoosh.mp3"), "a URL for a private repo file");
        await ExpectThrowsAsync<InvalidOperationException>(() => app.Files.Private.WriteTextAsync("whoosh.mp3", "x"), "a write over a shipped private file");

        var publicFiles = (await app.Files.Public.ListAsync()).Where(entry => entry.IsShipped).Select(entry => entry.Path).ToList();
        Expect(publicFiles.Contains("favicon-32.png") && publicFiles.Contains(SelfTestOddPublicFile), $"public/ lists {publicFiles.Count} files, without favicon-32.png or {SelfTestOddPublicFile}");

        // Deployed, only the file list the deploy wrote says which public paths ship
        await ExpectThrowsAsync<InvalidOperationException>(() => app.Files.Public.WriteTextAsync(SelfTestOddPublicFile, "x"), "a write over a shipped public file");

        var url = await app.Files.Public.GetUrlAsync(SelfTestOddPublicFile);
        Expect(url == "/validation/take%20%232.txt", $"GetUrlAsync gave {url} for {SelfTestOddPublicFile}");

        var text = await app.Files.Public.ReadTextAsync(SelfTestOddPublicFile);
        Expect(text == SelfTestOddPublicText, $"{SelfTestOddPublicFile} read as '{OneLine(text)}'");
        var streamedText = System.Text.Encoding.UTF8.GetString(await ReadStreamedAsync(app.Files.Public, SelfTestOddPublicFile));
        Expect(streamedText == SelfTestOddPublicText, $"OpenReadAsync read {SelfTestOddPublicFile} as '{OneLine(streamedText)}'");
        Expect(!await app.Files.Public.ExistsAsync("validation/no-such-file.txt"), "a missing public file was reported to exist");

        await ExpectThrowsAsync<ArgumentException>(() => app.Files.Private.ReadBytesAsync("../ikon-config.development.toml"), "a path with '..'");

        return $"data/ lists {dataFiles.Count} files with audio.raw restored ({audio.Length} bytes, the same streamed); public/ lists {publicFiles.Count}, and '{SelfTestOddPublicFile}' has URL {url} and reads back whole and streamed; '..' refused";
    }

    private static async Task<byte[]> ReadStreamedAsync(AppFileTree tree, string path)
    {
        await using var stream = await tree.OpenReadAsync(path);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    // The page shows the message to anyone, so it names the server and leaves out the path, which can carry a signature
    private static async Task<byte[]> FetchSelfTestFileAsync(string url)
    {
        try
        {
            return await _selfTestFilesHttp.GetByteArrayAsync(url);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new SelfTestFailure($"could not fetch from {new Uri(url).GetLeftPart(UriPartial.Authority)}: {ex.GetBaseException().Message}");
        }
    }

    private async Task<string> SelfTestDataFilesAsync()
    {
        var path = $"selftest/{Guid.NewGuid():N}.bin";
        var bytes = new byte[4096];
        Random.Shared.NextBytes(bytes);
        bytes[0] = 0;

        try
        {
            await app.Files.Private.WriteBytesAsync(path, bytes, "application/octet-stream");
            Expect(await app.Files.Private.ExistsAsync(path), $"{path} does not exist after the write");
            Expect((await app.Files.Private.ReadBytesAsync(path)).AsSpan().SequenceEqual(bytes), $"{path} read back other bytes");
            Expect((await ReadStreamedAsync(app.Files.Private, path)).AsSpan().SequenceEqual(bytes), $"OpenReadAsync read {path} back as other bytes");
            var listed = (await app.Files.Private.ListAsync("selftest")).SingleOrDefault(entry => entry.Path == path);
            Expect(listed is { IsShipped: false } && listed.Size == bytes.Length, $"ListAsync(\"selftest\") does not list {path} as a written file of {bytes.Length} bytes");

            var signed = await app.Files.Private.GetUrlAsync(path);
            Expect((await FetchSelfTestFileAsync(signed)).AsSpan().SequenceEqual(bytes), $"the signed URL of {path} served other bytes");
        }
        finally
        {
            await app.Files.Private.DeleteAsync(path);
        }

        Expect(!await app.Files.Private.ExistsAsync(path), $"{path} still exists after the delete");
        return $"{path}: written, listed, read back whole and streamed, fetched by signed URL and deleted";
    }

    private async Task<string> SelfTestPublicFilesAsync()
    {
        var path = $"selftest/{Guid.NewGuid():N} #1.txt";
        var text = $"written {DateTime.UtcNow:O}";

        try
        {
            await app.Files.Public.WriteTextAsync(path, text);
            Expect(await app.Files.Public.ReadTextAsync(path) == text, $"{path} read back other text");

            var absolute = await app.Files.Public.GetAbsoluteUrlAsync(path);
            Expect(System.Text.Encoding.UTF8.GetString(await FetchSelfTestFileAsync(absolute)) == text, $"{absolute} served other text");
        }
        finally
        {
            await app.Files.Public.DeleteAsync(path);
        }

        Expect(!await app.Files.Public.ExistsAsync(path), $"{path} still exists after the delete");
        return $"'{path}': written, read back, fetched by its absolute URL and deleted";
    }
}
