using System.Net;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CampSomewhere.Cli.Slices.Availability;

public sealed record ParsedCampsite(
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
    IReadOnlySet<DateOnly> AvailableDates,
    IReadOnlyDictionary<DateOnly, string> Statuses);

public static partial class ReserveAmericaHtmlParser
{
    public static int? ParseTotal(string html)
    {
        var total = ResultTotalRegex().Match(html);
        return total.Success ? int.Parse(total.Groups[1].Value) : null;
    }

    public static IReadOnlyList<ParsedCampsite> ParseSites(IEnumerable<string> pages)
    {
        var sites = new Dictionary<string, ParsedCampsite>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in pages.SelectMany(SplitSiteRows))
        {
            var siteNo = Capture(SiteNumberRegex(), row);
            if (siteNo is null)
            {
                continue;
            }

            var existing = sites.GetValueOrDefault(siteNo);
            var amenities = CaptureAmenities(row, existing);
            var type = existing?.Type ?? FirstCellMatching(row, static value => value.StartsWith("Campsite", StringComparison.OrdinalIgnoreCase));
            var availableDates = MergeDates(existing?.AvailableDates, AvailableDateRegex().Matches(row).Select(match => ParseReserveDate(match.Groups[1].Value)));
            var statuses = MergeStatuses(existing?.Statuses, StatusRegex().Matches(row));

            sites[siteNo] = new ParsedCampsite(
                siteNo,
                existing?.SiteId ?? Capture(SiteIdRegex(), row),
                existing?.Loop ?? FirstCellMatching(row, static value => value is "CEDAR SAGE" or "TURKEY SINK" or "WAGON FORD" or "PARK HOST AREA" or "Guadalupe River State Park"),
                type,
                existing?.MaxPeople ?? Capture(MaxPeopleRegex(), row),
                existing?.Equipment ?? FirstCellMatching(row, static value => value.Contains("Back-In", StringComparison.OrdinalIgnoreCase) || value.Contains("Pull-Through", StringComparison.OrdinalIgnoreCase)),
                amenities,
                existing?.HasElectric is true || HasAmenity(type, amenities, "electric"),
                existing?.HasWater is true || HasAmenity(type, amenities, "water"),
                existing?.HasSewer is true || HasAmenity(type, amenities, "sewer"),
                availableDates,
                statuses);
        }

        return sites.Values.ToList();
    }

    private static IReadOnlyList<string> CaptureAmenities(string row, ParsedCampsite? existing)
    {
        var next = AltTextRegex()
            .Matches(row)
            .Select(match => Decode(match.Groups[1].Value))
            .Where(value => !value.StartsWith("View site ", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return next.Count > 0 ? next : existing?.Amenities ?? [];
    }

    private static IReadOnlySet<DateOnly> MergeDates(IReadOnlySet<DateOnly>? existing, IEnumerable<DateOnly> next)
    {
        var dates = existing is null ? [] : existing.ToHashSet();
        dates.UnionWith(next);
        return dates;
    }

    private static IReadOnlyDictionary<DateOnly, string> MergeStatuses(IReadOnlyDictionary<DateOnly, string>? existing, MatchCollection matches)
    {
        var statuses = existing is null ? [] : new Dictionary<DateOnly, string>(existing);
        foreach (Match match in matches)
        {
            statuses[ParseReserveDate(match.Groups[1].Value)] = match.Groups[2].Value;
        }

        return statuses;
    }

    private static IReadOnlyList<string> SplitSiteRows(string html)
    {
        var starts = RowStartRegex().Matches(html).Select(match => match.Index).ToList();
        return starts
            .Select((start, index) => html[start..(index + 1 < starts.Count ? starts[index + 1] : html.Length)])
            .Where(row => row.Contains("siteListLabel", StringComparison.Ordinal))
            .ToList();
    }

    private static string? FirstCellMatching(string row, Func<string, bool> predicate)
    {
        return CellRegex()
            .Matches(row)
            .Select(match => StripTags(match.Groups[1].Value))
            .FirstOrDefault(predicate);
    }

    private static bool HasAmenity(string? type, IReadOnlyList<string> amenities, string kind)
    {
        var typeText = type ?? string.Empty;
        var positiveAmenities = amenities
            .Where(amenity => !amenity.Contains(" - no", StringComparison.OrdinalIgnoreCase) && !amenity.EndsWith(" no", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return kind switch
        {
            "electric" => typeText.Contains("Electric", StringComparison.OrdinalIgnoreCase) ||
                positiveAmenities.Any(amenity => amenity.Contains("Electric", StringComparison.OrdinalIgnoreCase) || AmpRegex().IsMatch(amenity)),
            "water" => typeText.Contains("Water", StringComparison.OrdinalIgnoreCase) ||
                typeText.Contains("Full Hookup", StringComparison.OrdinalIgnoreCase) ||
                positiveAmenities.Any(amenity => amenity.Contains("Water", StringComparison.OrdinalIgnoreCase) || amenity.Contains("Full Hookup", StringComparison.OrdinalIgnoreCase)),
            "sewer" => typeText.Contains("Full Hookup", StringComparison.OrdinalIgnoreCase) ||
                positiveAmenities.Any(amenity => amenity.Contains("Sewer", StringComparison.OrdinalIgnoreCase) || amenity.Contains("Full Hookup", StringComparison.OrdinalIgnoreCase)),
            _ => false
        };
    }

    private static string? Capture(Regex regex, string value)
    {
        var match = regex.Match(value);
        return match.Success ? Decode(match.Groups[1].Value) : null;
    }

    private static string StripTags(string value) => Decode(TagRegex().Replace(value, " "));

    private static string Decode(string value) => WebUtility.HtmlDecode(WhitespaceRegex().Replace(value, " ")).Trim();

    private static DateOnly ParseReserveDate(string value) => DateOnly.ParseExact(value, "M/d/yyyy", CultureInfo.InvariantCulture);

    [GeneratedRegex("resulttotal[^>]*>(\\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex ResultTotalRegex();

    [GeneratedRegex("<div class=['\"]br['\"]>", RegexOptions.IgnoreCase)]
    private static partial Regex RowStartRegex();

    [GeneratedRegex("siteId=(\\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex SiteIdRegex();

    [GeneratedRegex("aria-label=['\"]Site:\\s*([^'\"(]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SiteNumberRegex();

    [GeneratedRegex("<div class='td maxPeopleCell'>([\\s\\S]*?)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex MaxPeopleRegex();

    [GeneratedRegex("<div class='td(?: [^']+)?'[^>]*>([\\s\\S]*?)</div>", RegexOptions.IgnoreCase)]
    private static partial Regex CellRegex();

    [GeneratedRegex("alt='([^']+)'", RegexOptions.IgnoreCase)]
    private static partial Regex AltTextRegex();

    [GeneratedRegex("arvdate=(\\d{1,2}/\\d{1,2}/\\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex AvailableDateRegex();

    [GeneratedRegex("title=['\"][^'\"]*?(\\d{1,2}/\\d{1,2}/\\d{4})[^'\"]*?['\"][^>]*>\\s*([A-Z])\\s*</span>", RegexOptions.IgnoreCase)]
    private static partial Regex StatusRegex();

    [GeneratedRegex("\\b(15|20|30|50)\\s*amp\\b", RegexOptions.IgnoreCase)]
    private static partial Regex AmpRegex();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex("\\s+")]
    private static partial Regex WhitespaceRegex();
}
