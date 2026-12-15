namespace TheNerdCollective.Integrations.Dar.Models;

/// <summary>Postdistrikt/by til fri-tekst søgning (nearest city) med kommune og postdistrikts-koordinater til kort-pin.</summary>
public sealed record CityAutocompleteDto
{
  public string PostalCode { get; init; } = string.Empty;

  public string CityName { get; init; } = string.Empty;

  public string? MunicipalityCode { get; init; }

  public string? MunicipalityName { get; init; }

  public double? Latitude { get; init; }

  public double? Longitude { get; init; }
}