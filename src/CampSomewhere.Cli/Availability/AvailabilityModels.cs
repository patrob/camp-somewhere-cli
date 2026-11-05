using System.Globalization;

namespace CampSomewhere.Cli.Availability;

public sealed record AvailabilityOptions(
    Park Park,
    DateOnly ArrivalDate,
    int Nights,
    int Limit,
    bool RequireElectric,
    bool RequireWater,
    bool RequireSewer,
    bool Json,
    bool ShowHelp)
{
    public static AvailabilityOptions Parse(IReadOnlyList<string> args)
    {
        if (args.Count is 0 || args.Contains("--help") || args.Contains("-h"))
        {
            return Help();
        }

        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < args.Count; index++)
        {
            var arg = args[index];
            if (arg is "--electric" or "--water" or "--sewer" or "--json")
            {
                flags.Add(arg);
                continue;
            }

            if (arg is not "--park" and not "--date" and not "--nights" and not "--limit")
            {
                throw new CliException($"Unknown option: {arg}");
            }

            if (index + 1 >= args.Count || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                throw new CliException($"Missing value for {arg}");
            }

            values[arg] = args[++index];
        }

        if (!values.TryGetValue("--park", out var parkAlias))
        {
            throw new CliException("Missing --park");
        }

        if (!ParkCatalog.TryGet(parkAlias, out var park))
        {
            throw new CliException($"Unsupported park: {parkAlias}");
        }

        if (!values.TryGetValue("--date", out var dateText))
        {
            throw new CliException("Missing --date");
        }

        return new AvailabilityOptions(
            park,
            ParseDate(dateText),
            ParsePositiveInt(values.GetValueOrDefault("--nights", "2"), "--nights"),
            ParsePositiveInt(values.GetValueOrDefault("--limit", "20"), "--limit"),
            flags.Contains("--electric"),
            flags.Contains("--water"),
            flags.Contains("--sewer"),
            flags.Contains("--json"),
            ShowHelp: false);
    }

    private static AvailabilityOptions Help() => new(
        ParkCatalog.Guadalupe,
        new DateOnly(2026, 11, 12),
        2,
        20,
        RequireElectric: false,
        RequireWater: false,
        RequireSewer: false,
        Json: false,
        ShowHelp: true);

    private static DateOnly ParseDate(string value)
    {
        if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var iso))
        {
            return iso;
        }

        if (DateOnly.TryParseExact(value, "M/d/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var slash))
        {
            return slash;
        }

        throw new CliException($"Invalid date: {value}. Use YYYY-MM-DD or M/D/YYYY.");
    }

    private static int ParsePositiveInt(string value, string option)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : throw new CliException($"{option} must be a positive integer");
    }
}

public sealed record AvailabilityResult(
    string Park,
    string ParkId,
    DateOnly ArrivalDate,
    int Nights,
    DateOnly CalendarStart,
    AvailabilityFilters Filters,
    int FetchedSites,
    int AvailableMatches,
    string MapUrl,
    IReadOnlyList<CampsiteMatch> Matches);

public sealed record AvailabilityFilters(bool Electric, bool Water, bool Sewer);

public sealed record CampsiteMatch(
    string SiteNo,
    string? SiteId,
    string? Loop,
    string? Type,
    string? MaxPeople,
    string? Equipment,
    IReadOnlyList<string> Amenities,
    bool HasElectric,
    bool HasWater,
    bool HasSewer,
    string Status,
    string BookingUrl);

public sealed record Park(
    string Name,
    string Slug,
    string ContractCode,
    string ParkId,
    decimal Latitude,
    decimal Longitude);

public sealed class CliException(string message) : Exception(message);

public sealed class ProviderLimitException(string message) : Exception(message);
