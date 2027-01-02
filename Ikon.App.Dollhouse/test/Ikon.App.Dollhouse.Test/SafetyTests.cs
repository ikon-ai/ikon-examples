/// <summary>The rules that keep a day's cost bounded, keep deleted things deleted, and decide what a browser may send to an image model.</summary>
public class SafetyTests
{
    [Fact]
    public void A_day_ends_at_its_last_photo_and_the_next_day_begins_empty()
    {
        var used = new Allowance(100);

        for (var i = 0; i < Allowance.MostPhotos; i++)
        {
            Assert.Null(used.WhyNotPhoto());
            used = used.WithPhoto();
        }

        Assert.NotNull(used.WhyNotPhoto());
        Assert.NotNull(used.On(100).WhyNotPhoto());
        Assert.Null(used.On(101).WhyNotPhoto());
    }

    [Fact]
    public void A_house_needs_room_for_all_of_its_rooms()
    {
        var used = new Allowance(100).WithRooms(Allowance.MostRooms - House.RoomCount);

        Assert.Null(used.WhyNotRooms(House.RoomCount));
        used = used.WithRooms(1);
        Assert.NotNull(used.WhyNotRooms(House.RoomCount));
        Assert.Null(used.WhyNotRooms(1));
        Assert.NotNull(used.WithRooms(House.RoomCount - 1).WhyNotRooms(1));
    }

    [Fact]
    public void Photos_and_rooms_are_counted_apart()
    {
        var used = new Allowance(100).WithRooms(Allowance.MostRooms);

        Assert.Null(used.WhyNotPhoto());
        Assert.Equal((1, Allowance.MostRooms), (used.WithPhoto().Photos, used.WithPhoto().Rooms));
    }

    [Theory]
    [InlineData(2, 2, true)]
    [InlineData(3, 2, false)]
    [InlineData(null, 0, false)]
    public void Work_is_saved_only_for_somebody_who_deleted_nothing_since_it_began(int? now, int begun, bool saved) => Assert.Equal(saved, Keeping.MaySave(now, begun));

    [Fact]
    public void What_a_person_asks_for_is_one_line_of_at_most_300_letters()
    {
        Assert.Equal("a potter and two dogs", Briefing.Words("  a potter\r\n\tand\u0000 two   dogs "));
        Assert.Equal(Briefing.MostLetters, Briefing.Words(new string('a', 5000)).Length);
        Assert.Equal("", Briefing.Words(" \n "));
    }

    [Fact]
    public void Only_a_jpeg_of_a_usable_size_is_taken_as_the_room()
    {
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];
        var large = new byte[RoomPicture.LargestBytes + 1];
        jpeg.CopyTo(large, 0);

        Assert.Equal(jpeg, RoomPicture.Read(Url("image/jpeg", jpeg)));
        Assert.Null(RoomPicture.Read(Url("image/jpeg", png)));
        Assert.Null(RoomPicture.Read(Url("image/png", jpeg)));
        Assert.Null(RoomPicture.Read(Url("image/jpeg", large)));
        Assert.Null(RoomPicture.Read("data:image/jpeg;base64,not base64 at all"));
        Assert.Null(RoomPicture.Read(""));
        Assert.NotNull(RoomPicture.Read(Url("image/jpeg", large[..RoomPicture.LargestBytes])));
    }

    [Fact]
    public void A_picture_that_a_moderation_model_doubts_is_not_used()
    {
        Assert.True(RoomPicture.IsHarmless([("sexual", 0.01), ("violence", 0.2)]));
        Assert.False(RoomPicture.IsHarmless([("sexual", 0.01), ("violence", 0.4)]));
    }

    [Fact]
    public void A_moderation_answer_without_scores_is_no_answer()
    {
        Assert.Null(RoomPicture.IsHarmless([]));
        Assert.Null(RoomPicture.IsHarmless([("sexual", 0.01), ("violence", double.NaN)]));
    }

    [Fact]
    public void A_saved_value_left_as_a_file_goes_when_nothing_wrote_it_for_ninety_days()
    {
        var now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var edge = (now - Keeping.Lifetime).UtcDateTime;

        Assert.True(Keeping.IsLeft(edge.AddSeconds(-1), now));
        Assert.False(Keeping.IsLeft(edge, now));
        Assert.False(Keeping.IsLeft(null, now));
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, false, false, false)]
    public void Only_the_drawing_of_a_room_with_nobody_in_it_becomes_a_photograph(bool drawnRoom, bool people, bool photograph, bool isRoom) =>
        Assert.Equal(isRoom, RoomPicture.IsRoom(drawnRoom, people, photograph));

    [Fact]
    public void Old_folders_go_only_when_the_app_has_no_row_for_their_person()
    {
        var now = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var old = now - Keeping.Lifetime - TimeSpan.FromDays(1);
        (string, DateTimeOffset)[] files =
        [
            ("users/gone/photos/a.png", old), ("users/gone/photos/a.png.small.jpg", old),
            ("users/known/photos/b.png", old),
            ("users/back/photos/c.png", old), ("users/back/photos/d.png", now - TimeSpan.FromDays(3)),
            ("users/stray.txt", old), ("other/gone/e.png", old),
        ];

        Assert.Equal(["users/gone"], Keeping.OldFolders(files, new HashSet<string> { "known" }, now));
    }

    [Fact]
    public void A_log_line_gets_the_kind_of_an_error_and_a_hash_of_the_person()
    {
        var error = new AggregateException(new InvalidOperationException("a beekeeper and her three cats"));

        Assert.Equal("InvalidOperationException", Faults.Kind(error));
        Assert.Equal(8, Faults.Short("9085598e-a255-4158-8a09-a818c8cb38f3").Length);
        Assert.DoesNotContain("9085", Faults.Short("9085598e-a255-4158-8a09-a818c8cb38f3"), StringComparison.Ordinal);
        Assert.NotEqual(Faults.Short("a"), Faults.Short("b"));
    }

    private static string Url(string type, byte[] data) => $"data:{type};base64,{Convert.ToBase64String(data)}";
}
