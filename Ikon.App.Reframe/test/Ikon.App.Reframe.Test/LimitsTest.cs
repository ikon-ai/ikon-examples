namespace Ikon.App.Reframe.Test;

public class LimitsTest
{
    [Theory]
    [InlineData(Costly.Upload)]
    [InlineData(Costly.Search)]
    [InlineData(Costly.Export)]
    public void A_day_gives_exactly_as_many_as_it_says(Costly what)
    {
        Assert.Null(Limits.WhyNot(what, Limits.Most(what)));
        Assert.NotNull(Limits.WhyNot(what, Limits.Most(what) + 1));
    }

    [Fact]
    public void A_full_shelf_takes_no_more_videos()
    {
        Assert.Null(Limits.WhyNotAnother(Limits.MostKept - 1));
        Assert.NotNull(Limits.WhyNotAnother(Limits.MostKept));
    }

    [Fact]
    public void A_video_longer_than_the_limit_is_not_taken()
    {
        Assert.Null(Limits.WhyNotVideo(new VideoInfo(1920, 1080, Limits.MaxMinutes * 60, true)));
        Assert.NotNull(Limits.WhyNotVideo(new VideoInfo(1920, 1080, Limits.MaxMinutes * 60 + 1, true)));
    }

    [Fact]
    public void A_video_is_deleted_ninety_days_after_its_owner_last_came_and_an_upload_that_never_arrived_after_a_day()
    {
        var now = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.False(Limits.IsLeft(now.AddDays(-89), isFinished: true, now));
        Assert.True(Limits.IsLeft(now.AddDays(-91), isFinished: true, now));
        Assert.False(Limits.IsLeft(now.AddHours(-23), isFinished: false, now));
        Assert.True(Limits.IsLeft(now.AddHours(-25), isFinished: false, now));
    }

    [Fact]
    public void Files_that_no_video_points_at_go_once_everything_of_their_person_is_old()
    {
        var now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var old = now.AddDays(-91);
        var files = new (string, DateTimeOffset?)[]
        {
            // Never came back: nothing of theirs has a row
            ("users/left/sources/a.mp4", old), ("users/left/exports/a.mp4", old),
            // Came back: the video has a row, and an export that a deletion elsewhere left behind has none
            ("users/back/sources/b.mp4", old), ("users/back/exports/gone.mp4", old),
            // Still adds videos, so nothing of theirs goes yet
            ("users/busy/sources/c.mp4", old), ("users/busy/sources/d.mp4", now.AddDays(-2)),
            ("users/unknown/sources/e.mp4", null),
        };

        var strays = Limits.Strays(files, new HashSet<string> { "users/back/sources/b.mp4", "users/back/exports/b.mp4" }, now);

        Assert.Equal(["users/back/exports/gone.mp4", "users/left/exports/a.mp4", "users/left/sources/a.mp4"], strays.Order());
    }

    [Fact]
    public void Nothing_without_a_row_is_deleted_until_ninety_days_after_the_first_sweep()
    {
        var first = new DateTime(2027, 1, 1, 3, 50, 0, DateTimeKind.Utc);

        Assert.False(Limits.MaySweepStrays(first, first));
        Assert.False(Limits.MaySweepStrays(first, first.AddDays(89)));
        Assert.True(Limits.MaySweepStrays(first, first.AddDays(90)));
    }

    [Fact]
    public void The_old_lists_looked_for_are_those_of_the_people_whose_files_went()
    {
        Assert.Equal(["left", "back"], Limits.OwnersOf(["users/left/sources/a.mp4", "users/left/exports/a.mp4", "users/back/exports/gone.mp4", "other/x.mp4"]));
    }

    [Fact]
    public void Only_the_old_list_of_videos_goes_and_no_other_stored_value()
    {
        var now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var old = now.AddDays(-91).UtcDateTime;
        const string list = "0123456789abcdef";
        var files = new (string, DateTime?)[]
        {
            ($"reactive-storage/user/app/identity/left/{list}", old), ("reactive-storage/user/app/identity/left/fedcba9876543210", old),
            ($"reactive-storage/user/app/other/left/{list}", now.AddDays(-3).UtcDateTime), ($"reactive-storage/user/app/third/left/{list}", null),
        };

        Assert.Equal([$"reactive-storage/user/app/identity/left/{list}"], Limits.OldLists(files, list, now));
    }

    [Fact]
    public void A_video_with_few_scenes_shows_three_frames_of_each_long_one()
    {
        var moments = Crop.Moments([(0, 10), (10, 11)], most: 80);

        Assert.Equal([(0, 1.5), (0, 5), (0, 8.5), (1, 10.5)], moments);
    }

    [Fact]
    public void A_video_with_many_scenes_never_shows_more_frames_than_the_limit_and_keeps_its_longest_scenes()
    {
        // 200 scenes of three seconds, and every tenth one lasts ten
        var scenes = new List<(double From, double To)>();

        for (int i = 0; i < 200; i++)
        {
            double from = scenes.Count == 0 ? 0 : scenes[^1].To;
            scenes.Add((from, from + (i % 10 == 0 ? 10 : 3)));
        }

        var moments = Crop.Moments(scenes, most: 80);

        Assert.Equal(80, moments.Count);
        Assert.Equal(80, moments.Select(moment => moment.Scene).Distinct().Count());
        Assert.All(Enumerable.Range(0, 20), i => Assert.Contains(moments, moment => moment.Scene == i * 10));
    }

    [Fact]
    public void A_video_with_one_scene_too_many_for_three_frames_each_still_shows_every_scene()
    {
        var scenes = Enumerable.Range(0, 30).Select(i => ((double)i * 3, (double)i * 3 + 3)).ToList();

        var moments = Crop.Moments(scenes, most: 80);

        Assert.Equal(Enumerable.Range(0, 30), moments.Select(moment => moment.Scene));
    }
}
