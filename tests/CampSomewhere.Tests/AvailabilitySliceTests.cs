using System.Net;
using System.Reflection;
using System.Text;
using CampSomewhere.Cli.Availability;

namespace CampSomewhere.Tests;

public sealed class AvailabilitySliceTests
{
    [Fact]
    public void Parse_accepts_full_command_options()
    {
        var options = AvailabilityOptions.Parse([
            "--park", "guadalupe-river-state-park",
            "--date", "11/11/2026",
            "--nights", "3",
            "--limit", "5",
            "--electric",
            "--water",
            "--sewer",
            "--json"
        ]);

        Assert.Equal(ParkCatalog.Guadalupe, options.Park);
        Assert.Equal(new DateOnly(2026, 11, 11), options.ArrivalDate);
        Assert.Equal(3, options.Nights);
        Assert.Equal(5, options.Limit);
        Assert.True(options.RequireElectric);
        Assert.True(options.RequireWater);
        Assert.True(options.RequireSewer);
        Assert.True(options.Json);
        Assert.False(options.ShowHelp);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public void Parse_returns_help(string flag)
    {
        var options = AvailabilityOptions.Parse([flag]);

        Assert.True(options.ShowHelp);
    }

    [Theory]
    [InlineData("--unknown", "Unknown option: --unknown")]
    [InlineData("--park", "Missing value for --park")]
    [InlineData("--date", "2026-11-12", "Missing --park")]
    [InlineData("--park", "nope", "--date", "2026-11-12", "Unsupported park: nope")]
    [InlineData("--park", "guadalupe", "Missing --date")]
    [InlineData("--park", "guadalupe", "--date", "tomorrow", "Invalid date: tomorrow. Use YYYY-MM-DD or M/D/YYYY.")]
    [InlineData("--park", "guadalupe", "--date", "2026-11-12", "--nights", "0", "--nights must be a positive integer")]
    [InlineData("--park", "guadalupe", "--date", "2026-11-12", "--limit", "x", "--limit must be a positive integer")]
    public void Parse_reports_invalid_input(params string[] values)
    {
        var expected = values[^1];
        var args = values[..^1];

        var exception = Assert.Throws<CliException>(() => AvailabilityOptions.Parse(args));

        Assert.Equal(expected, exception.Message);
    }

    [Fact]
    public void DatePlanner_finds_calendar_window_and_requested_status()
    {
        var arrival = new DateOnly(2026, 11, 12);
        var available = new HashSet<DateOnly> { arrival, arrival.AddDays(1) };
        var statuses = new Dictionary<DateOnly, string> { [arrival.AddDays(2)] = "R" };

        Assert.Equal(new DateOnly(2026, 11, 7), DatePlanner.PreviousSaturday(arrival));
        Assert.True(DatePlanner.HasConsecutiveAvailability(available, arrival, 2));
        Assert.False(DatePlanner.HasConsecutiveAvailability(available, arrival, 3));
        Assert.Equal("AAR?", DatePlanner.RequestedStatus(available, statuses, arrival, 4));
    }

    [Fact]
    public void Parser_extracts_site_details_dates_statuses_and_total()
    {
        var sites = ReserveAmericaHtmlParser.ParseSites([FirstCalendarPage, "<div class='br'><div class='siteListLabel'>missing aria label</div></div>"]);

        Assert.Equal(26, ReserveAmericaHtmlParser.ParseTotal(FirstCalendarPage));
        var site = Assert.Single(sites);
        Assert.Equal("001", site.SiteNo);
        Assert.Equal("1984", site.SiteId);
        Assert.Equal("CEDAR SAGE", site.Loop);
        Assert.Equal("Campsite Electric", site.Type);
        Assert.Equal("8", site.MaxPeople);
        Assert.Equal("20 Back-In", site.Equipment);
        Assert.True(site.HasElectric);
        Assert.True(site.HasWater);
        Assert.False(site.HasSewer);
        Assert.DoesNotContain(site.Amenities, value => value.StartsWith("View site ", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(new DateOnly(2026, 11, 11), site.AvailableDates);
        Assert.Equal("R", site.Statuses[new DateOnly(2026, 11, 13)]);
        Assert.Null(ReserveAmericaHtmlParser.ParseTotal("<html></html>"));
    }

    [Fact]
    public void Parser_rejects_unknown_amenity_kind()
    {
        var method = typeof(ReserveAmericaHtmlParser).GetMethod("HasAmenity", BindingFlags.NonPublic | BindingFlags.Static)!;

        var result = method.Invoke(null, ["Campsite", Array.Empty<string>(), "unknown"]);

        Assert.Equal(false, result);
    }

    [Fact]
    public async Task Client_fetches_pages_applies_filters_and_builds_links()
    {
        var handler = new StubHttpHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal))
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") };
                response.Headers.Add("Set-Cookie", "JSESSIONID=abc; Path=/");
                return response;
            }

            Assert.Contains("JSESSIONID=abc", string.Join(";", request.Headers.GetValues("Cookie")));
            return request.RequestUri!.Query.Contains("startIdx=25", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SecondCalendarPage) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(FirstCalendarPage) };
        });
        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://texasstateparks.reserveamerica.com") };
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11", "--nights", "2", "--electric", "--water"]);

        var result = await client.SearchAsync(options, CancellationToken.None);

        Assert.Equal("Guadalupe River State Park", result.Park);
        Assert.Equal("1200059", result.ParkId);
        Assert.Equal(new DateOnly(2026, 11, 7), result.CalendarStart);
        Assert.True(result.Filters.Electric);
        Assert.True(result.Filters.Water);
        Assert.False(result.Filters.Sewer);
        Assert.Equal(2, result.FetchedSites);
        var match = Assert.Single(result.Matches);
        Assert.Equal("001", match.SiteNo);
        Assert.Equal("AA", match.Status);
        Assert.Contains("siteId=1984", match.BookingUrl);
        Assert.Contains("lengthOfStay=2", match.BookingUrl);
        Assert.Contains("29.8530333,-98.5045694", result.MapUrl);
    }

    [Fact]
    public async Task Client_rejects_excessive_reported_total_before_pagination()
    {
        var requests = new List<Uri>();
        var handler = new StubHttpHandler(request =>
        {
            var requestUri = request.RequestUri!;
            requests.Add(requestUri);
            return requestUri.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<span id='resulttotal'>251</span>") };
        });
        using var httpClient = new HttpClient(handler);
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11"]);

        var exception = await Assert.ThrowsAsync<ProviderLimitException>(() => client.SearchAsync(options, CancellationToken.None));

        Assert.StartsWith("Provider data limit error:", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(requests, uri => uri.Query.Contains("startIdx=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Client_rejects_reported_total_outside_integer_range_as_provider_limit()
    {
        var handler = new StubHttpHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<span id='resulttotal'>2147483648</span>") });
        using var httpClient = new HttpClient(handler);
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11"]);

        var exception = await Assert.ThrowsAsync<ProviderLimitException>(() => client.SearchAsync(options, CancellationToken.None));

        Assert.StartsWith("Provider data limit error:", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Client_rejects_calendar_response_with_excessive_declared_length()
    {
        var requests = new List<Uri>();
        var oversizedCalendar = new string('x', 1_048_577);
        var handler = new StubHttpHandler(request =>
        {
            var requestUri = request.RequestUri!;
            requests.Add(requestUri);
            return requestUri.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(oversizedCalendar, Encoding.UTF8, "text/html") };
        });
        using var httpClient = new HttpClient(handler);
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11"]);

        var exception = await Assert.ThrowsAsync<ProviderLimitException>(() => client.SearchAsync(options, CancellationToken.None));

        Assert.StartsWith("Provider response size error:", exception.Message, StringComparison.Ordinal);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task Client_rejects_calendar_response_that_exceeds_limit_when_length_is_unknown()
    {
        var requests = new List<Uri>();
        var content = new UnknownLengthContent(new byte[1_048_577]);
        var handler = new StubHttpHandler(request =>
        {
            var requestUri = request.RequestUri!;
            requests.Add(requestUri);
            return requestUri.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        using var httpClient = new HttpClient(handler);
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11"]);

        var exception = await Assert.ThrowsAsync<ProviderLimitException>(() => client.SearchAsync(options, CancellationToken.None));

        Assert.StartsWith("Provider response size error:", exception.Message, StringComparison.Ordinal);
        Assert.InRange(content.BytesRead, 1_048_576, 1_048_577);
        Assert.Equal(2, requests.Count);
    }

    [Fact]
    public async Task Client_falls_back_to_utf8_for_unknown_calendar_charset()
    {
        var content = new StringContent("<span id='resulttotal'>0</span>", Encoding.UTF8, "text/html");
        content.Headers.ContentType!.CharSet = "not-a-real-charset";
        var handler = new StubHttpHandler(request =>
            request.RequestUri!.AbsolutePath.EndsWith("campgroundDetails.do", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("ok") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        using var httpClient = new HttpClient(handler);
        var client = new ReserveAmericaAvailabilityClient(httpClient);
        var options = AvailabilityOptions.Parse(["--park", "guadalupe", "--date", "2026-11-11"]);

        var result = await client.SearchAsync(options, CancellationToken.None);

        Assert.Equal(0, result.FetchedSites);
    }

    [Fact]
    public async Task Command_prints_text_json_and_help()
    {
        var result = new AvailabilityResult(
            "Guadalupe River State Park",
            "1200059",
            new DateOnly(2026, 11, 11),
            2,
            new DateOnly(2026, 11, 7),
            new AvailabilityFilters(Electric: true, Water: true, Sewer: false),
            2,
            1,
            "https://maps.example",
            [
                new CampsiteMatch(
                    "001",
                    "1984",
                    "CEDAR SAGE",
                    "Campsite Electric",
                    "8",
                    "20 Back-In",
                    ["Water Hookup"],
                    HasElectric: true,
                    HasWater: true,
                    HasSewer: false,
                    "AA",
                    "https://book.example")
            ]);
        var client = new StubAvailabilityClient(result);
        var console = new CapturingConsole();
        var command = new AvailabilityCommand(client, console);

        Assert.Equal(0, await command.ExecuteAsync(["availability", "--park", "guadalupe", "--date", "2026-11-11", "--limit", "1"], CancellationToken.None));
        Assert.Contains("Available matches: 1 of 2 fetched sites", console.Output);
        Assert.Contains("Amenities: Water Hookup", console.Output);

        console.Clear();
        Assert.Equal(0, await command.ExecuteAsync(["--park", "guadalupe", "--date", "2026-11-11", "--json"], CancellationToken.None));
        Assert.Contains("\"park\": \"Guadalupe River State Park\"", console.Output);

        console.Clear();
        Assert.Equal(0, await command.ExecuteAsync(["--help"], CancellationToken.None));
        Assert.Contains("camp-somewhere availability", console.Output);
    }

    [Fact]
    public void Text_formatter_reports_hidden_results()
    {
        var result = new AvailabilityResult(
            "Park",
            "1",
            new DateOnly(2026, 1, 1),
            2,
            new DateOnly(2025, 12, 27),
            new AvailabilityFilters(false, false, false),
            3,
            2,
            "map",
            [
                new CampsiteMatch("1", null, null, null, null, null, [], false, false, false, "AA", "book1"),
                new CampsiteMatch("2", null, null, null, null, null, [], false, false, false, "AA", "book2")
            ]);

        var text = TextResultFormatter.Format(result, 1);

        Assert.Contains("Showing 1 of 2", text);
    }

    private const string FirstCalendarPage = """
    <span id='resulttotal'>26</span>
    <div class='br'>
      <div id='div1984' class='siteListLabel'>
        <a href='/camping/guadalupe-river-state-park/r/campsiteDetails.do?contractCode=TX&amp;siteId=1984&amp;parkId=1200059' aria-label='Site: 001 (1984)'>001</a>
      </div>
      <div class='td'>CEDAR SAGE</div>
      <div class='td'>Campsite Electric</div>
      <div class='td maxPeopleCell'>8</div>
      <div class='td'>20 Back-In</div>
      <div class='td amenitiesicons'>
        <img alt='View site 001 on map'>
        <img alt='Electric Hookup available: 30 amp'>
        <img alt='Water Hookup'>
        <img alt='Sewer Hookup - no'>
      </div>
      <a href='book?arvdate=11/11/2026'>A</a>
      <a href='book?arvdate=11/12/2026'>A</a>
      <span title='Reserved 11/13/2026'>R</span>
    </div>
    """;

    private const string SecondCalendarPage = """
    <div class='br'>
      <div id='div2076' class='siteListLabel'>
        <a href='/camping/guadalupe-river-state-park/r/campsiteDetails.do?contractCode=TX&amp;siteId=2076&amp;parkId=1200059' aria-label='Site: 088 (2076)'>088</a>
      </div>
      <div class='td'>WAGON FORD</div>
      <div class='td'>Campsite with Water</div>
      <div class='td maxPeopleCell'>8</div>
      <div class='td amenitiesicons'>
        <img alt='Electric Hookup - no'>
        <img alt='Full Hookup - no'>
      </div>
      <a href='book?arvdate=11/11/2026'>A</a>
      <a href='book?arvdate=11/12/2026'>A</a>
    </div>
    """;

    private sealed class StubAvailabilityClient(AvailabilityResult result) : IAvailabilityClient
    {
        public Task<AvailabilityResult> SearchAsync(AvailabilityOptions options, CancellationToken cancellationToken) => Task.FromResult(result);
    }

    private sealed class CapturingConsole : IConsole
    {
        public string Output { get; private set; } = string.Empty;

        public void Write(string text) => Output += text;

        public void Error(string text) => Output += text;

        public void Clear() => Output = string.Empty;
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }

    private sealed class UnknownLengthContent(byte[] bytes) : HttpContent
    {
        public int BytesRead { get; private set; }

        protected override Task<Stream> CreateContentReadStreamAsync() =>
            Task.FromResult<Stream>(new CountingReadStream(bytes, count => BytesRead += count));

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

    private sealed class CountingReadStream(byte[] bytes, Action<int> recordBytes) : Stream
    {
        private int position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => bytes.Length;
        public override long Position
        {
            get => position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var amount = Math.Min(count, bytes.Length - position);
            bytes.AsSpan(position, amount).CopyTo(buffer.AsSpan(offset, amount));
            position += amount;
            recordBytes(amount);
            return amount;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var amount = Math.Min(buffer.Length, bytes.Length - position);
            bytes.AsMemory(position, amount).CopyTo(buffer[..amount]);
            position += amount;
            recordBytes(amount);
            return ValueTask.FromResult(amount);
        }

        public override void Flush() => throw new NotSupportedException();
        public override Task FlushAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
