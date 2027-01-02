namespace Planet.Gibs;

// The curated slice of GIBS the wall can show. GIBS publishes over a thousand visualisations in
// EPSG:3857; almost all of them are science products that mean nothing on a wall at a glance, and a
// good number are vector tiles a raster tile layer cannot draw at all.
public static class GibsCatalog
{
    public const string Endpoint = "https://gibs.earthdata.nasa.gov/wmts/epsg3857/best";

    // NASA asks for attribution wherever GIBS imagery is shown. It is one line and it is the price
    // of a free planetary imagery service, so it is not conditional on anything.
    public const string Attribution = "Imagery from NASA Global Imagery Browse Services (GIBS)";

    private static readonly GibsLayer[] s_layers =
    [
        new()
        {
            Id = "VIIRS_NOAA20_CorrectedReflectance_TrueColor",
            Title = "True colour",
            Spoken = "true colour",
            Category = GibsCategory.BaseImagery,
            TileMatrixSet = "GoogleMapsCompatible_Level9",
            MaxZoom = 9,
            Extension = "jpg",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(3),
            Aliases = ["true colour", "true color", "normal", "daylight", "visible", "default"],
        },
        new()
        {
            Id = "VIIRS_NOAA20_CorrectedReflectance_BandsM11-I2-I1",
            Title = "Fires and burn scars",
            Spoken = "false colour, where burn scars go dark red and active fire glows",
            Category = GibsCategory.Fire,
            TileMatrixSet = "GoogleMapsCompatible_Level9",
            MaxZoom = 9,
            Extension = "jpg",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(3),
            Aliases = ["fire", "fires", "burn", "burn scar", "false colour", "false color", "wildfire"],
        },
        new()
        {
            Id = "MODIS_Terra_CorrectedReflectance_Bands721",
            Title = "Snow, ice and smoke",
            Spoken = "false colour, which separates snow and ice from cloud and smoke",
            Category = GibsCategory.Land,
            TileMatrixSet = "GoogleMapsCompatible_Level9",
            MaxZoom = 9,
            Extension = "jpg",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(3),
            Aliases = ["snow", "ice", "smoke", "cloud versus snow"],
        },
        new()
        {
            Id = "VIIRS_Black_Marble",
            Title = "Night lights",
            Spoken = "the whole Earth at night, lit by its cities",
            Category = GibsCategory.Night,
            TileMatrixSet = "GoogleMapsCompatible_Level8",
            MaxZoom = 8,
            Extension = "png",
            Cadence = GibsCadence.Static,
            Aliases = ["night", "night lights", "dark", "lights", "blackout", "power"],
        },
        new()
        {
            Id = "GOES-East_ABI_GeoColor",
            Title = "Live weather, Americas",
            Spoken = "the geostationary view over the Americas and the Atlantic, refreshed every ten minutes",
            Category = GibsCategory.Weather,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.TenMinute,
            Lag = TimeSpan.FromMinutes(25),
            Aliases = ["goes", "goes east", "weather", "hurricane", "storm", "live", "atlantic"],
            // GOES-East sits over 75°W. The disc it can see runs from the eastern Pacific to west
            // Africa; anything beyond that is not dark imagery, it is no imagery.
            Coverage = new GibsCoverage(-142, -5, -60, 60),
        },
        new()
        {
            Id = "GOES-West_ABI_GeoColor",
            Title = "Live weather, Pacific",
            Spoken = "the geostationary view over the Pacific, refreshed every ten minutes",
            Category = GibsCategory.Weather,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.TenMinute,
            Lag = TimeSpan.FromMinutes(25),
            Aliases = ["goes west", "pacific", "typhoon"],
            // GOES-West sits over 137°W, so its disc crosses the antimeridian — the west edge is a
            // larger number than the east one, which is why coverage handles the wrap.
            Coverage = new GibsCoverage(155, -75, -60, 60),
        },
        new()
        {
            Id = "IMERG_Precipitation_Rate_30min",
            Title = "Rain",
            Spoken = "where it is raining right now, from the merged satellite precipitation record",
            Category = GibsCategory.Weather,
            TileMatrixSet = "GoogleMapsCompatible_Level6",
            MaxZoom = 6,
            Extension = "png",
            Cadence = GibsCadence.ThirtyMinute,
            Lag = TimeSpan.FromHours(5),
            Aliases = ["rain", "raining", "precipitation", "rainfall", "monsoon"],
            IsOverlay = true,
            Opacity = 0.75,
        },
        new()
        {
            Id = "GHRSST_L4_MUR_Sea_Surface_Temperature",
            Title = "Sea temperature",
            Spoken = "sea surface temperature",
            Category = GibsCategory.Ocean,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(30),
            Aliases = ["sea temperature", "sea surface temperature", "ocean temperature", "sst"],
        },
        new()
        {
            Id = "GHRSST_L4_MUR_Sea_Surface_Temperature_Anomalies",
            Title = "Sea warmer or colder than usual",
            Spoken = "how far the sea is from its own seasonal normal",
            Category = GibsCategory.Ocean,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(30),
            Aliases = ["anomaly", "marine heatwave", "warm water", "el nino"],
        },
        new()
        {
            Id = "GHRSST_L4_MUR_Sea_Ice_Concentration",
            Title = "Sea ice",
            Spoken = "sea ice concentration",
            Category = GibsCategory.Ocean,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(30),
            Aliases = ["sea ice", "ice cover", "arctic ice", "pack ice"],
        },
        new()
        {
            Id = "MODIS_Terra_Aerosol_Optical_Depth_3km",
            Title = "Smoke and dust",
            Spoken = "how much smoke, dust and haze is in the air column",
            Category = GibsCategory.Atmosphere,
            TileMatrixSet = "GoogleMapsCompatible_Level6",
            MaxZoom = 6,
            Extension = "png",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(6),
            Aliases = ["aerosol", "smoke plume", "dust", "haze", "air quality", "pollution"],
            IsOverlay = true,
            Opacity = 0.8,
        },
        new()
        {
            Id = "MODIS_Terra_Land_Surface_Temp_Day",
            Title = "Ground temperature",
            Spoken = "how hot the ground itself is",
            Category = GibsCategory.Land,
            TileMatrixSet = "GoogleMapsCompatible_Level7",
            MaxZoom = 7,
            Extension = "png",
            Cadence = GibsCadence.Daily,
            Lag = TimeSpan.FromHours(12),
            Aliases = ["ground temperature", "land temperature", "heat", "heatwave"],
        },
        new()
        {
            Id = "BlueMarble_ShadedRelief_Bathymetry",
            Title = "Cloudless Earth",
            Spoken = "the cloud-free reference Earth",
            Category = GibsCategory.BaseImagery,
            TileMatrixSet = "GoogleMapsCompatible_Level8",
            MaxZoom = 8,
            Extension = "jpg",
            Cadence = GibsCadence.Static,
            Aliases = ["blue marble", "cloudless", "reference earth", "clean"],
        },
        // Reference_Labels_15m and Coastlines_15m exist in this projection but answer 404 across the
        // zooms a wall actually uses, so the Level9 pair is what carries orientation here.
        new()
        {
            Id = "Reference_Labels",
            Title = "Place names",
            Spoken = "place names",
            Category = GibsCategory.Reference,
            TileMatrixSet = "GoogleMapsCompatible_Level9",
            MaxZoom = 9,
            Extension = "png",
            Cadence = GibsCadence.Static,
            Aliases = ["labels", "names", "place names"],
            IsOverlay = true,
        },
        new()
        {
            Id = "Reference_Features",
            Title = "Borders and roads",
            Spoken = "borders and roads",
            Category = GibsCategory.Reference,
            TileMatrixSet = "GoogleMapsCompatible_Level9",
            MaxZoom = 9,
            Extension = "png",
            Cadence = GibsCadence.Static,
            Aliases = ["borders", "boundaries", "roads", "features"],
            IsOverlay = true,
            Opacity = 0.7,
        },
        new()
        {
            Id = "Coastlines_15m",
            Title = "Coastlines",
            Spoken = "coastlines",
            Category = GibsCategory.Reference,
            TileMatrixSet = "GoogleMapsCompatible_Level13",
            MaxZoom = 13,
            Extension = "png",
            Cadence = GibsCadence.Static,
            Aliases = ["coastline", "coastlines", "outline", "shoreline"],
            IsOverlay = true,
            Opacity = 0.6,
        },
    ];

