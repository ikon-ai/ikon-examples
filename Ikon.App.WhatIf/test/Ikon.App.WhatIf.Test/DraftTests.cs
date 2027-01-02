public class DraftTests
{
    private const string Words = "An ice cream kiosk on the beach in Hanko, open June to August, two of us working. A cone is 4,50 € and the rent 1 200 euros";
    private static readonly DateOnly Today = new(2026, 12, 25);

    private static Draft Draft(params DraftNumber[] numbers) => new(true, false, "", Income.EachCustomer, Reached.AtAPlace, 200, 2, "", "", "Kesä", Mode.Counter, "", "the kiosk", Premises.Camp, Ground.Beach, Goods.IceCream, CrowdShape.Afternoon, 9, -1, "eur", Trade.IceCreamKiosk, "FI", "Hanko", 59.8, 22.9, 6, 1, 8, 31, "open June to August",
        true, true, true, true, true, true, true, 11, 20, "", [new DraftNumber(Dial.Visitors, 200, 200, 200, ""), new DraftNumber(Dial.Price, 4.5, 4.5, 4.5, "A cone is 4,50 €"), .. numbers]);

    [Theory]
    [InlineData("4,50 €", 4.5, false, true)]
    [InlineData("the rent 1 200 euros", 1200, false, true)]
    [InlineData("two of us working", 2, true, true)]
    [InlineData("two of us working", 2, false, false)]
    [InlineData("A cone is 4,50 €", 5, false, false)]
    [InlineData("three of us working", 3, true, false)]
    [InlineData("", 4.5, false, false)]
    public void A_number_counts_as_said_only_when_the_words_give_it(string quote, double value, bool isCount, bool isSaid) => Assert.Equal(isSaid, Quotes.Gives(quote, value, Words, isCount));

    [Theory]
    [InlineData("€1,250.50", 1250.5)]
    [InlineData("1.200.000 đ", 1200000)]
    [InlineData("from 9:30", 9)]
    [InlineData("12,5 %", 12.5)]
    public void Numbers_are_read_the_way_people_write_them(string text, double number) => Assert.Contains(number, Quotes.NumbersIn(text));

    [Fact]
    public void What_the_AI_only_says_that_somebody_said_becomes_a_guess_with_a_range()
    {
        var business = Drafting.Make(Draft(new DraftNumber(Dial.Staff, 2, 2, 2, "two of us working"), new DraftNumber(Dial.Rent, 900, 900, 900, "the rent 1 200 euros"), new DraftNumber(Dial.Owners, 7, 7, 7, "")), Words, Today);
        Assert.Equal((Basis.Said, 4.5), (business.Dials[Dial.Price].Basis, business[Dial.Price]));
        Assert.Equal((Basis.Said, 2), (business.Dials[Dial.Staff].Basis, business[Dial.Staff]));
        Assert.Equal((Basis.Guess, 810, 990), (business.Dials[Dial.Rent].Basis, business.Dials[Dial.Rent].Low, business.Dials[Dial.Rent].High));
        Assert.Equal(2, business[Dial.Owners]);
        Assert.Equal((new DateOnly(2027, 6, 1), new DateOnly(2027, 8, 31), Basis.Said), (business.From, business.To, business.Season.Basis));
        Assert.Equal((Premises.Shop, "EUR", 1, 7), (business.Look.Premises, business.Currency, business.Look.Awning, business.Look.Wall));
        Assert.All(Dials.For(Mode.Counter), d => Assert.Contains(d, business.Dials));
    }

    [Theory]
    [InlineData(Income.EachCustomer, Reached.AtAPlace, 200, 2, true)]
    [InlineData(Income.EachCustomer, Reached.ByOrder, 0.5, 1, true)]
    [InlineData(Income.EachCustomer, Reached.AtAPlace, 3000, 40, true)]
    [InlineData(Income.Trading, Reached.ByOrder, 5, 4, false)]
    [InlineData(Income.Subscriptions, Reached.AtAPlace, 200, 4, false)]
    [InlineData((Income)99, Reached.AtAPlace, 200, 4, false)]
    [InlineData(Income.EachCustomer, Reached.Neither, 5, 4, false)]
    [InlineData(Income.EachCustomer, (Reached)99, 5, 4, false)]
    [InlineData(Income.EachCustomer, Reached.ByOrder, 40000, 4, false)]
    [InlineData(Income.EachCustomer, Reached.AtAPlace, 200, 900, false)]
    [InlineData(Income.EachCustomer, Reached.AtAPlace, double.NaN, 4, false)]
    public void Only_a_business_that_earns_from_customers_who_come_gets_numbers(Income income, Reached reached, double customers, double people, bool isFit) =>
        Assert.Equal(isFit, Drafting.WhyUnfit(Draft() with { Income = income, Reached = reached, CustomersADay = customers, PeopleAtWork = people }) == null);

    [Theory]
    [InlineData(Mode.Stays, 0, 24, "", 8)]
    [InlineData(Mode.Stays, 8, 12, "", 4)]
    [InlineData(Mode.Stays, 0, 24, "two of us working", 24)]
    [InlineData(Mode.Counter, 0, 24, "", 24)]
    public void Nobody_is_paid_day_and_night_on_a_guess(Mode mode, double opens, double closes, string quote, double hours)
    {
        var business = Drafting.Make(Draft() with { Mode = mode, Opens = opens, Closes = closes, HoursQuote = quote }, Words, Today);
        Assert.Equal(hours * 60, business.Closes - business.Opens);
    }

    [Fact]
    public void A_part_that_cannot_be_shown_is_a_note_and_no_refusal() => Assert.Null(Drafting.WhyUnfit(Draft() with { CannotModel = "The music can’t be shown." }));

    [Fact]
    public void A_web_search_holds_only_words_of_ours()
    {
        const string words = "Pekka Virtanen’s gluten-free kiosk Kesä at Rantatie 5 in Hanko, call 040 1234567, rent 1 200 euros";
        var business = Drafting.Make(Draft() with { Name = "Pekka Virtanen", Town = "Rantatie 5, Hanko" }, words, Today).With(Dial.SalesTax, Assumption.Guess(20, 10, 25)).With(Dial.Price, Assumption.Guess(4, 3, 5));
        Assert.Equal(["VAT or sales tax rate ice cream kiosk Finland 2027", "average price ice cream kiosk Finland 2027", "small business profit tax rate Finland 2027"], Searches.For(business, Trade.IceCreamKiosk, "FI", 2027).Select(s => s.Query));
        Assert.Contains(Searches.For(business.With(Dial.Staff, Assumption.Guess(9, 9, 9)), Trade.IceCreamKiosk, "FI", 2027), s => s.Dial == Dial.Wage);
        Assert.DoesNotContain(Searches.For(business, Trade.Other, "FI", 2027), s => s.Dial == Dial.Price);
        Assert.All(new[] { "Hanko", "", "F1", "QQ" }, country => Assert.Empty(Searches.For(business, Trade.Cafe, country, 2027)));
    }

    [Fact]
    public void What_was_found_or_answered_for_one_business_does_not_fit_another()
    {
        var kiosk = Given.Kiosk() with { Id = "a" };
        Assert.True(kiosk.IsSameAs(Source.Use(kiosk.With(Dial.Price, Assumption.Guess(3, 2, 4)), new Dictionary<Dial, Assumption> { [Dial.Price] = Assumption.Said(9) })));
        Assert.False(kiosk.IsSameAs(kiosk with { Id = "b" }));
        Assert.False(Examples.All[0].Business.IsSameAs(Examples.All[1].Business));
    }

    [Fact]
    public void A_season_over_new_year_and_hours_over_midnight_hold()
    {
        var bar = Drafting.Make(Draft() with { FromMonth = 11, FromDay = 31, ToMonth = 2, ToDay = 30, Opens = 20, Closes = 2 }, Words, Today);
        Assert.Equal((new DateOnly(2027, 11, 30), new DateOnly(2028, 2, 29), 1200, 1560), (bar.From, bar.To, bar.Opens, bar.Closes));
        Assert.True(Simulator.Run(bar, 1).Served > 0);
        var broken = Drafting.Make(Draft() with { FromMonth = 0, Opens = double.NaN, Closes = -400 }, Words, Today);
        Assert.Equal(365, broken.DaysLong);
        Assert.True(broken.Closes > broken.Opens);
    }

    [Fact]
    public void A_question_becomes_changes_and_says_which_amounts_are_guesses()
    {
        var kiosk = Given.Kiosk();
        const string question = "What if it rains all July, the price goes up 10% and a rival opens?";
        var empty = new AskedChange(AskedKind.Dial, Dial.Staff, How.Add, 0, Goes.Unsaid, "", new AskedDays(0, 0, 0, 0, Part.Whole, 0, Length.Days, [], 1), 0, 0);
        var changes = Asking.Make(new Asked(false, false, false, false, "",
        [
            empty with { Kind = AskedKind.Rain, Days = empty.Days with { FromMonth = 7, FromDay = 1, ToMonth = 7, ToDay = 31 } },
            empty with { Dial = Dial.Price, How = How.Times, Amount = 1.1, Quote = "the price goes up 10%" },
            empty with { Kind = AskedKind.Crowd, Amount = 0.8, Quote = "a rival opens" },
            empty,
            empty with { Dial = Dial.Sessions, Amount = 3 },
        ]), kiosk, question);
        Assert.Equal([Basis.Said, Basis.Said, Basis.Guess], changes.Select(c => c.Basis));
        var then = new WhatIf(changes).Apply(kiosk);
        Assert.Equal((new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31)), (then.Twists[0].From, then.Twists[0].To));
        Assert.Equal(kiosk[Dial.Price] * 1.1, then[Dial.Price], 6);
    }

    [Theory]
    [InlineData("the rent doubles", 2, Basis.Said)]
    [InlineData("vuokra puolittuu", 0.5, Basis.Said)]
    [InlineData("the rent doubles", 1.5, Basis.Guess)]
    [InlineData("a rival opens", 0.5, Basis.Guess)]
    public void Double_and_half_are_amounts_that_somebody_said(string quote, double factor, Basis basis)
    {
        var change = new AskedChange(AskedKind.Dial, Dial.Rent, How.Times, factor, Goes.Unsaid, quote, new AskedDays(0, 0, 0, 0, Part.Whole, 0, Length.Days, [], 1), 0, 0);
        Assert.Equal(basis, Assert.Single(Asking.Make(new Asked(false, false, false, false, "", [change]), Given.Kiosk(), $"What if {quote}")).Basis);
    }

    [Fact]
    public void A_public_number_needs_its_page_to_say_it()
    {
        IReadOnlyList<WebPage> pages = [new("Vero", "https://www.vero.fi/alv", "Ravintolapalvelujen arvonlisävero on 13,5 prosenttia vuonna 2026.")];
        var good = new Find(Dial.SalesTax, true, 13.5, 0, "arvonlisävero on 13,5 prosenttia");
        Assert.Equal((Basis.Public, "https://www.vero.fi/alv"), (Source.Check(good, pages, Mode.Counter)!.Basis, Source.Check(good, pages, Mode.Counter)!.Link));
        Assert.Null(Source.Check(good with { Value = 14 }, pages, Mode.Counter));
        Assert.Null(Source.Check(good with { Quote = "arvonlisävero on 14 prosenttia", Value = 14 }, pages, Mode.Counter));
        Assert.Null(Source.Check(good with { Page = 1 }, pages, Mode.Counter));
        Assert.Null(Source.Check(good with { Dial = Dial.Visitors }, pages, Mode.Counter));
        var kiosk = Given.Kiosk().With(Dial.SalesTax, Assumption.Said(24));
        Assert.Equal(24, Source.Use(kiosk, new Dictionary<Dial, Assumption> { [Dial.SalesTax] = Source.Check(good, pages, Mode.Counter)! })[Dial.SalesTax]);
    }

    [Fact]
    public void The_page_to_print_holds_every_assumption_and_no_markup_of_somebody_else()
    {
        var kiosk = Given.Kiosk() with { Name = "<script>alert(1)</script>" };
        kiosk = kiosk.With(Dial.Rent, new Assumption(700, 600, 800, Basis.Public, "Rents", "javascript:alert(1)"));
        var html = Summary.Html(kiosk, null, Simulator.Run(kiosk, 1), null, new Outlook(new Spread([-100, 200, 300]), null, 0, []));
        Assert.DoesNotContain("<script", html, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript:", html, StringComparison.Ordinal);
        Assert.All(Dials.For(kiosk.Mode).Where(kiosk.Dials.ContainsKey), d => Assert.Contains(System.Net.WebUtility.HtmlEncode(Dials.Of(d, kiosk.Mode).Name), html, StringComparison.Ordinal));
        Assert.Contains("1 of 3", html, StringComparison.Ordinal);
        Assert.Contains("not financial advice", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_kept_change_no_longer_quotes_the_old_number_and_a_guess_stays_a_guess()
    {
        var kiosk = Given.Kiosk().With(Dial.Staff, Assumption.Said(2, "two of us working")).With(Dial.Visitors, Assumption.Guess(200, 100, 400));
        var kept = new WhatIf([new Change.OfDial(Dial.Staff, How.Add, 1, Basis.Said), new Change.OfDial(Dial.Visitors, How.Times, 0.75, Basis.Guess), new Change.OfDays(new Twist(TwistKind.Rain, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31)), Basis.Said)]).Apply(kiosk);
        Assert.Equal((3, Basis.Chosen, ""), (kept[Dial.Staff], kept.Dials[Dial.Staff].Basis, kept.Dials[Dial.Staff].Note));
        Assert.Equal((150, 75, 300, Basis.Guess), (kept[Dial.Visitors], kept.Dials[Dial.Visitors].Low, kept.Dials[Dial.Visitors].High, kept.Dials[Dial.Visitors].Basis));
        var result = Simulator.Run(kept, 1);
        Assert.Contains("Rain all July", Summary.Html(kept, null, result, null, new Outlook(new Spread([1]), null, 0, [])), StringComparison.Ordinal);
    }

    [Fact]
    public void Weather_records_are_read_the_same_with_another_calendar()
    {
        var days = Enumerable.Range(0, 3 * 366).Select(i => new DateOnly(2016, 1, 1).AddDays(i).ToString("yyyyMMdd", CultureInfo.InvariantCulture)).ToList();
        var json = $"{{\"properties\":{{\"parameter\":{{\"T2M_MAX\":{{{string.Join(',', days.Select(d => $"\"{d}\":20"))}}},\"PRECTOTCORR\":{{{string.Join(',', days.Select(d => $"\"{d}\":0"))}}}}}}}}}";
        var before = CultureInfo.CurrentCulture;

        try
        {
            // Belongs to this test's own flow, so no other test sees it
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
            Assert.Equal(20, Source.ReadClimate(json, "")!.Warmth[0]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_guessed_change_stays_a_guess_when_it_is_kept()
    {
        var rival = new Twist(TwistKind.Crowd, new DateOnly(2027, 7, 1), new DateOnly(2027, 7, 31), 0.8);
        Business Keep(Basis basis) => (Board.Of(Given.Kiosk()) with { WhatIf = new WhatIf([new Change.OfDays(rival, basis)]) }).Keep().Business;
        Assert.True(Keep(Basis.Guess).Twists.Single().IsGuess);
        Assert.False(Keep(Basis.Said).Twists.Single().IsGuess);
        Assert.Equal(Dials.Guessed(Keep(Basis.Said)) + 1, Dials.Guessed(Keep(Basis.Guess)));
        Assert.True(JsonSerializer.Deserialize<Business>(JsonSerializer.Serialize(Keep(Basis.Guess)))!.Twists.Single().IsGuess);
    }
}
