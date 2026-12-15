using System;
using System.Text.Json;
using TheNerdCollective.Integrations.Dar.Mapping;

namespace TheNerdCollective.Integrations.Dar.Services.Dar.Internal;

/// <summary>EPSG:25832 adgangspunkt fra DAR REST/Adressevælger JSON → WGS84.</summary>
internal static class DarRestHusnummerCoordinateReader
{
    internal static bool TryReadWgs84(JsonElement husnummer, out double latitude, out double longitude)
    {
        latitude = 0;
        longitude = 0;

        if (!TryGetProperty(husnummer, "adgangspunkt", out var adgangspunkt))
        {
            return false;
        }

        if (!TryReadEtrs89(adgangspunkt, out var easting, out var northing))
        {
            return false;
        }

        (latitude, longitude) = Etrs89Utm32NConverter.ToWgs84(easting, northing);
        return !double.IsNaN(latitude) && !double.IsInfinity(latitude)
               && !double.IsNaN(longitude) && !double.IsInfinity(longitude);
    }

    private static bool TryReadEtrs89(JsonElement adgangspunkt, out double easting, out double northing)
    {
        easting = 0;
        northing = 0;

        if (TryGetProperty(adgangspunkt, "koordinater", out var koordinater)
            && TryGetProperty(koordinater, "x", out var x)
            && TryGetProperty(koordinater, "y", out var y))
        {
            easting = x.GetDouble();
            northing = y.GetDouble();
            return true;
        }

        if (TryGetProperty(adgangspunkt, "geometri", out var geometri)
            && TryGetProperty(geometri, "coordinates", out var coordinates)
            && coordinates.ValueKind == JsonValueKind.Array
            && coordinates.GetArrayLength() >= 2)
        {
            easting = coordinates[0].GetDouble();
            northing = coordinates[1].GetDouble();
            return true;
        }

        return false;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.TryGetProperty(name, out value))
        {
            return true;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}