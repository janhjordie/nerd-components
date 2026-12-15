using System.Linq;
using System.Text.Json;

namespace TheNerdCollective.Integrations.Dar.Services.Dar.Internal;

/// <summary>DAWA GeoJSON <c>visueltcenter</c> as <c>[longitude, latitude]</c>.</summary>
internal static class DawaVisualCenterReader
{
    internal static (double? Latitude, double? Longitude) Read(JsonElement element)
    {
        if (!element.TryGetProperty("visueltcenter", out var center) || center.ValueKind != JsonValueKind.Array)
        {
            return (null, null);
        }

        var values = center.EnumerateArray().Select(v => v.GetDouble()).ToArray();
        if (values.Length < 2)
        {
            return (null, null);
        }

        return (values[1], values[0]);
    }
}