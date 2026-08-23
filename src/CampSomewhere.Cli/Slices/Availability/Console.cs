using System.Diagnostics.CodeAnalysis;

namespace CampSomewhere.Cli.Slices.Availability;

public interface IConsole
{
    void Write(string text);

    void Error(string text);
}

[ExcludeFromCodeCoverage]
public sealed class SystemConsole : IConsole
{
    public void Write(string text) => Console.WriteLine(text);

    public void Error(string text) => Console.Error.WriteLine(text);
}
