using DominoRush.Application;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DominoRush.Server.Http;

public static class ApiJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}
