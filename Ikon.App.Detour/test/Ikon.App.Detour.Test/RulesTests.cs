public class RulesTests
{
    private static readonly DateTimeOffset Began = new(2030, 5, 1, 18, 0, 0, TimeSpan.Zero);
    private static readonly City Helsinki = ReadHelsinki();

    // Six places in a row, 400 metres apart, and one next to the first
    private static readonly City Row = new(
        [.. Enumerable.Range(0, 6).Select(i => At($"p{i}", $"Tower {(char)('A' + i)}lpha", 400 * i)), At("close", "Kiosk", 60)],
        [.. Enumerable.Range(0, 7).Select(a => Enumerable.Range(0, 7).Select(b => Math.Abs(X(a) - X(b))).ToArray())]);

    private static int X(int i) => i == 6 ? 60 : 400 * i;
    private static Place At(string id, string name, float x) => new(id, name, "tower", "a tower", x, 0, 30, false);
    private static Clue Good(string id) => new(id, "I stand and wait for you.", "Look up.");
    private static Hunt? Arranged(params Clue[] clues) => Rules.Arrange(Row, "h", "Title", new Spot(-300, 0), 0, clues);

    private static City ReadHelsinki()
    {
        using var reader = new StreamReader(typeof(RulesTests).Assembly.GetManifestResourceStream("places.json")!);
        return City.Read(reader.ReadToEnd());
    }

    [Fact]
    public void A_hunt_goes_from_place_to_nearest_next_place_whatever_order_the_AI_wrote()
    {
        var hunt = Arranged(Good("p3"), Good("p0"), Good("p2"), Good("p1"));

        Assert.Equal(["p0", "p1", "p2", "p3"], hunt!.Clues.Select(c => c.PlaceId));
    }

    [Fact]
    public void Places_the_AI_made_up_repeated_or_gave_away_are_dropped()
    {
        var hunt = Arranged(Good("p0"), Good("p0"), Good("atlantis"), Good("p1"), Good("p2"), Good("p3") with { Riddle = "Ride to Dlpha now." });

        Assert.Equal(["p0", "p1", "p2"], hunt!.Clues.Select(c => c.PlaceId));
    }

    [Fact]
    public void Two_places_are_too_few_for_a_hunt() => Assert.Null(Arranged(Good("p0"), Good("p1"), Good("nowhere")));

    [Fact]
    public void A_place_next_to_the_one_before_is_no_ride()
    {
        var places = Arranged(Good("p0"), Good("close"), Good("p1"), Good("p2"))!.Clues.Select(c => Row.Find(c.PlaceId)!).ToList();

        Assert.All(places.Zip(places.Skip(1)), leg => Assert.True(Row.Ride(leg.First, leg.Second) >= 220));
    }

    [Theory]
    [InlineData("senate-square", "Meet me where the senate met.", true)]
    [InlineData("senate-square", "A wide square in front of white stairs.", false)]
    [InlineData("the-ferris-wheel", "I am the ferris you never sail on.", true)]
    [InlineData("havis-amanda", "Ask HAVIS where the fish is.", true)]
    public void A_riddle_may_say_the_kind_of_place_but_not_its_name(string id, string riddle, bool givesAway) =>
        Assert.Equal(givesAway, Rules.GivesAway(Helsinki.Find(id)!, riddle));

    [Fact]
    public void A_year_is_an_invented_fact()
    {
        Assert.NotNull(Rules.WhyNotClue(Row.Places[0], Good("p0") with { Hint = "Built in 1852." }));
        Assert.Null(Rules.WhyNotClue(Row.Places[0], Good("p0") with { Hint = "Has 46 steps." }));
    }

    [Fact]
    public void The_first_hunt_keeps_every_rule_a_written_one_has_to()
    {
        var hunt = FirstHunt.Hunt;
        var places = hunt.Clues.Select(c => Helsinki.Find(c.PlaceId)!).ToList();

        Assert.All(hunt.Clues, c => Assert.Null(Rules.WhyNotClue(Helsinki.Find(c.PlaceId)!, c)));
        Assert.All(places.Zip(places.Skip(1)), leg => Assert.InRange(Helsinki.Ride(leg.First, leg.Second), 220, 1500));
    }

    [Fact]
    public void Every_hunt_that_starts_from_a_place_in_the_city_can_have_enough_clues() =>
        Assert.All(Helsinki.Places, start => Assert.NotNull(Rules.Arrange(Helsinki, "h", "", new Spot(start.X, start.Y), 0,
            Rules.Candidates(Helsinki, new Spot(start.X, start.Y), 24).Select(p => Good(p.Id)))));

    [Fact]
    public void The_search_area_always_holds_the_place_and_shrinks_with_help()
    {
        var run = new Run(FirstHunt.Hunt, 1);
        var place = Helsinki.Find(run.Clue!.PlaceId)!;
        var last = float.MaxValue;

        for (var help = 0; help <= Rules.MostHelp; help++, run = Rules.Help(run))
        {
            var area = Rules.AreaOf(Helsinki, run)!;
            Assert.True(new Spot(area.X, area.Y).To(new Spot(place.X, place.Y)) < area.Radius);
            Assert.True(area.Radius < last);
            Assert.Equal(help == Rules.MostHelp, area.IsExact);
            last = area.Radius;
        }
    }

    [Fact]
    public void Coming_near_enough_finds_the_place_and_only_after_the_clock_has_begun()
    {
        var run = new Run(Arranged(Good("p0"), Good("p1"), Good("p2"))!, 1);
        var here = new Spot(29, 0);

        Assert.Empty(Rules.Arrive(Row, run, 7, here, Began).Found);
        run = run with { Began = Began, Help = 1, Helps = 1 };
        Assert.Empty(Rules.Arrive(Row, run, 7, new Spot(31, 0), Began.AddSeconds(9)).Found);

        var found = Rules.Arrive(Row, run, 7, here, Began.AddSeconds(9));
        Assert.Equal(new Found("p0", 7, 9), Assert.Single(found.Found));
        Assert.Equal("p1", found.Clue!.PlaceId);
        Assert.Equal((0, 1), (found.Help, found.Helps));
    }

    [Fact]
    public void Help_costs_seconds_of_the_final_time()
    {
        var run = new Run(Arranged(Good("p0"), Good("p1"), Good("p2"))!, 1) { Began = Began };
        run = Rules.Help(Rules.Help(run));

        for (var i = 0; i < 3; i++)
        {
            run = Rules.Arrive(Row, run, 1, new Spot(400 * i, 0), Began.AddSeconds(60 * (i + 1)));
        }

        Assert.True(run.IsDone);
        Assert.Equal(180 + 2 * 15, run.Seconds);
        Assert.Same(run, Rules.Help(run));
    }

    [Theory]
    [InlineData(12, 1, true)]
    [InlineData(300, 1, false)]
    [InlineData(300, 20, true)] // back after a tunnel or a lost connection
    [InlineData(10, -5, true)]
    public void Nobody_jumps_across_the_city(float metres, double seconds, bool could) =>
        Assert.Equal(could, Rules.CouldRide(new Spot(0, 0), new Spot(metres, 0), seconds));

    [Fact]
    public void The_room_keeps_the_better_time_once_and_the_newest_hunts()
    {
        var hunts = ImmutableList<Ridden>.Empty;

        for (var i = 0; i < Rules.KeptHunts + 3; i++)
        {
            hunts = Rules.Remember(hunts, Done($"h{i}", 100), Today);
        }

        hunts = Rules.Remember(hunts, Done("h10", 90), Today);
        hunts = Rules.Remember(hunts, Done("h10", 95), Today);

        Assert.Equal(Rules.KeptHunts, hunts.Count);
        Assert.Equal(("h10", 90.0), (hunts[0].Hunt.Id, hunts[0].Best));
        Assert.Single(hunts, h => h.Hunt.Id == "h10");
        Assert.DoesNotContain(hunts, h => h.Hunt.Id == "h0");
    }

    private const int Today = 750_000;

    private static Run Done(string id, double seconds) => new(FirstHunt.Hunt with { Id = id }, 1) { Seconds = seconds };

    [Theory]
    [InlineData(100, 0, "about 100 metres to the east")]
    [InlineData(0, -400, "about 400 metres to the south")]
    [InlineData(-300, 300, "about 400 metres to the north-west")]
    public void The_guide_points_the_right_way(float east, float north, string way) =>
        Assert.Equal(way, Rules.WayTo(new Spot(0, 0), At("x", "X", 0) with { X = east, Y = north }));

    [Fact]
    public void Long_words_from_a_model_are_cut_between_words() =>
        Assert.Equal("one two", Rules.Clean("one\n two\t three", 10));
}
