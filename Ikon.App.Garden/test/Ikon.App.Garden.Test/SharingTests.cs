/// <summary>What of a shared tree reaches other people: names only after their check, a picture only from the server's own drawing, and the public gallery only by the maker's choice.</summary>
public class SharingTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static SharedTree Tree(string id, string makerId, bool isChecked = true, bool listed = true, int daysOld = 0) => new()
    {
        Id = id, Name = $"Name of {id}", Maker = $"Maker of {id}", MakerId = makerId, Checked = isChecked, Listed = listed, Created = Now.AddDays(-daysOld), Drawing = [1],
    };

    [Fact]
    public void Names_that_were_not_checked_reach_only_their_own_maker()
    {
        var tree = Tree("a", "sam", isChecked: false);

        var forKim = Sharing.Card(tree, "kim");
        var forSam = Sharing.Card(tree, "sam");

        Assert.Equal((Sharing.SomeTree, Sharing.SomeMaker, false), (forKim.Name, forKim.Maker, forKim.Mine));
        Assert.Equal(("Name of a", "Maker of a", true), (forSam.Name, forSam.Maker, forSam.Mine));
    }

    [Fact]
    public void Checked_names_reach_everybody()
    {
        var card = Sharing.Card(Tree("a", "sam"), "kim");

        Assert.Equal(("Name of a", "Maker of a"), (card.Name, card.Maker));
    }

    [Fact]
    public void The_gallery_shows_others_only_trees_that_are_both_listed_and_checked()
    {
        SharedTree[] trees = [Tree("listed", "sam"), Tree("link-only", "sam", listed: false), Tree("unchecked", "sam", isChecked: false), Tree("neither", "sam", isChecked: false, listed: false)];

        Assert.Equal(["listed"], Sharing.Gallery(trees, "kim").Select(card => card.Id));
    }

    [Fact]
    public void A_persons_own_trees_come_first_whatever_their_age_and_however_many_newer_ones_there_are()
    {
        var trees = Enumerable.Range(0, Sharing.GalleryShown + 20).Select(n => Tree($"new{n}", "kim", daysOld: n)).ToList();
        trees.Add(Tree("old-link-only", "sam", listed: false, daysOld: 80));
        trees.Add(Tree("old-unchecked", "sam", isChecked: false, daysOld: 85));

        var gallery = Sharing.Gallery(trees, "sam");

        Assert.Equal(["old-link-only", "old-unchecked"], gallery.Take(2).Select(card => card.Id));
        Assert.Equal(2 + Sharing.GalleryShown, gallery.Count);
        Assert.Equal("new0", gallery[2].Id);
        Assert.False(gallery[0].Listed);
    }

    [Fact]
    public void Somebody_without_a_user_id_owns_no_tree()
    {
        var tree = Tree("a", Keeping.Nobody, isChecked: false, listed: false);

        Assert.False(Sharing.Card(tree, Keeping.Nobody).Mine);
        Assert.Equal(Sharing.SomeTree, Sharing.Card(tree, Keeping.Nobody).Name);
        Assert.Empty(Sharing.Gallery([tree], Keeping.Nobody));
    }

    [Fact]
    public void An_unchecked_tree_does_not_count_as_listed_even_for_its_maker()
    {
        Assert.False(Sharing.Card(Tree("a", "sam", isChecked: false, listed: true), "sam").Listed);
    }

    [Theory]
    [InlineData("  Old   pine \n", "Old pine")]
    [InlineData("Wind\tswept\r\noak", "Wind swept oak")]
    [InlineData("Ma\u200Bple\u202E", "Maple")]
    [InlineData("\u0007", "")]
    [InlineData(null, "")]
    public void A_name_is_one_line_of_visible_text(string? typed, string cleaned)
    {
        Assert.Equal(cleaned, Sharing.Clean(typed));
    }

    [Fact]
    public void A_name_is_cut_to_the_longest_length_without_splitting_a_character()
    {
        var cleaned = Sharing.Clean(new string('a', Sharing.LongestName - 1) + "🌲🌲");

        Assert.Equal(new string('a', Sharing.LongestName - 1), cleaned);
    }

    [Theory]
    [InlineData("", "Sam")]
    [InlineData("Old pine", "")]
    [InlineData("Old pine", "sam@example.com")]
    [InlineData("see https://example.com", "Sam")]
    [InlineData("Call 0401234567", "Sam")]
    public void Empty_names_and_contact_details_are_refused_before_any_check(string name, string maker)
    {
        Assert.NotNull(Sharing.WhyNot(name, maker));
    }

    [Fact]
    public void Ordinary_names_go_on_to_the_check()
    {
        Assert.Null(Sharing.WhyNot("Old pine 2026", "Sam"));
    }

    [Fact]
    public void Scores_under_the_limits_pass()
    {
        Assert.True(Sharing.IsForAll([("sexual", 0.01), ("hate", 0.2), ("violence", 0.5)]));
    }

    [Theory]
    [InlineData("hate", 0.25)]
    [InlineData("sexual/minors", 0.3)]
    [InlineData("harassment", 0.4)]
    [InlineData("violence", 0.6)]
    [InlineData("hate", double.NaN)]
    public void A_score_at_its_limit_or_one_that_is_no_number_fails(string kind, double score)
    {
        Assert.False(Sharing.IsForAll([("sexual", 0.0), (kind, score)]));
    }

    [Fact]
    public void A_check_that_gave_no_scores_fails()
    {
        Assert.False(Sharing.IsForAll([]));
    }

    [Fact]
    public void The_picture_is_the_servers_drawing_of_the_saved_tree_and_stays_small()
    {
        var young = new Bonsai();
        var grown = new Bonsai();

        for (var day = 0; day < 120; day++)
        {
            grown.Grow();
        }

        var picture = Sharing.Picture(grown.Save());

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], picture.Take(4));
        Assert.Equal(512u, BinaryPrimitives.ReadUInt32BigEndian(picture.AsSpan(16)));
        Assert.Equal(picture, Sharing.Picture(grown.Save()));
        Assert.NotEqual(picture, Sharing.Picture(young.Save()));
        Assert.InRange(picture.Length, 1, 150_000);
    }

    [Fact]
    public void A_picture_of_something_that_is_no_saved_tree_is_refused()
    {
        Assert.ThrowsAny<Exception>(() => Sharing.Picture("data:image/jpeg;base64,/9j/4AAQ"));
    }
}

