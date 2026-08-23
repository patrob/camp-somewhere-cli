using System.Text.Json;
using System.Text.Json.Serialization;

namespace CampSomewhere.Cli.Slices.Availability;

public static class CampSomewhereJson
{
    public static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
}
