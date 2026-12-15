using TheNerdCollective.Integrations.Dar.GraphQL;
using TheNerdCollective.Integrations.Dar.Models;
using TheNerdCollective.Integrations.Dar.Services;
using Xunit;

namespace TheNerdCollective.Integrations.Dar.IntegrationTests;

public sealed class DarPostnummerIntegrationTests
{
    [SkippableFact]
    public async Task GetAllActiveAsync_returnerer_mindst_500_aktive_postnumre_indeholdende_2730()
    {
        var services = CreateServices();
        var postnumre = await services.Dar.Postnummer.GetAllActiveAsync();

        Assert.True(postnumre.Count >= 500, $"Forventede mindst 500 postnumre, fik {postnumre.Count}.");
        Assert.Contains(postnumre, p => p.Postnummer == "2730");
        Assert.Equal(postnumre.OrderBy(p => p.Postnummer, StringComparer.Ordinal), postnumre);
        Assert.All(postnumre, p =>
        {
            Assert.Matches("^[0-9]{4}$", p.Postnummer);
            Assert.False(string.IsNullOrWhiteSpace(p.Postdistrikt));
        });
    }

    [SkippableFact]
    [Trait("Category", "Slow")]
    public async Task GetByMunicipalityCodeAsync_returnerer_postnumre_for_Koebenhavn()
    {
        var services = CreateServices();
        var postnumre = await services.Dar.Postnummer.GetByMunicipalityCodeAsync("0101");

        Assert.NotEmpty(postnumre);
        Assert.All(postnumre, p => Assert.Matches("^[0-9]{4}$", p.Postnummer));
    }

    [SkippableFact]
    public async Task GetByMunicipalityCodeAsync_returnerer_postnumre_for_Helsingoer()
    {
        var services = CreateServices();
        var postnumre = await services.Dar.Postnummer.GetByMunicipalityCodeAsync("0217");

        Assert.NotEmpty(postnumre);
        Assert.Contains(postnumre, p => p.Postnummer == "3000");
        Assert.All(postnumre, p => Assert.Matches("^[0-9]{4}$", p.Postnummer));
    }

    [SkippableFact]
    public async Task GetByPostalCodesAsync_returnerer_2100()
    {
        var services = CreateServices();
        var results = await services.Dar.Postnummer.GetByPostalCodesAsync(new[] { "2100" });

        Assert.Contains(results, p => p.Postnummer == "2100");
        Assert.All(results, p => Assert.False(string.IsNullOrWhiteSpace(p.Postdistrikt)));
    }

    [SkippableFact]
    public async Task GetByPostalCodesAsync_herlev_batch_returnerer_forskellige_kommunekoder()
    {
        var services = CreateServices();
        var results = await services.Dar.Postnummer.GetByPostalCodesAsync(
            new[] { "2730", "2750", "2610", "2800" });

        Assert.True(results.Count >= 2, $"Forventede mindst 2 postnumre, fik {results.Count}.");
        var codes = results
            .Select(p => p.Kommunekode)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(codes.Count >= 2, $"Forventede mindst 2 kommunekoder, fik {string.Join(", ", codes)}.");
        Assert.Contains(results, p => p.Postnummer == "2730" && p.Kommunekode == "0163");
    }

    [SkippableFact]
    public async Task GetByPostalCodesAsync_accepterer_pipe_separeret_streng()
    {
        var services = CreateServices();
        var results = await services.Dar.Postnummer.GetByPostalCodesAsync(
            new[] { "2730|2750" });

        Assert.Equal(2, results.Count);
        Assert.Contains(results, p => p.Postnummer == "2730");
        Assert.Contains(results, p => p.Postnummer == "2750");
    }

    [SkippableFact]
    public async Task SearchActiveCitiesByQueryAsync_helsingor_pin_closer_to_city_than_kommune_center()
    {
        var services = CreateServices();
        var hits = await services.Dar.Postnummer.SearchActiveCitiesByQueryAsync("3000", limit: 3);

        Assert.NotEmpty(hits);
        var helsingor = hits.First(h => h.PostalCode == "3000");
        Assert.NotNull(helsingor.Latitude);
        Assert.NotNull(helsingor.Longitude);
        var lat = helsingor.Latitude!.Value;
        var lng = helsingor.Longitude!.Value;

        // Kommune repræsentativ punkt (gammel adfærd) lå ~7 km vest for byen.
        var kommuneCenterLat = 56.038439;
        var kommuneCenterLng = 12.497074;
        var distFromOldKm = HaversineKm(lat, lng, kommuneCenterLat, kommuneCenterLng);
        Assert.True(
            distFromOldKm > 2.0,
            $"Forventede postdistrikts-center langt fra kommune-centroid; afstand {distFromOldKm:F2} km");

        // Ca. by / postdistrikt (Nominatim / Google — ikke præcise krav).
        Assert.InRange(lat, 56.02, 56.06);
        Assert.InRange(lng, 12.52, 12.66);
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double r = 6371.0;
        var p = Math.PI / 180.0;
        var a = Math.Sin((lat2 - lat1) * p / 2) * Math.Sin((lat2 - lat1) * p / 2)
                + Math.Cos(lat1 * p) * Math.Cos(lat2 * p)
                * Math.Sin((lon2 - lon1) * p / 2) * Math.Sin((lon2 - lon1) * p / 2);
        return 2 * r * Math.Asin(Math.Sqrt(a));
    }

    [SkippableFact]
    public async Task SearchActiveCitiesByQueryAsync_finds_soroe()
    {
        var services = CreateServices();
        var hits = await services.Dar.Postnummer.SearchActiveCitiesByQueryAsync("Sorø", limit: 5);

        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.PostalCode == "4180" && h.CityName.Contains("Sor", StringComparison.OrdinalIgnoreCase));
        Assert.All(hits, h => Assert.False(string.IsNullOrWhiteSpace(h.MunicipalityCode)));
    }

    [SkippableFact]
    public async Task GetAllActiveWithKommuneAsync_returnerer_kommune_for_2730()
    {
        var services = CreateServices();
        var postnumre = await services.Dar.Postnummer.GetAllActiveWithKommuneAsync();

        Assert.True(postnumre.Count >= 500, $"Forventede mindst 500 postnumre, fik {postnumre.Count}.");
        var herlev = postnumre.FirstOrDefault(p => p.Postnummer == "2730");
        Assert.NotNull(herlev);
        Assert.Equal("0163", herlev.Kommunekode);
    }

    private static DarServices CreateServices()
    {
        try
        {
            return IntegrationTestEnvironment.CreateServices();
        }
        catch (DatafordelerApiException ex) when (ex.ResponseBody.Contains("DAF-AUTH-0005", StringComparison.Ordinal))
        {
            Skip.If(
                true,
                "IP-adressen er ikke whitelisted i Datafordeler Administration (DAF-AUTH-0005). " +
                "Tilføj din udgående IP under https://administration.datafordeler.dk/");
            throw;
        }
    }
}
