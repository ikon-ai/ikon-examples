namespace Planet.Voice;

public readonly record struct Place(string Name, double Latitude, double Longitude, double SpanKilometres);

// Places a wall gets asked for, with coordinates and a sensible framing width. A language model can
// usually produce coordinates for any of these, but it produces them with a wobble of tens of
// kilometres and a framing that ignores how wide the thing actually is — a request for "the Baltic"
// should not arrive centred on Gdansk at street zoom. Anything not listed falls through to the
// model's own answer, which is why this table is a shortlist and not an attempt at a gazetteer.
public static class Gazetteer
{
    private static readonly Place[] s_places =
    [
        // Whole-world and hemispheres
        new("The World", 20, 10, 20000),
        new("The Arctic", 78, 0, 6000),
        new("The Antarctic", -75, 0, 6000),
        new("The Northern Hemisphere", 40, 0, 18000),
        new("The Southern Hemisphere", -30, 20, 18000),

        // Continents and large regions
        new("Europe", 52, 15, 4500),
        new("Western Europe", 48, 4, 2000),
        new("Eastern Europe", 50, 30, 2500),
        new("Scandinavia", 63, 16, 2000),
        new("The Nordics", 63, 18, 2400),
        new("The Balkans", 43, 21, 1200),
        new("Africa", 2, 20, 8000),
        new("North Africa", 28, 15, 4500),
        new("The Sahel", 15, 5, 5500),
        new("The Horn of Africa", 8, 45, 2000),
        new("Southern Africa", -26, 25, 3000),
        new("Asia", 35, 95, 9000),
        new("Central Asia", 43, 65, 3000),
        new("South Asia", 22, 80, 3000),
        new("Southeast Asia", 8, 110, 4000),
        new("East Asia", 35, 120, 3500),
        new("The Middle East", 29, 45, 3500),
        new("North America", 45, -100, 6500),
        new("Central America", 14, -87, 1800),
        new("South America", -15, -60, 6500),
        new("The Amazon", -4, -62, 3000),
        new("Australia", -25, 134, 4500),
        new("Oceania", -18, 165, 6000),

        // Oceans, seas and straits
        new("The Atlantic", 20, -40, 8000),
        new("The North Atlantic", 45, -35, 5000),
        new("The Pacific", 0, -160, 12000),
        new("The North Pacific", 35, -175, 7000),
        new("The Indian Ocean", -20, 75, 7000),
        new("The Southern Ocean", -60, 60, 9000),
        new("The Mediterranean", 37, 15, 3500),
        new("The Eastern Mediterranean", 34, 30, 1400),
        new("The Baltic", 58, 20, 1400),
        new("The Baltic Sea", 58, 20, 1400),
        new("The North Sea", 56, 3, 1100),
        new("The Black Sea", 43, 34, 1200),
        new("The Caspian", 41, 51, 1300),
        new("The Red Sea", 20, 38, 2200),
        new("The Persian Gulf", 27, 51, 1200),
        new("The Gulf of Mexico", 25, -90, 2000),
        new("The Caribbean", 15, -73, 3000),
        new("The South China Sea", 14, 114, 2600),
        new("The East China Sea", 29, 125, 1200),
        new("The Sea of Japan", 40, 135, 1400),
        new("The Bering Sea", 58, -178, 2200),
        new("The Barents Sea", 74, 40, 1800),
        new("The Gulf of Aden", 12, 47, 900),
        new("The Bay of Bengal", 15, 88, 2000),
        new("The Strait of Hormuz", 26.6, 56.4, 300),
        new("The Strait of Gibraltar", 35.95, -5.6, 200),
        new("The Bosphorus", 41.1, 29.05, 120),
        new("The Suez Canal", 30.6, 32.35, 260),
        new("The Panama Canal", 9.1, -79.7, 160),
        new("The Taiwan Strait", 24.5, 119.5, 500),
        new("The English Channel", 50.3, 0.2, 600),
        new("The Danish Straits", 56, 11.5, 400),

        // Countries and territories that come up
        new("Finland", 64.5, 26, 1200),
        new("Sweden", 62.5, 16, 1500),
        new("Norway", 64.5, 12, 1800),
        new("Denmark", 56, 10, 500),
        new("Estonia", 58.7, 25.5, 400),
        new("Latvia", 56.9, 25, 450),
        new("Lithuania", 55.3, 24, 450),
        new("Poland", 52, 19.5, 900),
        new("Germany", 51, 10.5, 900),
        new("France", 46.6, 2.5, 1100),
        new("Spain", 40.2, -3.5, 1100),
        new("Portugal", 39.5, -8, 600),
        new("Italy", 42.5, 12.5, 1300),
        new("Greece", 39, 23, 900),
        new("Turkey", 39, 35, 1600),
        new("Ukraine", 48.5, 31.5, 1400),
        new("Russia", 60, 90, 9000),
        new("Belarus", 53.7, 28, 700),
        new("The United Kingdom", 54.5, -3, 1200),
        new("Ireland", 53.3, -8, 500),
        new("Iceland", 64.9, -19, 700),
        new("Greenland", 72, -40, 3000),
        new("Svalbard", 78.5, 17, 700),
        new("The United States", 39.5, -98, 5000),
        new("California", 37, -120, 1200),
        new("Florida", 28, -82, 800),
        new("Texas", 31.5, -99, 1300),
        new("Alaska", 64, -152, 2200),
        new("Canada", 58, -100, 5500),
        new("Mexico", 23.5, -102, 2200),
        new("Brazil", -12, -52, 4200),
        new("Argentina", -35, -65, 2600),
        new("Chile", -35, -71, 3200),
        new("Peru", -10, -75, 1500),
        new("Nigeria", 9.5, 8, 1200),
        new("Egypt", 27, 30, 1200),
        new("Libya", 27, 17, 1600),
        new("Sudan", 15, 30, 1800),
        new("Ethiopia", 9, 39, 1300),
        new("Kenya", 0.5, 38, 900),
        new("South Africa", -29, 25, 1700),
        new("Israel", 31.5, 35, 350),
        new("Gaza", 31.45, 34.4, 60),
        new("Lebanon", 33.9, 35.9, 250),
        new("Syria", 35, 38.5, 800),
        new("Iraq", 33, 43.5, 1000),
        new("Iran", 32.5, 54, 1800),
        new("Saudi Arabia", 24, 45, 2000),
        new("Yemen", 15.5, 47.5, 1200),
        new("Afghanistan", 34, 66, 1200),
        new("Pakistan", 30, 70, 1500),
        new("India", 22, 79, 3000),
        new("Bangladesh", 24, 90, 500),
        new("Myanmar", 21, 96, 1400),
        new("Thailand", 15, 101, 1300),
        new("Vietnam", 16, 107, 1500),
        new("Indonesia", -2, 118, 4500),
        new("The Philippines", 12.5, 122, 1800),
        new("Japan", 37, 138, 1900),
        new("South Korea", 36.5, 128, 500),
        new("North Korea", 40, 127, 600),
        new("China", 35, 104, 4500),
        new("Taiwan", 23.7, 121, 450),
        new("New Zealand", -41, 173, 1400),

        // Cities, framed as metropolitan areas rather than points
        new("London", 51.5, -0.13, 60),
        new("Paris", 48.86, 2.35, 60),
        new("Berlin", 52.52, 13.4, 60),
        new("Helsinki", 60.17, 24.94, 50),
        new("Stockholm", 59.33, 18.07, 60),
        new("Oslo", 59.91, 10.75, 50),
        new("Copenhagen", 55.68, 12.57, 50),
        new("Moscow", 55.75, 37.62, 90),
        new("Kyiv", 50.45, 30.52, 60),
        new("Reykjavik", 64.15, -21.94, 50),
        new("Lisbon", 38.72, -9.14, 60),
        new("Madrid", 40.42, -3.7, 70),
        new("Rome", 41.9, 12.5, 60),
        new("Athens", 37.98, 23.73, 60),
        new("Vienna", 48.21, 16.37, 50),
        new("Warsaw", 52.23, 21.01, 60),
        new("Kharkiv", 49.99, 36.23, 50),
        new("Odesa", 46.48, 30.73, 50),
        new("Tehran", 35.69, 51.39, 60),
        new("Baghdad", 33.31, 44.37, 60),
        new("Nairobi", -1.29, 36.82, 60),
        new("Cape Town", -33.92, 18.42, 70),
        new("Bangkok", 13.76, 100.5, 80),
        new("Manila", 14.6, 120.98, 70),
        new("Melbourne", -37.81, 144.96, 80),
        new("Auckland", -36.85, 174.76, 60),
        new("San Francisco", 37.77, -122.42, 90),
        new("Seattle", 47.61, -122.33, 80),
        new("Toronto", 43.65, -79.38, 80),
        new("Houston", 29.76, -95.37, 90),
        new("Miami", 25.76, -80.19, 80),
        new("Mount Etna", 37.75, 14.99, 50),
        new("Mount Fuji", 35.36, 138.73, 50),
        new("Kilauea", 19.41, -155.29, 50),
        new("The Grand Canyon", 36.1, -112.1, 150),
        new("The Great Barrier Reef", -18.3, 147.7, 900),
        new("Istanbul", 41.01, 28.98, 90),
        new("Cairo", 30.04, 31.24, 90),
        new("Lagos", 6.52, 3.38, 70),
        new("Dubai", 25.2, 55.27, 70),
        new("Mumbai", 19.08, 72.88, 70),
        new("Delhi", 28.61, 77.21, 90),
        new("Beijing", 39.9, 116.4, 90),
        new("Shanghai", 31.23, 121.47, 90),
        new("Tokyo", 35.68, 139.69, 110),
        new("Seoul", 37.57, 126.98, 80),
        new("Singapore", 1.35, 103.82, 50),
        new("Jakarta", -6.2, 106.85, 80),
        new("Sydney", -33.87, 151.21, 80),
        new("New York", 40.71, -74.01, 90),
        new("Los Angeles", 34.05, -118.24, 110),
        new("Chicago", 41.88, -87.63, 80),
        new("Mexico City", 19.43, -99.13, 90),
        new("Sao Paulo", -23.55, -46.63, 90),
        new("Buenos Aires", -34.6, -58.38, 80),
    ];

