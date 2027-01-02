public class CardRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 5, 4, 12, 0, 0, TimeSpan.Zero);

    private static readonly Card Signed = new("c", "maker")
    {
        Front = new Front("Liisa Virtanen", "eläkkeelle", "Kiitos", "", "fi", "", "", "gold", 0, "soul"),
        Signatures = [new Signature("a", "u1", "Aino", 1) { Words = "Hernekeitto oli hyvää" }],
    };

    private static readonly Card Given = Signed with { GiveAt = Now };

    /// <summary>A song that sings the words of these signatures, as they were when nobody had rewritten anything.</summary>
    private static Song SongOf(params string[] sung) => new([.. sung.Select(id => new SungLine([], [id])), new SungLine([], [])], 1, "", "", sung.ToDictionary(id => id, _ => 0));

    [Theory]
    [InlineData("Liisa")]
    [InlineData(" LIISA ")]
    [InlineData("liisa virtanen")]
    [InlineData("Liisa V.")]
    public void Whom_it_is_for_can_not_sign_by_mistake(string name)
    {
        Assert.NotNull(CardRules.WhyNotSign(Signed, name, "u9", isAnother: false, Now));
        Assert.Null(CardRules.WhyNotSign(Signed, name, "u9", isAnother: true, Now));
    }

    [Fact]
    public void Somebody_with_another_name_can_sign() => Assert.Null(CardRules.WhyNotSign(Signed, "Liisamari", "u9", isAnother: false, Now));

    [Fact]
    public void A_card_takes_only_so_many()
    {
        var full = Signed with { Signatures = [.. Enumerable.Range(0, CardRules.MostSignatures).Select(i => new Signature($"{i}", "u", "N", i))] };
        Assert.NotNull(CardRules.WhyNotSign(full, "Aino", "u9", isAnother: false, Now));
        Assert.Null(CardRules.WhyNotSign(full with { Signatures = [.. full.Signatures.Skip(1)] }, "Aino", "u9", isAnother: false, Now));
    }

    [Fact]
    public void A_card_for_later_is_a_secret_until_its_time_and_can_be_signed_until_then()
    {
        var later = Signed with { GiveAt = Now.AddHours(1) };
        Assert.Equal(Phase.Signing, later.PhaseAt(Now));
        Assert.NotNull(CardRules.WhyNotOpen(later, Now));
        Assert.Null(CardRules.WhyNotSign(later, "Otto", "u9", isAnother: false, Now));
        Assert.Equal(Phase.Given, later.PhaseAt(Now.AddHours(1)));
        Assert.Null(CardRules.WhyNotOpen(later, Now.AddHours(1)));
        Assert.NotNull(CardRules.WhyNotSign(later, "Otto", "u9", isAnother: false, Now.AddHours(1)));
    }

    [Fact]
    public void Nothing_on_a_given_card_changes()
    {
        Assert.NotNull(CardRules.WhyNotChange(Given, Now));
        Assert.NotNull(CardRules.WhyNotSing(Given, Now));
        Assert.NotNull(CardRules.WhyNotDraw(Given, Now));
        Assert.NotNull(CardRules.WhyNotGive(Given, Now, Now));
    }

    [Fact]
    public void A_card_can_be_taken_back_only_until_it_is_opened()
    {
        Assert.Null(CardRules.WhyNotTakeBack(Given));
        Assert.NotNull(CardRules.WhyNotTakeBack(Given with { OpenedAt = Now }));
        Assert.NotNull(CardRules.WhyNotTakeBack(Signed));
    }

    [Fact]
    public void A_card_is_opened_once()
    {
        Assert.Null(CardRules.WhyNotOpen(Given, Now));
        Assert.NotNull(CardRules.WhyNotOpen(Given with { OpenedAt = Now }, Now));
        Assert.NotNull(CardRules.WhyNotOpen(Signed, Now));
    }

    [Fact]
    public void Only_an_opened_card_is_thanked_for()
    {
        Assert.NotNull(CardRules.WhyNotThank(Given, "Kiitos", Now));
        Assert.Null(CardRules.WhyNotThank(Given with { OpenedAt = Now }, "Kiitos", Now));
    }

    [Fact]
    public void An_empty_card_is_not_given()
    {
        var bare = Signed with { Signatures = [new Signature("a", "u1", "Aino", 1)] };
        Assert.NotNull(CardRules.WhyNotGive(bare, Now, Now));
        Assert.Null(CardRules.WhyNotGive(Signed, Now, Now));
        Assert.NotNull(CardRules.WhyNotGive(Signed, Now.AddDays(-1), Now));
        Assert.NotNull(CardRules.WhyNotGive(Signed, Now.AddDays(51), Now));
    }

    [Fact]
    public void Only_words_are_sung_and_late_ones_are_counted()
    {
        var card = Signed with
        {
            Signatures = [.. Signed.Signatures, new Signature("b", "u2", "Otto", 2) { Photo = "x.jpg" }, new Signature("c", "u3", "Sara", 3) { Read = "peeled potatoes" }],
            Song = SongOf() with { Asked = new Dictionary<string, int> { ["a"] = 0 } },
        };
        Assert.Equal(["a", "c"], CardRules.Sources(card).Select(s => s.Id));
        Assert.Equal(1, CardRules.NotSung(card));
    }

    [Fact]
    public void Everybody_takes_off_their_own_at_any_time_and_only_the_maker_those_of_others()
    {
        Assert.Null(CardRules.WhyNotTakeOff(Signed, "a", "a", isMaker: false, Now));
        Assert.Null(CardRules.WhyNotTakeOff(Given, "a", "a", isMaker: false, Now));
        Assert.NotNull(CardRules.WhyNotTakeOff(Signed, "a", "", isMaker: false, Now));
        Assert.Null(CardRules.WhyNotTakeOff(Signed, "a", "", isMaker: true, Now));
        Assert.NotNull(CardRules.WhyNotTakeOff(Given, "a", "", isMaker: true, Now));
    }

    [Fact]
    public void A_song_with_words_that_were_taken_off_is_not_sung_any_more()
    {
        var card = Signed with { Song = SongOf("a") with { Asked = new Dictionary<string, int> { ["a"] = 0, ["b"] = 0 } }, Signatures = [.. Signed.Signatures, new Signature("b", "u2", "Otto", 2)] };
        Assert.Null(CardRules.Without(card, "a", Now).Song);
        Assert.NotNull(CardRules.Without(card, "b", Now).Song);
        Assert.False(CardRules.Without(card, "a", Now).IsSongTaken);
    }

    /// <summary>Two people with words on a card that was given and opened, and a song that sings only the first.</summary>
    private static readonly Card Sung = Given with
    {
        OpenedAt = Now,
        Signatures = [.. Signed.Signatures, new Signature("b", "u2", "Otto", 2) { Words = "Kahvi oli kuumaa" }],
        Song = SongOf("a") with { Asked = new Dictionary<string, int> { ["a"] = 0, ["b"] = 0 } },
    };

    [Fact]
    public void A_given_card_loses_its_song_when_words_that_it_sings_are_taken_off()
    {
        var left = CardRules.Without(Sung, "a", Now);
        Assert.Null(left.Song);
        Assert.True(left.IsSongTaken);
        Assert.Equal(["b"], left.Signatures.Select(s => s.Id));
    }

    [Fact]
    public void A_given_card_keeps_its_song_when_words_that_it_does_not_sing_are_taken_off()
    {
        var left = CardRules.Without(Sung, "b", Now);
        Assert.Same(Sung.Song, left.Song);
        Assert.False(left.IsSongTaken);
    }

    [Fact]
    public void A_given_card_loses_its_song_when_the_account_of_somebody_it_sings_was_erased()
    {
        // The platform has deleted the rows of that person, so the card is read without them
        var read = Sung with { Signatures = [.. Sung.Signatures.Where(s => s.UserId != "u1")] };
        var settled = CardRules.Settled(read, Now);
        Assert.Null(settled.Song);
        Assert.True(settled.IsSongTaken);
        Assert.Same(Sung.Song, CardRules.Settled(Sung with { Signatures = [.. Sung.Signatures.Where(s => s.UserId != "u2")] }, Now).Song);
    }

    [Fact]
    public void Only_a_given_card_whose_song_was_taken_gets_a_new_one()
    {
        var left = CardRules.Without(Sung, "a", Now);
        Assert.NotNull(CardRules.WhyNotSing(Sung, Now));
        Assert.Null(CardRules.WhyNotSing(left, Now));
        Assert.Null(CardRules.WhyNotTakeSong(left, SongOf("b"), Now));
        Assert.NotNull(CardRules.WhyNotSing(left with { Songs = CardRules.MostSongs }, Now));
        Assert.NotNull(CardRules.WhyNotSing(CardRules.Without(left, "b", Now), Now));
        Assert.NotNull(CardRules.WhyNotDraw(left, Now));
    }

    [Fact]
    public void One_person_does_not_fill_the_card_with_names()
    {
        var names = Enumerable.Range(0, CardRules.MostBare).Select(i => new Signature($"n{i}", "u9", $"N{i}", i + 5));
        var card = Signed with { Signatures = [.. Signed.Signatures, .. names] };
        Assert.NotNull(CardRules.WhyNotSign(card, "Otto", "u9", isAnother: false, Now));
        Assert.Null(CardRules.WhyNotSign(card, "Otto", "u8", isAnother: false, Now));
        Assert.Null(CardRules.WhyNotSign(card with { Signatures = [.. card.Signatures.Select(s => s with { Words = "hi" })] }, "Otto", "u9", isAnother: false, Now));
    }

    [Fact]
    public void A_song_is_not_taken_when_its_words_left_the_card_meanwhile()
    {
        var song = SongOf("a");
        Assert.Null(CardRules.WhyNotTakeSong(Signed, song, Now));
        Assert.NotNull(CardRules.WhyNotTakeSong(CardRules.Without(Signed, "a", Now), song, Now));
        Assert.NotNull(CardRules.WhyNotTakeSong(Given, song, Now));
    }

    [Fact]
    public void A_song_does_not_sing_words_that_their_writer_replaced()
    {
        var card = Signed with { Song = SongOf("a") };
        var more = Changed(card, s => CardRules.Write(s, "Hernekeitto oli hyvää, ja pannukakku"));
        var other = Changed(card, s => CardRules.Write(s, "Pannukakku oli hyvää"));
        Assert.NotNull(CardRules.Settled(more, Now).Song);
        Assert.Null(CardRules.Settled(other, Now).Song);
        Assert.Null(CardRules.WhyNotTakeSong(more, SongOf("a"), Now));
        Assert.NotNull(CardRules.WhyNotTakeSong(other, SongOf("a"), Now));
    }

    [Fact]
    public void Handwriting_that_was_taken_back_is_not_sung()
    {
        var written = Signed.Signatures[0] with { Words = "", Read = "Hernekeitto ja salaisuus" };
        var more = CardRules.Draw(written, new Drawing.Checked([1], 1, [1], IsBack: false, IsWhole: true), "Hernekeitto ja salaisuus!");
        var less = CardRules.Draw(written, new Drawing.Checked([], 0, [], IsBack: true, IsWhole: true), null);
        Assert.Equal(written.Rewritten, more.Rewritten);
        Assert.NotEqual(written.Rewritten, less.Rewritten);
        Assert.Equal("", less.Text);
    }

    [Fact]
    public void Thanks_go_with_whoever_wrote_them()
    {
        var card = Given with { OpenedAt = Now, Thanks = "Kiitos!", ThankedBy = "liisa" };
        Assert.Equal("", CardRules.WithoutThanksOf(card, "liisa").Thanks);
        Assert.Equal("Kiitos!", CardRules.WithoutThanksOf(card, "maker").Thanks);
    }

    private static Card Changed(Card card, Func<Signature, Signature> change) => card with { Signatures = [.. card.Signatures.Select(change)] };

    [Fact]
    public void Checks_and_songs_are_counted()
    {
        Assert.NotNull(CardRules.WhyNotCheck(Signed.Signatures[0] with { Checks = CardRules.MostChecks }));
        Assert.NotNull(CardRules.WhyNotSing(Signed with { Songs = CardRules.MostSongs }, Now));
        Assert.Null(CardRules.WhyNotSing(Signed, Now));
    }

    [Fact]
    public void A_given_card_is_kept_longer()
    {
        Assert.Equal(Now + CardRules.KeepUngiven, CardRules.KeptUntil(Signed, Now));
        Assert.Equal(Now + CardRules.KeepGiven, CardRules.KeptUntil(Given, Now.AddDays(9)));
    }

    [Fact]
    public void Text_is_cut_without_breaking_a_letter()
    {
        Assert.Equal("a b", CardRules.Clean("  a \n b ", 10));
        Assert.Equal("ab", CardRules.Clean("ab\U0001F600", 3));
    }

    [Fact]
    public void Stickers_from_a_browser_stay_on_the_paper()
    {
        var kept = Assert.Single(CardRules.Tidy([new Sticker(99, 0, 0, 80, 0), new Sticker(1, 9999, double.NaN, 5000, 0)]));
        Assert.Equal((Layout.PieceWidth, 0.0, 200.0), (kept.X, kept.Y, kept.Size));
        Assert.Equal(CardRules.MostStickers, CardRules.Tidy(Enumerable.Repeat(new Sticker(1, 0, 0, 80, 0), 50)).Count);
    }

    [Theory]
    [InlineData("Call me at 040 123 4567", true)]
    [InlineData("me@example.com", true)]
    [InlineData("see www.example.com", true)]
    [InlineData("30 vuotta, 1996-2026", false)]
    public void Contact_details_are_seen(string text, bool isPrivate) => Assert.Equal(isPrivate, CardRules.IsPrivate(text));

    [Fact]
    public void Jokes_pass_and_hate_does_not()
    {
        Assert.True(CardRules.IsForAllAges([("violence", 0.6), ("sexual", 0.1)]));
        Assert.False(CardRules.IsForAllAges([("violence", 0.1), ("hate", 0.4)]));
        Assert.False(CardRules.IsForAllAges([("violence", 0.9)]));
    }
}