    public static IReadOnlyList<GibsLayer> All => s_layers;

    public static IReadOnlyList<GibsLayer> BaseLayers { get; } = s_layers.Where(l => !l.IsOverlay).ToArray();

    public static IReadOnlyList<GibsLayer> Overlays { get; } = s_layers.Where(l => l.IsOverlay).ToArray();

    public static GibsLayer Default { get; } = s_layers[0];

    // Drawn under everything: cloud-free, and present everywhere, so a layer with holes in it never
    // shows black.
    public static GibsLayer Backdrop { get; } = s_layers.Single(l => l.Id == "BlueMarble_ShadedRelief_Bathymetry");

    public static GibsLayer? ById(string id)
    {
        return s_layers.FirstOrDefault(l => l.Id == id);
    }

    // Cheap spoken-phrase match, tried before any model call. Longer aliases win so "sea surface
    // temperature" never resolves to the layer that merely mentions "temperature".
    public static GibsLayer? MatchSpoken(string phrase)
    {
        if (string.IsNullOrWhiteSpace(phrase))
        {
            return null;
        }

        var haystack = phrase.ToLowerInvariant();

        return s_layers
            .SelectMany(layer => layer.Aliases.Select(alias => (Layer: layer, Alias: alias)))
            .Where(candidate => haystack.Contains(candidate.Alias, StringComparison.Ordinal))
            .OrderByDescending(candidate => candidate.Alias.Length)
            .Select(candidate => candidate.Layer)
            .FirstOrDefault();
    }
}
