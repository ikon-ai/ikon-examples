using static Trial;

public class IntakeTests
{
    private const string Page = "Villa Aurora\nDogs welcome\nWeekend 380 €\nFor six people\nTel. 044 530 6728";

    private static Fact? Check(string about, string value, string quote, double? number = null) =>
        Intake.Check(Brief(Dog, Price, Beds), new Fact(0, about, "x", value, quote, 0) { Number = number, Answer = Answer.Yes }, Page);

    [Fact]
    public void A_fact_without_its_words_on_the_page_is_dropped() => Assert.Null(Check("c1", "Dogs welcome", "Dogs are very welcome"));

    [Theory]
    [InlineData("c2", "380 €", "Weekend 380 €", 380.0, Trust.Quoted)]
    [InlineData("c2", "350 €", "Weekend 380 €", 350.0, Trust.Guess)]
    [InlineData("c2", "380 €", "Weekend 380 €", 350.0, Trust.Guess)]
    [InlineData("c3", "6 people", "For six people", 6.0, Trust.Quoted)]
    public void A_figure_that_isnt_in_the_quote_makes_a_guess(string about, string value, string quote, double number, Trust trust) => Assert.Equal(trust, Check(about, value, quote, number)!.Trust);

    [Theory]
    [InlineData("0.00 EUR", false)]
    [InlineData("€0,00", false)]
    [InlineData("0 €", true)]
    [InlineData("10.00 EUR", true)]
    public void An_empty_cart_is_no_price(string value, bool isKept) =>
        Assert.Equal(isKept, Intake.Check(Brief(Price), new Fact(0, "c2", "Price", value, value, 0), $"Lockers {value} Go back") != null);

    [Theory]
    [InlineData("044 530 6728", true)]
    [InlineData("044 530 6729", false)]
    public void A_phone_number_is_right_or_not_there(string number, bool isKept) => Assert.Equal(isKept, Check(Topic.Phone, number, "Tel. 044 530 6728") != null);

    [Theory]
    [InlineData("US$1,110", "US$1,110+")]
    [InlineData("95 € / night", "95+ € / night")]
    [InlineData("from 95 €", "from 95 €")]
    public void A_price_that_only_starts_there_shows_it(string value, string shown) =>
        Assert.Equal(shown, Intake.Check(Brief(Price), new Fact(0, "c2", "x", value, "from " + value, 0) { IsFrom = true, Number = Quote.NumbersIn(value)[0] }, "Rooms from " + value)!.Value);

    [Fact]
    public void A_choice_that_the_page_doesnt_name_is_refused()
    {
        var text = new PageText("https://a.example/", "", Page, [], "");
        var fact = new Fact(0, "c1", "Dogs", "Dogs welcome", "Dogs welcome", 0) { Answer = Answer.Yes };
        var result = Intake.Take(Errand(Dog), new Page(1, text.Url, "", 0, default), text, new Notes([new Found("Villa Borealis", "", -1, "", [fact]), new Found("Villa Aurora", "", -1, "", [fact])]));
        Assert.Equal(["Villa Aurora"], result.Errand.Options.Select(o => o.Name));
        Assert.Equal(1, result.Refused);
    }

    [Theory]
    [InlineData(Trust.Checked, 0)]
    [InlineData(Trust.Guess, 1)]
    public void A_choice_that_checked_facts_speak_for_isnt_thrown_away_by_another_page(Trust trust, int tossed)
    {
        var text = new PageText("https://b.example/", "", Page, [], "");
        var known = new Option(1, "Villa Aurora", "", "") { Facts = [new Fact(1, "c1", "Dogs", "Dogs welcome", "Dogs welcome", 1) { Trust = trust, Answer = Answer.Yes }] };
        var errand = Errand(Dog) with { Options = [known] };
        var result = Intake.Take(errand, new Page(2, text.Url, "", 0, default), text, new Notes([new Found("Villa Aurora", "", -1, "in another country", [])]));
        Assert.Equal(tossed, result.Tossed.Count);
    }

    [Theory]
    [InlineData("Hotel", true)]
    [InlineData("hotel room", false)]
    [InlineData("hostel", false)]
    public void What_the_person_doesnt_want_stays_out_however_late_it_comes(string what, bool isAvoided) => Assert.Equal(isAvoided, Intake.IsAvoided(what, ["hotels"]));

    [Fact]
    public void A_choice_is_dropped_when_its_own_page_is_read_again_and_speaks_against_it()
    {
        var text = new PageText("https://a.example/", "", Page, [], "");
        var fact = new Fact(0, "c1", "Dogs", "Dogs welcome", "Dogs welcome", 0) { Answer = Answer.Yes };
        var page = new Page(1, text.Url, "", 0, default);
        var once = Intake.Take(Errand(Dog), page, text, new Notes([new Found("Villa Aurora", "", -1, "", [fact])])).Errand;
        var again = Intake.Take(once, page, text, new Notes([new Found("Villa Aurora", "", -1, "a hotel", [])])).Errand;
        Assert.Equal("a hotel", again.Options.Single().Dropped);
    }

    [Theory]
    [InlineData("Villa Aurora", "villa aurora, Ruovesi", true)]
    [InlineData("Mökki 3", "Mökki 4", false)]
    [InlineData("Villa Aurora", "Villa Aurora 2", false)]
    [InlineData("CoffeePirates", "Coffee Pirates", true)]
    [InlineData("Aurora", "Aurora Spa Hotel", false)]
    public void Two_names_of_one_thing_are_one_choice(string a, string b, bool areSame) => Assert.Equal(areSame, Names.AreSame(a, b));
}