/// <summary>What stops a deleted tree from coming back, and what a person can cause in a day.</summary>
public class KeepingTests
{
    [Fact]
    public void After_delete_my_data_nothing_is_saved_until_the_person_acts()
    {
        var keeping = new Keeping();
        Assert.True(keeping.Saves);

        keeping.Forget(forGood: false);
        Assert.False(keeping.Saves);

        keeping.Act();
        Assert.True(keeping.Saves);
    }

    [Fact]
    public void After_the_account_is_deleted_nothing_is_saved_again()
    {
        var keeping = new Keeping();

        keeping.Forget(forGood: true);
        keeping.Act();
        keeping.Forget(forGood: false);
        keeping.Act();

        Assert.False(keeping.Saves);
    }

    [Fact]
    public void A_share_that_began_before_the_deletion_is_not_written_after_it()
    {
        var keeping = new Keeping();
        var began = keeping.Forgotten;
        Assert.True(keeping.MayWrite(began));

        keeping.Forget(forGood: false);
        keeping.Act();

        Assert.False(keeping.MayWrite(began));
        Assert.True(keeping.MayWrite(keeping.Forgotten));
    }

    // Whoever has the address of a shared tree can open it, so a log line about a page never has it
    [Theory]
    [InlineData("/tree/k3v9xq2m7pabcd", "a shared tree")]
    [InlineData("/tree/", "a shared tree")]
    [InlineData("/gallery", "the gallery")]
    [InlineData("/gallery?x=k3v9xq2m7pabcd", "the gallery")]
    [InlineData("/k3v9xq2m7pabcd", "the first page")]
    [InlineData(null, "the first page")]
    public void A_log_line_names_the_kind_of_page_and_never_its_address(string? path, string kind)
    {
        Assert.Equal(kind, Sharing.KindOfPage(path));
    }

    [Theory]
    [InlineData(Paid.Turn, Allowance.TurnsPerDay)]
    [InlineData(Paid.Share, Allowance.SharesPerDay)]
    public void The_last_one_of_the_day_is_allowed_and_the_next_is_not(Paid what, int limit)
    {
        Assert.Null(Allowance.WhyNot(what, 1));
        Assert.Null(Allowance.WhyNot(what, limit));
        Assert.NotNull(Allowance.WhyNot(what, limit + 1));
    }
}
