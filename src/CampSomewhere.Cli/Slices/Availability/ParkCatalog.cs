namespace CampSomewhere.Cli.Slices.Availability;

public static class ParkCatalog
{
    public static readonly Park Guadalupe = new(
        "Guadalupe River State Park",
        "guadalupe-river-state-park",
        "TX",
        "1200059",
        29.8530333m,
        -98.5045694m);

    private static readonly Dictionary<string, Park> Parks = new(StringComparer.OrdinalIgnoreCase)
    {
        ["guadalupe"] = Guadalupe,
        ["guadalupe-river"] = Guadalupe,
        ["guadalupe-river-state-park"] = Guadalupe
    };

    public static bool TryGet(string alias, out Park park) => Parks.TryGetValue(alias, out park!);
}
