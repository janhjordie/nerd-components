using System.Text.Json;
using TheNerdCollective.Integrations.Dar.Services.Dar.Internal;
using Xunit;

namespace TheNerdCollective.Integrations.Dar.IntegrationTests;

public sealed class DarRestHusnummerCoordinateReaderUnitTests
{
    [Fact]
    public void TryReadWgs84_reads_koordinater_object()
    {
        const string json = """
            {
              "adgangspunkt": {
                "koordinater": { "x": 723400.12, "y": 6212500.55 }
              }
            }
            """;

        using var document = JsonDocument.Parse(json);
        var ok = DarRestHusnummerCoordinateReader.TryReadWgs84(
            document.RootElement,
            out var latitude,
            out var longitude);

        Assert.True(ok);
        Assert.InRange(latitude, 55.5, 56.5);
        Assert.InRange(longitude, 12.0, 13.0);
    }
}