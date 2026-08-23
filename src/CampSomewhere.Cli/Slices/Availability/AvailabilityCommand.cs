using System.Text.Json;

namespace CampSomewhere.Cli.Slices.Availability;

public sealed class AvailabilityCommand(
    IAvailabilityClient client,
    IConsole console)
{
    public const string Usage = """
    Usage:
      camp-somewhere availability --park guadalupe --date 2026-11-12 --nights 2 [--electric] [--water] [--sewer]

    Options:
      --park NAME       Park alias. Currently: guadalupe
      --date DATE       Arrival date, YYYY-MM-DD or M/D/YYYY
      --nights N        Consecutive nights required. Default: 2
      --electric        Require electric hookup or electric campsite type
      --water           Require water hookup or water/full-hookup campsite type
      --sewer           Require sewer hookup or full-hookup campsite type
      --limit N         Number of results to print. Default: 20
      --json            Print JSON instead of text
      --help            Show this help
    """;

    public async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        if (args is ["availability", .. var rest])
        {
            args = rest;
        }

        var options = AvailabilityOptions.Parse(args);
        if (options.ShowHelp)
        {
            console.Write(Usage);
            return 0;
        }

        var result = await client.SearchAsync(options, cancellationToken);
        if (options.Json)
        {
            console.Write(JsonSerializer.Serialize(result, CampSomewhereJson.SerializerOptions));
            return 0;
        }

        console.Write(TextResultFormatter.Format(result, options.Limit));
        return 0;
    }
}