    public static IReadOnlyList<Place> All => s_places;

    // One line per name, for a prompt. A model that has seen the list names a place the way the
    // table does, whatever language it was asked in, and matching stays exact.
    public static string NamesForPrompt => string.Join("\n", s_places.Select(p => $"- {p.Name}"));

    // Longest name first so "the Baltic Sea" is not answered by "the Baltic", and a query naming a
    // city inside a country resolves to the city.
    public static Place? Find(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return null;
        }

        var needle = Normalise(query);

        var exact = s_places.Cast<Place?>().FirstOrDefault(p => Normalise(p!.Value.Name) == needle);

        if (exact != null)
        {
            return exact;
        }

        var contained = s_places
            .Where(p => needle.Contains(Normalise(p.Name), StringComparison.Ordinal))
            .OrderByDescending(p => p.Name.Length)
            .Cast<Place?>()
            .FirstOrDefault();

        return contained;
    }

    // Find, plus a pass for a name speech recognition only half caught. Separate from Find, because the
    // same tolerance on a name a model wrote would move a story to a country two letters away.
    public static Place? FindSpoken(string? query)
    {
        if (Find(query) is { } known)
        {
            return known;
        }

        return string.IsNullOrWhiteSpace(query) ? null : NearestSounding(Normalise(query));
    }

    // Catches the usual shapes of a misheard name: a wrong first letter, a dropped syllable, a doubled
    // consonant. The tolerance is tight, because a wrong camera move is worse than none.
    private static Place? NearestSounding(string needle)
    {
        if (needle.Length < 4)
        {
            return null;
        }

        // A wrong first letter and a dropped second one, "carkiv" for Kharkiv, is already two edits.
        var allowed = needle.Length >= 6 ? 2 : 1;

        var best = s_places
            .Select(p => (Place: p, Distance: StringDistance.Levenshtein(needle, Normalise(p.Name))))
            .Where(x => x.Distance <= allowed)
            .OrderBy(x => x.Distance)
            .ThenBy(x => x.Place.Name.Length)
            .Cast<(Place Place, int Distance)?>()
            .FirstOrDefault();

        return best?.Place;
    }

    // The place a point is in, not the place nearest to it. Picking by raw distance answers "a
    // hurricane in the eastern Pacific" with "los angeles", because a city's centre is closer than
    // an ocean's. So a region that plausibly contains the point wins, and the smallest such region
    // wins among those — the most specific true answer. Only when nothing contains it does distance
    // decide, and then reduced by each candidate's own reach.
    public static string Describe(double latitude, double longitude)
    {
        Place? containing = null;

        foreach (var place in s_places)
        {
            var distance = Camera.DistanceKilometres(latitude, longitude, place.Latitude, place.Longitude);

            if (distance > place.SpanKilometres / 2)
            {
                continue;
            }

            if (containing == null || place.SpanKilometres < containing.Value.SpanKilometres)
            {
                containing = place;
            }
        }

        var chosen = containing ?? s_places
            .OrderBy(p => Camera.DistanceKilometres(latitude, longitude, p.Latitude, p.Longitude) - p.SpanKilometres / 2)
            .First();

        return chosen.Name;
    }

    // Compatibility normalisation and a case fold, so a fullwidth or differently composed spelling
    // of the same name still matches. Nothing language-specific: the model that names the place is
    // what turns "Itämeri" into "The Baltic", not this.
    private static string Normalise(string value)
    {
        return value.Trim().Normalize(NormalizationForm.FormKC).ToLowerInvariant();
    }
}
