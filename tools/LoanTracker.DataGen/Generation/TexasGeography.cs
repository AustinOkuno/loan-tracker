namespace LoanTracker.DataGen.Generation;

/// <summary>How exposed a city is to flooding, which drives its FEMA flood zone mix.</summary>
internal enum FloodExposure
{
    Inland,
    Riverine,
    Coastal,
}

internal sealed record TexasCity(string Name, double Weight, FloodExposure Exposure, IReadOnlyList<string> Zips);

/// <summary>
/// Texas cities with real ZIP codes and a plausible FEMA flood zone mix per exposure. Addresses are
/// synthetic (street names are common Texas names, house numbers random), people are fictional.
/// </summary>
internal static class TexasGeography
{
    public static IReadOnlyList<TexasCity> Cities { get; } =
    [
        new("San Antonio", 18, FloodExposure.Inland,
            ["78201", "78202", "78204", "78205", "78207", "78209", "78210", "78212", "78213", "78216", "78217", "78218", "78223", "78227", "78228", "78229", "78230", "78232", "78240", "78245", "78249", "78251", "78253", "78258", "78260"]),
        new("Houston", 20, FloodExposure.Riverine,
            ["77002", "77004", "77006", "77007", "77008", "77009", "77019", "77024", "77025", "77027", "77036", "77040", "77042", "77055", "77057", "77063", "77074", "77077", "77079", "77082", "77084", "77089", "77096", "77098"]),
        new("Austin", 13, FloodExposure.Inland,
            ["78701", "78702", "78703", "78704", "78705", "78723", "78727", "78731", "78735", "78741", "78744", "78745", "78748", "78749", "78751", "78753", "78757", "78758", "78759"]),
        new("Corpus Christi", 7, FloodExposure.Coastal, ["78401", "78404", "78405", "78408", "78411", "78412", "78413", "78414", "78415", "78418"]),
        new("Galveston", 3, FloodExposure.Coastal, ["77550", "77551", "77554"]),
        new("Port Aransas", 1, FloodExposure.Coastal, ["78373"]),
        new("Rockport", 1, FloodExposure.Coastal, ["78382"]),
        new("South Padre Island", 0.6, FloodExposure.Coastal, ["78597"]),
        new("League City", 2.5, FloodExposure.Coastal, ["77573"]),
        new("Kemah", 0.5, FloodExposure.Coastal, ["77565"]),
        new("New Braunfels", 4, FloodExposure.Riverine, ["78130", "78132"]),
        new("San Marcos", 3, FloodExposure.Riverine, ["78666"]),
        new("Kerrville", 1.5, FloodExposure.Riverine, ["78028"]),
        new("Victoria", 1.5, FloodExposure.Riverine, ["77901", "77904"]),
        new("Round Rock", 4, FloodExposure.Inland, ["78664", "78665", "78681"]),
        new("Georgetown", 2.5, FloodExposure.Inland, ["78626", "78628", "78633"]),
        new("Pflugerville", 2, FloodExposure.Inland, ["78660"]),
        new("Kyle", 1.5, FloodExposure.Inland, ["78640"]),
        new("Boerne", 1.5, FloodExposure.Inland, ["78006"]),
        new("Seguin", 1.5, FloodExposure.Inland, ["78155"]),
    ];

    public static IReadOnlyList<string> StreetNames { get; } =
    [
        "W Commerce St", "Broadway", "Fredericksburg Rd", "Bandera Rd", "Nacogdoches Rd", "Blanco Rd", "S Alamo St",
        "Mission Rd", "Austin Hwy", "Guadalupe St", "N Lamar Blvd", "S Congress Ave", "Burnet Rd", "E Riverside Dr",
        "Westheimer Rd", "Montrose Blvd", "Bellaire Blvd", "Kirby Dr", "Memorial Dr", "Ocean Dr", "Shoreline Blvd",
        "Seawall Blvd", "Avenue O", "Harborside Dr", "River Rd", "Gruene Rd", "Hopkins St", "Pecan St", "Live Oak St",
        "Mesquite Ln", "Bluebonnet Dr", "Cypress Creek Pkwy", "Mockingbird Ln", "Magnolia Ave", "Hill Country Blvd",
        "Bay Shore Dr", "Dune Rd", "Gulf Blvd", "Padre Blvd", "Water St", "Main St", "Church St", "Oak Hollow Dr",
        "Ranch Road 12", "Old Spanish Trl", "Sam Houston Pkwy", "Wurzbach Rd", "Huebner Rd", "Thousand Oaks Dr",
        "Comal Ave", "Landa St", "Brazos St", "Red River St", "Trinity St", "Sabine St", "Pedernales Dr", "Llano St",
        "Laguna Shores Rd", "Cove Harbor Dr", "Medina Valley Dr",
    ];

    // FEMA zones from the documented list. Coastal: lots of AE/VE. Riverine: AE/A along rivers and bayous.
    private static readonly WeightedPicker<string> CoastalZones = new(
        [("X", 38), ("AE", 30), ("VE", 12), ("A", 5), ("AH", 3), ("AO", 2), ("V", 2), ("B", 2), ("C", 2), ("", 4)]);

    private static readonly WeightedPicker<string> RiverineZones = new(
        [("X", 66), ("AE", 16), ("A", 5), ("AH", 2), ("AO", 2), ("AR", 1), ("A99", 1), ("B", 2), ("C", 2), ("", 3)]);

    private static readonly WeightedPicker<string> InlandZones = new(
        [("X", 82), ("AE", 5), ("A", 3), ("AO", 1), ("B", 3), ("C", 2), ("D", 1), ("", 3)]);

    public static WeightedPicker<TexasCity> CityPicker { get; } = new(Cities.Select(c => (c, c.Weight)));

    public static WeightedPicker<string> FloodZones(FloodExposure exposure) => exposure switch
    {
        FloodExposure.Coastal => CoastalZones,
        FloodExposure.Riverine => RiverineZones,
        _ => InlandZones,
    };

    /// <summary>The same city's zone mix restricted to Special Flood Hazard Areas (flood required).</summary>
    public static WeightedPicker<string> SpecialFloodHazardZones(FloodExposure exposure) => exposure switch
    {
        FloodExposure.Coastal => CoastalSfha,
        FloodExposure.Riverine => RiverineSfha,
        _ => InlandSfha,
    };

    // Subsets of the mixes above that require flood insurance (zones starting with A or V).
    private static readonly WeightedPicker<string> CoastalSfha = new([("AE", 30), ("VE", 12), ("A", 5), ("AH", 3), ("AO", 2), ("V", 2)]);
    private static readonly WeightedPicker<string> RiverineSfha = new([("AE", 16), ("A", 5), ("AH", 2), ("AO", 2), ("AR", 1), ("A99", 1)]);
    private static readonly WeightedPicker<string> InlandSfha = new([("AE", 5), ("A", 3), ("AO", 1)]);
}
