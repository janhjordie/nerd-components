using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using TheNerdCollective.Integrations.Dar.Configuration;
using TheNerdCollective.Integrations.Dar.GraphQL;
using TheNerdCollective.Integrations.Dar.Json;
using TheNerdCollective.Integrations.Dar.Mapping;
using TheNerdCollective.Integrations.Dar.Models;
using TheNerdCollective.Integrations.Dar.Services.Dar.Internal;
using TheNerdCollective.Integrations.Dar.Services.Internal;

namespace TheNerdCollective.Integrations.Dar.Services.Dar;

/// <summary>Aktive DAR-postnumre via GraphQL med DAWA/REST til kommune-metadata.</summary>
public sealed class DarPostnummerService
{
    private const string ActiveStatus = "3";

    private readonly GraphQlDataAccessor _accessor;
    private readonly DawaPostnummerClient _dawaClient;
    private readonly DarPostnummerRestClient _restClient;
    private readonly PostnummerKommuneRestResolver _kommuneResolver;
    private readonly DarKommuneService _kommuneService;
    private readonly DarPostnummerOptions _options;

    public DarPostnummerService(
        GraphQlDataAccessor accessor,
        HttpClient httpClient,
        string apiKey,
        DarPostnummerOptions options,
        DarKommuneService kommuneService)
    {
        _accessor = accessor ?? throw new ArgumentNullException(nameof(accessor));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _kommuneService = kommuneService ?? throw new ArgumentNullException(nameof(kommuneService));
        _dawaClient = new DawaPostnummerClient(httpClient, options);
        _restClient = new DarPostnummerRestClient(httpClient, apiKey, options);
        _kommuneResolver = new PostnummerKommuneRestResolver(accessor, httpClient, apiKey, options);
    }

    /// <summary>Returnerer alle aktive postnumre (DAR status 3) sorteret efter postnummer.</summary>
    public async Task<IReadOnlyList<PostnummerDto>> GetAllActiveAsync(CancellationToken cancellationToken = default)
    {
        if (PostnummerCache.TryGetActive(_options.CacheDuration, out var cached))
        {
            return cached;
        }

        var temporal = GraphQlDataAccessor.CreateTemporalVariables();
        var nodes = await _accessor.FetchAllDarNodesAsync(
            GraphQlQueries.GetAllPostnumre,
            after => new PostnummerListVariables(temporal.Virkningstid, temporal.Registreringstid, after),
            "DAR_Postnummer",
            cancellationToken).ConfigureAwait(false);

        var postnumre = DarJsonSerializer.DeserializeList<PostnummerGraphDto>(nodes)
            .Where(p => string.Equals(p.Status, ActiveStatus, StringComparison.Ordinal))
            .Select(MapBasic)
            .Where(p => !string.IsNullOrWhiteSpace(p.Postnummer))
            .GroupBy(p => p.Postnummer, StringComparer.Ordinal)
            .Select(g => g.First())
            .OrderBy(p => p.Postnummer, StringComparer.Ordinal)
            .ToList();

        if (postnumre.Count == 0)
        {
            throw new InvalidOperationException(
                "Ingen aktive postnumre returneret fra DAR GraphQL (DAR_Postnummer).");
        }

        PostnummerCache.SetActive(postnumre, _options.CacheDuration);
        return postnumre;
    }

    /// <summary>Returnerer alle aktive postnumre inkl. primær kommune (cache 30 dage).</summary>
    public Task<IReadOnlyList<PostnummerMedKommuneDto>> GetAllActiveWithKommuneAsync(
        CancellationToken cancellationToken = default) =>
        ResolveAllWithKommuneAsync(cancellationToken);

