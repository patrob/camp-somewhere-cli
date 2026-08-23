using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

namespace CampSomewhere.Cli.Slices.Availability;

public interface IAvailabilityClient
{
    Task<AvailabilityResult> SearchAsync(AvailabilityOptions options, CancellationToken cancellationToken);
}

public sealed class ReserveAmericaAvailabilityClient(HttpClient httpClient) : IAvailabilityClient
{
    private const string BaseUrl = "https://texasstateparks.reserveamerica.com";

    public async Task<AvailabilityResult> SearchAsync(AvailabilityOptions options, CancellationToken cancellationToken)
    {
        var calendarStart = DatePlanner.PreviousSaturday(options.ArrivalDate);
        using var detailResponse = await httpClient.GetAsync(DetailUrl(options.Park), cancellationToken);
        detailResponse.EnsureSuccessStatusCode();
        var cookies = CookieHeader(detailResponse.Headers);

        var firstPage = await GetCalendarPageAsync(options.Park, calendarStart, 0, cookies, cancellationToken);
        var pages = new List<string> { firstPage };
        var total = ReserveAmericaHtmlParser.ParseTotal(firstPage) ?? 25;

        for (var startIndex = 25; startIndex < total; startIndex += 25)
        {
            pages.Add(await GetCalendarPageAsync(options.Park, calendarStart, startIndex, cookies, cancellationToken));
        }

        var sites = ReserveAmericaHtmlParser.ParseSites(pages);
        var matches = sites
            .Where(site => MatchesFilters(site, options))
            .Where(site => DatePlanner.HasConsecutiveAvailability(site.AvailableDates, options.ArrivalDate, options.Nights))
            .OrderBy(site => site.SiteNo, StringComparer.OrdinalIgnoreCase)
            .Select(site => new CampsiteMatch(
                site.SiteNo,
                site.SiteId,
                site.Loop,
                site.Type,
                site.MaxPeople,
                site.Equipment,
                site.Amenities,
                site.HasElectric,
                site.HasWater,
                site.HasSewer,
                DatePlanner.RequestedStatus(site.AvailableDates, site.Statuses, options.ArrivalDate, options.Nights),
                BookingUrl(options.Park, site.SiteId, options.ArrivalDate, options.Nights)))
            .ToList();

        return new AvailabilityResult(
            options.Park.Name,
            options.Park.ParkId,
            options.ArrivalDate,
            options.Nights,
            calendarStart,
            new AvailabilityFilters(options.RequireElectric, options.RequireWater, options.RequireSewer),
            sites.Count,
            matches.Count,
            MapUrl(options.Park),
            matches);
    }

    private async Task<string> GetCalendarPageAsync(Park park, DateOnly calendarStart, int startIndex, string cookies, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, CalendarUrl(park, calendarStart, startIndex));
        request.Headers.UserAgent.ParseAdd("camp-somewhere-cli/0.1");
        if (!string.IsNullOrWhiteSpace(cookies))
        {
            request.Headers.Add("Cookie", cookies);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static bool MatchesFilters(ParsedCampsite site, AvailabilityOptions options)
    {
        return (!options.RequireElectric || site.HasElectric)
            && (!options.RequireWater || site.HasWater)
            && (!options.RequireSewer || site.HasSewer);
    }

    private static string DetailUrl(Park park) =>
        $"{BaseUrl}/camping/{park.Slug}/r/campgroundDetails.do?contractCode={park.ContractCode}&parkId={park.ParkId}";

    private static string CalendarUrl(Park park, DateOnly calendarStart, int startIndex)
    {
        var date = WebUtility.UrlEncode(calendarStart.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture));
        return startIndex is 0
            ? $"{BaseUrl}/campsiteCalendar.do?page=matrix&calarvdate={date}&contractCode={park.ContractCode}&parkId={park.ParkId}#sls_a"
            : $"{BaseUrl}/campsiteCalendar.do?page=calendar&contractCode={park.ContractCode}&parkId={park.ParkId}&calarvdate={date}&sitepage=true&startIdx={startIndex}";
    }

    private static string BookingUrl(Park park, string? siteId, DateOnly arrivalDate, int nights)
    {
        var arrival = WebUtility.UrlEncode(arrivalDate.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture));
        return $"{BaseUrl}/camping/{park.Slug}/r/campsiteDetails.do?siteId={WebUtility.UrlEncode(siteId ?? "")}&contractCode={park.ContractCode}&parkId={park.ParkId}&offset=0&arvdate={arrival}&lengthOfStay={nights}";
    }

    private static string MapUrl(Park park) => $"https://www.google.com/maps/search/?api=1&query={park.Latitude},{park.Longitude}";

    private static string CookieHeader(HttpResponseHeaders headers)
    {
        return headers.TryGetValues("Set-Cookie", out var cookies)
            ? string.Join("; ", cookies.Select(cookie => cookie.Split(';')[0]))
            : string.Empty;
    }
}
