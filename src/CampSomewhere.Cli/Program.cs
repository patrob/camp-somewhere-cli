using System.Diagnostics.CodeAnalysis;
using CampSomewhere.Cli.Availability;

namespace CampSomewhere.Cli;

[ExcludeFromCodeCoverage]
internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        using var httpClient = new HttpClient();
        var console = new SystemConsole();
        var command = new AvailabilityCommand(new ReserveAmericaAvailabilityClient(httpClient), console);

        try
        {
            return await command.ExecuteAsync(args, CancellationToken.None);
        }
        catch (CliException exception)
        {
            console.Error(exception.Message);
            console.Write(AvailabilityCommand.Usage);
            return 2;
        }
        catch (ProviderLimitException exception)
        {
            console.Error(exception.Message);
            return 1;
        }
        catch (HttpRequestException exception)
        {
            console.Error($"Network error: {exception.Message}");
            return 1;
        }
    }
}