    /// <summary>
    /// Fri-tekst søgning i aktive postdistrikter (by-navn eller postnummer) til nearest-city UI.
    /// Kommune beriges for hvert hit; kort-pin fra DAR postdistrikt (husnummer-adgangspunkter), ellers kommune, derefter DAWA.
    /// </summary>
    public async Task<IReadOnlyList<CityAutocompleteDto>> SearchActiveCitiesByQueryAsync(
        string query,
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var cappedLimit = limit < 1 ? 1 : limit > 40 ? 40 : limit;
        var candidates = PostnummerCitySearch.FilterAndRank(
            await GetAllActiveAsync(cancellationToken).ConfigureAwait(false),
            query,
            cappedLimit);

        if (candidates.Count == 0)
        {
            return Array.Empty<CityAutocompleteDto>();
        }

        var kommuneCentroids = await BuildKommuneCentroidLookupAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<CityAutocompleteDto>(candidates.Count);

        foreach (var batch in Batch(candidates, Math.Max(1, _options.MaxParallelKommuneLookups)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tasks = batch
                .Select(p => ResolveKommuneAsync(p, cancellationToken))
                .ToArray();

            var resolved = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var item in resolved)
            {
                if (item is null)
                {
                    continue;
                }

                double? latitude = null;
                double? longitude = null;
                var districtCenter = await _kommuneResolver
                    .TryGetDistrictMapCenterWgs84Async(item.Postnummer, _options.CacheDuration, cancellationToken)
                    .ConfigureAwait(false);
                if (districtCenter is { } district)
                {
                    latitude = district.Latitude;
                    longitude = district.Longitude;
                }
                else if (!string.IsNullOrWhiteSpace(item.Kommunekode)
                         && kommuneCentroids.TryGetValue(NormalizeKommunekode(item.Kommunekode!), out var centroid))
                {
                    latitude = centroid.Latitude;
                    longitude = centroid.Longitude;
                }
                else
                {
                    var postalCenter = await _dawaClient
                        .TryGetVisualCenterByPostalCodeAsync(item.Postnummer, cancellationToken)
                        .ConfigureAwait(false);
                    if (postalCenter is { } postal)
                    {
                        latitude = postal.Latitude;
                        longitude = postal.Longitude;
                    }
                }

                results.Add(new CityAutocompleteDto
                {
                    PostalCode = item.Postnummer,
                    CityName = item.Postdistrikt,
                    MunicipalityCode = item.Kommunekode,
                    MunicipalityName = item.Kommunenavn,
                    Latitude = latitude,
                    Longitude = longitude
                });
            }
        }

        return results
            .OrderBy(r => r.CityName, StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), true))
            .ThenBy(r => r.PostalCode, StringComparer.Ordinal)
            .Take(cappedLimit)
            .ToList();
    }

    /// <summary>Postnumre hvis primære kommune matcher kommunekode (fire cifre, fx "0101").</summary>
    public async Task<IReadOnlyList<PostnummerDto>> GetByMunicipalityCodeAsync(
        string kommunekode,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = NormalizeKommunekode(kommunekode);

        if (_options.EnableDawaEnrichment)
        {
            var dawaResults = await _dawaClient.GetByMunicipalityCodeAsync(normalizedCode, cancellationToken)
                .ConfigureAwait(false);
            if (dawaResults.Count > 0)
            {
                return dawaResults
                    .Select(ToBasic)
                    .OrderBy(p => p.Postnummer, StringComparer.Ordinal)
                    .ToList();
            }
        }

        var fromNationalEnrichment = await FilterByMunicipalityViaParallelKommuneLookupAsync(
                normalizedCode,
                cancellationToken)
            .ConfigureAwait(false);
        if (fromNationalEnrichment.Count > 0)
        {
            return fromNationalEnrichment;
        }

        var fromGraphQl = await TryGetByMunicipalityFromKommunePostnumreAsync(normalizedCode, cancellationToken)
            .ConfigureAwait(false);

        return fromGraphQl;
    }

    /// <summary>Resolver et eller flere postnumre inkl. primær kommune.</summary>
    public async Task<IReadOnlyList<PostnummerMedKommuneDto>> GetByPostalCodesAsync(
        IEnumerable<string> postalCodes,
        CancellationToken cancellationToken = default)
    {
        if (postalCodes is null)
        {
            throw new ArgumentNullException(nameof(postalCodes));
        }

        var normalizedCodes = NormalizePostalCodes(postalCodes);
        if (normalizedCodes.Count == 0)
        {
            throw new ArgumentException("Mindst ét postnummer skal angives.", nameof(postalCodes));
        }

        var activeByCode = await BuildActiveLookupAsync(cancellationToken).ConfigureAwait(false);
        var basics = new List<PostnummerDto>(normalizedCodes.Count);

        foreach (var code in normalizedCodes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!activeByCode.TryGetValue(code, out var basic))
            {
                basic = await TryLookupInactivePostalCodeAsync(code, cancellationToken).ConfigureAwait(false);
            }

            if (basic is not null)
            {
                basics.Add(basic);
            }
        }

        var results = new List<PostnummerMedKommuneDto>(basics.Count);
        foreach (var batch in Batch(basics, Math.Max(1, _options.MaxParallelKommuneLookups)))
        {
            var tasks = batch
                .Select(p => ResolveKommuneAsync(p, cancellationToken))
                .ToArray();

            var resolved = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var item in resolved)
            {
                if (item is not null)
                {
                    results.Add(item);
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Returnerer aktive postnumre inden for en cirkel (WGS84) med alle tilknyttede kommuner.
    /// Prøver Datafordeler (DAGI geometri + DAR) først; falder tilbage til DAWA når
    /// <see cref="DarPostnummerOptions.EnableDawaEnrichment"/> er sand og Datafordeler ikke har data endnu.
    /// </summary>
    public async Task<IReadOnlyList<PostnummerMedKommunerDto>> GetByCircleAsync(
        double longitude,
        double latitude,
        int radiusMeters,
        CancellationToken cancellationToken = default)
    {
        ValidateCircleParameters(longitude, latitude, radiusMeters);

        var cacheKey =
            $"{longitude.ToString("F8", CultureInfo.InvariantCulture)}|" +
            $"{latitude.ToString("F8", CultureInfo.InvariantCulture)}|{radiusMeters}";
        if (PostnummerCache.TryGetCircle(cacheKey, _options.CircleCacheDuration, out var cached))
        {
            return cached;
        }

        var polygonWkt = GeoCircleHelper.CreateCirclePolygonWkt(longitude, latitude, radiusMeters);
        var kommuner = await _kommuneService
            .FindKommunerByGeometryAsync(polygonWkt, includeWfsFallback: true, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<PostnummerMedKommunerDto> ordered;

        if (kommuner.Count == 0)
        {
            ordered = await TryDawaCircleFallbackAsync(longitude, latitude, radiusMeters, cancellationToken)
                .ConfigureAwait(false);
            PostnummerCache.SetCircle(cacheKey, ordered, _options.CircleCacheDuration);
            return ordered;
        }

        var merged = new Dictionary<string, PostnummerMedKommunerDto>(StringComparer.Ordinal);

        foreach (var kommune in kommuner)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(kommune.Kommunekode))
            {
                continue;
            }

            var postnumre = await _kommuneResolver.GetByKommunekodeAsync(kommune.Kommunekode!, cancellationToken)
                .ConfigureAwait(false);

            foreach (var postnummer in postnumre)
            {
                merged[postnummer.Postnummer] = postnummer;
            }
        }

        var activeLookup = await BuildActiveLookupAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<PostnummerMedKommunerDto>(merged.Count);

        foreach (var candidate in merged.Values.OrderBy(p => p.Postnummer, StringComparer.Ordinal))
        {
            activeLookup.TryGetValue(candidate.Postnummer, out var basic);
            var postdistrikt = !string.IsNullOrWhiteSpace(candidate.Postdistrikt)
                ? candidate.Postdistrikt
                : basic?.Postdistrikt ?? string.Empty;

            var enriched = await ResolveAllKommunerAsync(
                candidate.Postnummer,
                postdistrikt,
                cancellationToken).ConfigureAwait(false);

            if (enriched is not null)
            {
                results.Add(enriched);
            }
        }

        ordered = results.Count > 0
            ? results
            : await TryDawaCircleFallbackAsync(longitude, latitude, radiusMeters, cancellationToken)
                .ConfigureAwait(false);

        PostnummerCache.SetCircle(cacheKey, ordered, _options.CircleCacheDuration);
        return ordered;
    }

    private async Task<IReadOnlyList<PostnummerMedKommunerDto>> TryDawaCircleFallbackAsync(
        double longitude,
        double latitude,
        int radiusMeters,
        CancellationToken cancellationToken)
    {
        if (!_options.EnableDawaEnrichment)
        {
            return Array.Empty<PostnummerMedKommunerDto>();
        }

        return await _dawaClient.GetByCircleAsync(longitude, latitude, radiusMeters, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<PostnummerMedKommunerDto?> ResolveAllKommunerAsync(
        string postnummer,
        string postdistrikt,
        CancellationToken cancellationToken)
    {
        var fromDatafordeler = await _kommuneResolver.ResolveAllKommunerAsync(postnummer, postdistrikt, cancellationToken)
            .ConfigureAwait(false);
        if (fromDatafordeler is not null)
        {
            return fromDatafordeler;
        }

        if (_options.EnableDawaEnrichment)
        {
            var dawa = await _dawaClient.GetByPostalCodeWithAllKommunerAsync(postnummer, cancellationToken)
                .ConfigureAwait(false);
            if (dawa is not null)
            {
                return string.IsNullOrWhiteSpace(dawa.Postdistrikt)
                    ? dawa with { Postdistrikt = postdistrikt }
                    : dawa;
            }
        }

        return fromDatafordeler;
    }

    /// <summary>
    /// Postnumre for en kommunekode inkl. alle tilknyttede kommuner pr. postnummer.
    /// Prøver DAWA når <see cref="DarPostnummerOptions.EnableDawaEnrichment"/> er sand;
    /// ellers Datafordeler (DAR GraphQL + REST).
    /// </summary>
    public async Task<IReadOnlyList<PostnummerMedKommunerDto>> GetByMunicipalityCodeWithKommunerAsync(
        string kommunekode,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = NormalizeKommunekode(kommunekode);

        if (_options.EnableDawaEnrichment)
        {
            var dawaResults = await _dawaClient
                .GetByMunicipalityCodeWithAllKommunerAsync(normalizedCode, cancellationToken)
                .ConfigureAwait(false);
            if (dawaResults.Count > 0)
            {
                return dawaResults;
            }
        }

        var fromDatafordeler = await EnrichPostdistrikterAsync(
                await _kommuneResolver.GetByKommunekodeAsync(normalizedCode, cancellationToken)
                    .ConfigureAwait(false),
                cancellationToken)
            .ConfigureAwait(false);
        if (fromDatafordeler.Count > 0)
        {
            return fromDatafordeler;
        }

        return fromDatafordeler;
    }

    private static void ValidateCircleParameters(double longitude, double latitude, int radiusMeters)
    {
        if (latitude is < -90 or > 90)
        {
            throw new ArgumentOutOfRangeException(nameof(latitude), latitude, "Breddegrad skal være mellem -90 og 90.");
        }

        if (longitude is < -180 or > 180)
        {
            throw new ArgumentOutOfRangeException(nameof(longitude), longitude, "Længdegrad skal være mellem -180 og 180.");
        }

        if (radiusMeters <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radiusMeters), radiusMeters, "Radius skal være positiv.");
        }
    }

    private async Task<Dictionary<string, PostnummerDto>> BuildActiveLookupAsync(CancellationToken cancellationToken)
    {
        var all = await GetAllActiveAsync(cancellationToken).ConfigureAwait(false);
        return all.ToDictionary(p => p.Postnummer, StringComparer.Ordinal);
    }

    private async Task<IReadOnlyList<PostnummerDto>> TryGetByMunicipalityFromKommunePostnumreAsync(
        string normalizedKommunekode,
        CancellationToken cancellationToken)
    {
        var postnumre = await _kommuneResolver
            .GetPostnumreByKommunekodeAsync(normalizedKommunekode, cancellationToken)
            .ConfigureAwait(false);
        if (postnumre.Count == 0)
        {
            return Array.Empty<PostnummerDto>();
        }

        var active = await BuildActiveLookupAsync(cancellationToken).ConfigureAwait(false);
        return postnumre
            .Select(postnummer =>
            {
                active.TryGetValue(postnummer, out var basic);
                return new PostnummerDto
                {
                    Postnummer = postnummer,
                    Postdistrikt = basic?.Postdistrikt ?? string.Empty
                };
            })
            .OrderBy(p => p.Postnummer, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<IReadOnlyList<PostnummerMedKommunerDto>> EnrichPostdistrikterAsync(
        IReadOnlyList<PostnummerMedKommunerDto> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0 || rows.All(r => !string.IsNullOrWhiteSpace(r.Postdistrikt)))
        {
            return rows;
        }

        var active = await BuildActiveLookupAsync(cancellationToken).ConfigureAwait(false);
        return rows
            .Select(row =>
            {
                if (!string.IsNullOrWhiteSpace(row.Postdistrikt))
                {
                    return row;
                }

                active.TryGetValue(row.Postnummer, out var basic);
                return row with
                {
                    Postdistrikt = basic?.Postdistrikt ?? string.Empty
                };
            })
            .ToList();
    }

    private async Task<PostnummerDto?> TryLookupInactivePostalCodeAsync(
        string postnummer,
        CancellationToken cancellationToken)
    {
        var temporal = GraphQlDataAccessor.CreateTemporalVariables();
        var nodes = await _accessor.FetchDarNodesAsync(
            GraphQlQueries.GetPostnummerByCode,
            new PostnummerByCodeVariables(postnummer, temporal.Virkningstid, temporal.Registreringstid),
            "DAR_Postnummer",
            cancellationToken).ConfigureAwait(false);

        if (nodes.GetArrayLength() == 0)
        {
            return null;
        }

        var dto = DarJsonSerializer.DeserializeRequired<PostnummerGraphDto>(nodes[0]);
        return MapBasic(dto);
    }

    private async Task<IReadOnlyList<PostnummerDto>> FilterByMunicipalityViaParallelKommuneLookupAsync(
        string normalizedKommunekode,
        CancellationToken cancellationToken)
    {
        var all = await GetAllActiveAsync(cancellationToken).ConfigureAwait(false);
        var matches = new List<PostnummerDto>();

        foreach (var batch in Batch(all, Math.Max(1, _options.MaxParallelKommuneLookups)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var tasks = batch
                .Select(p => ResolveKommuneAsync(p, cancellationToken))
                .ToArray();

            var resolved = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var item in resolved)
            {
                if (item is null
                    || string.IsNullOrWhiteSpace(item.Kommunekode)
                    || !string.Equals(item.Kommunekode, normalizedKommunekode, StringComparison.Ordinal))
                {
                    continue;
                }

                matches.Add(ToBasic(item));
            }
        }

        return matches
            .OrderBy(p => p.Postnummer, StringComparer.Ordinal)
            .ToList();
    }

    private async Task<PostnummerMedKommuneDto?> ResolveKommuneAsync(
        PostnummerDto basic,
        CancellationToken cancellationToken)
    {
        if (PostnummerCache.TryGetKommuneByPostnr(basic.Postnummer, _options.CacheDuration, out var cached))
        {
            return cached;
        }

        var rest = await _restClient.ResolveKommuneAsync(
            basic.Postnummer,
            basic.Postdistrikt,
            cancellationToken).ConfigureAwait(false);

        if (rest is not null && !string.IsNullOrWhiteSpace(rest.Kommunekode))
        {
            PostnummerCache.SetKommuneByPostnr(basic.Postnummer, rest, _options.CacheDuration);
            return rest;
        }

        if (_options.EnableDawaEnrichment)
        {
            var dawa = await _dawaClient.GetByPostalCodeAsync(basic.Postnummer, cancellationToken)
                .ConfigureAwait(false);
            if (dawa is not null)
            {
                var enriched = dawa with
                {
                    Postdistrikt = string.IsNullOrWhiteSpace(dawa.Postdistrikt)
                        ? basic.Postdistrikt
                        : dawa.Postdistrikt
                };
                PostnummerCache.SetKommuneByPostnr(basic.Postnummer, enriched, _options.CacheDuration);
                return enriched;
            }
        }

        var result = rest ?? new PostnummerMedKommuneDto
        {
            Postnummer = basic.Postnummer,
            Postdistrikt = basic.Postdistrikt
        };

        PostnummerCache.SetKommuneByPostnr(basic.Postnummer, result, _options.CacheDuration);
        return result;
    }

    private async Task<IReadOnlyList<PostnummerMedKommuneDto>> ResolveAllWithKommuneAsync(
        CancellationToken cancellationToken)
    {
        var all = await GetAllActiveAsync(cancellationToken).ConfigureAwait(false);
        var results = new List<PostnummerMedKommuneDto>(all.Count);

        foreach (var batch in Batch(all, Math.Max(1, _options.MaxParallelKommuneLookups)))
        {
            var tasks = batch
                .Select(p => ResolveKommuneAsync(p, cancellationToken))
                .ToArray();

            var resolved = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var item in resolved)
            {
                if (item is not null)
                {
                    results.Add(item);
                }
            }
        }

        return results;
    }

    private async Task<Dictionary<string, KommuneCentroid>> BuildKommuneCentroidLookupAsync(
        CancellationToken cancellationToken)
    {
        var kommuner = await _kommuneService.GetAllAsync(cancellationToken).ConfigureAwait(false);
        var lookup = new Dictionary<string, KommuneCentroid>(StringComparer.Ordinal);

        foreach (var kommune in kommuner)
        {
            var kommunekode = kommune.Kommunekode;
            if (string.IsNullOrWhiteSpace(kommunekode)
                || kommune.RepræsentativPunktLatitude is not double latitude
                || kommune.RepræsentativPunktLongitude is not double longitude)
            {
                continue;
            }

            lookup[NormalizeKommunekode(kommunekode!)] = new KommuneCentroid(latitude, longitude);
        }

        return lookup;
    }

    private readonly record struct KommuneCentroid(double Latitude, double Longitude);

    private static PostnummerDto MapBasic(PostnummerGraphDto dto) =>
        new()
        {
            Postnummer = dto.Postnr?.Trim() ?? string.Empty,
            Postdistrikt = dto.Navn?.Trim() ?? string.Empty
        };

    private static PostnummerDto ToBasic(PostnummerMedKommuneDto dto) =>
        new()
        {
            Postnummer = dto.Postnummer,
            Postdistrikt = dto.Postdistrikt
        };

    private static List<string> NormalizePostalCodes(IEnumerable<string> postalCodes)
    {
        var result = new List<string>();

        foreach (var raw in postalCodes)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            foreach (var part in raw.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var normalized = NormalizePostalCode(part.Trim());
                if (normalized is not null && !result.Contains(normalized, StringComparer.Ordinal))
                {
                    result.Add(normalized);
                }
            }
        }

        return result;
    }

    private static string? NormalizePostalCode(string value)
    {
        var digits = new string(value.Where(char.IsDigit).ToArray());
        return digits.Length == 4 ? digits : null;
    }

    private static string NormalizeKommunekode(string kommunekode)
    {
        if (string.IsNullOrWhiteSpace(kommunekode))
        {
            throw new ArgumentException("Kommunekode må ikke være tom.", nameof(kommunekode));
        }

        var digits = new string(kommunekode.Where(char.IsDigit).ToArray());
        if (digits.Length == 0)
        {
            throw new ArgumentException("Kommunekode skal være numerisk.", nameof(kommunekode));
        }

        return digits.PadLeft(4, '0');
    }

    private static IEnumerable<IReadOnlyList<T>> Batch<T>(IReadOnlyList<T> source, int size)
    {
        for (var index = 0; index < source.Count; index += size)
        {
            var count = Math.Min(size, source.Count - index);
            var batch = new List<T>(count);
            for (var offset = 0; offset < count; offset++)
            {
                batch.Add(source[index + offset]);
            }

            yield return batch;
        }
    }

    private sealed class PostnummerGraphDto
    {
        [JsonPropertyName("postnr")]
        public string? Postnr { get; init; }

        [JsonPropertyName("navn")]
        public string? Navn { get; init; }

        [JsonPropertyName("status")]
        public string? Status { get; init; }
    }

    private sealed class PostnummerListVariables
    {
        public PostnummerListVariables(string virkningstid, string registreringstid, string? after)
        {
            Virkningstid = virkningstid;
            Registreringstid = registreringstid;
            After = after;
        }

        public string Virkningstid { get; }

        public string Registreringstid { get; }

        public string? After { get; }
    }

    private sealed class PostnummerByCodeVariables
    {
        public PostnummerByCodeVariables(string postnr, string virkningstid, string registreringstid)
        {
            Postnr = postnr;
            Virkningstid = virkningstid;
            Registreringstid = registreringstid;
        }

        public string Postnr { get; }

        public string Virkningstid { get; }

        public string Registreringstid { get; }
    }
}
