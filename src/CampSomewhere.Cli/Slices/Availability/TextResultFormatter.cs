using System.Text;

namespace CampSomewhere.Cli.Slices.Availability;

public static class TextResultFormatter
{
    public static string Format(AvailabilityResult result, int limit)
    {
        var builder = new StringBuilder()
            .AppendLine($"{result.Park} ({result.ArrivalDate:yyyy-MM-dd}, {result.Nights} nights)")
            .AppendLine($"Available matches: {result.AvailableMatches} of {result.FetchedSites} fetched sites")
            .AppendLine($"Park map: {result.MapUrl}")
            .AppendLine();

        foreach (var site in result.Matches.Take(limit))
        {
            builder.AppendLine(string.Join(" | ", new[]
            {
                $"Site {site.SiteNo}",
                site.Loop,
                site.Type,
                site.Equipment,
                site.MaxPeople is null ? null : $"{site.MaxPeople} people",
                $"status {site.Status}"
            }.Where(value => !string.IsNullOrWhiteSpace(value))));

            if (site.Amenities.Count > 0)
            {
                builder.AppendLine($"  Amenities: {string.Join("; ", site.Amenities)}");
            }

            builder.AppendLine($"  Book: {site.BookingUrl}");
        }

        if (result.Matches.Count > limit)
        {
            builder.AppendLine();
            builder.AppendLine($"Showing {limit} of {result.Matches.Count}. Use --limit {result.Matches.Count} to show all.");
        }

        return builder.ToString().TrimEnd();
    }
}
