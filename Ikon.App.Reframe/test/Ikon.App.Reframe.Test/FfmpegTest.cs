namespace Ikon.App.Reframe.Test;

public class FfmpegTest
{
    private const string Source = "https://files.example.com/users/u1/sources/abc.mp4?signature=SECRET";

    [Fact]
    public void What_ffmpeg_printed_is_logged_without_the_address_that_opens_the_video()
    {
        string log = $"[in#0 @ 0x1] Error opening input: Invalid data\nError opening input file {Source}.\n";

        string scrubbed = Ffmpeg.Scrub(log, Source);

        Assert.DoesNotContain("SECRET", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("files.example.com", scrubbed, StringComparison.Ordinal);
        Assert.Contains("Invalid data", scrubbed, StringComparison.Ordinal);
    }

    [Fact]
    public void An_address_that_ffmpeg_rewrote_or_was_sent_to_is_not_logged_either()
    {
        string scrubbed = Ffmpeg.Scrub("[https @ 0x2] Opening 'HTTPS://files.example.com/users/u1/sources/abc.mp4?signature=OTHER' for reading", Source);

        Assert.DoesNotContain("OTHER", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("users/u1", scrubbed, StringComparison.Ordinal);
    }

    // ffmpeg applies these two options only to the input that follows them, so their place is the rule
    [Fact]
    public void Every_source_is_read_only_as_a_video_container_and_only_from_a_disk_or_over_https()
    {
        var arguments = Ffmpeg.Input(Source).ToList();

        Assert.Equal(Source, arguments[^1]);
        Assert.Equal("-i", arguments[^2]);
        Assert.Equal("file,https,tls,tcp,crypto", arguments[arguments.IndexOf("-protocol_whitelist") + 1]);

        string[] formats = arguments[arguments.IndexOf("-format_whitelist") + 1].Split(',');
        Assert.Contains("mov", formats);
        Assert.Contains("matroska", formats);
        Assert.DoesNotContain("hls", formats);
        Assert.DoesNotContain("concat", formats);
    }
}
