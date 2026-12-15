using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TheNerdCollective.Integrations.Dar.Models;

namespace TheNerdCollective.Integrations.Dar.Mapping;

/// <summary>Filtrering af aktive postnumre til by/postdistrikts-autocomplete.</summary>
public static class PostnummerCitySearch
{
  private static readonly StringComparer NameComparer =
    StringComparer.Create(CultureInfo.GetCultureInfo("da-DK"), true);

  public static IReadOnlyList<PostnummerDto> FilterAndRank(
    IEnumerable<PostnummerDto> source,
    string query,
    int limit)
  {
    if (source is null)
    {
      throw new ArgumentNullException(nameof(source));
    }

    var q = query?.Trim() ?? string.Empty;
    if (q.Length < 2 || limit <= 0)
    {
      return Array.Empty<PostnummerDto>();
    }

    var qLower = q.ToLower(CultureInfo.GetCultureInfo("da-DK"));

    return source
      .Where(p => Matches(p, qLower))
      .OrderBy(p => RankKey(p, qLower))
      .ThenBy(p => p.Postdistrikt, NameComparer)
      .ThenBy(p => p.Postnummer, StringComparer.Ordinal)
      .Take(limit)
      .ToList();
  }

  internal static bool Matches(PostnummerDto postnummer, string queryLower)
  {
    if (string.IsNullOrWhiteSpace(queryLower))
    {
      return false;
    }

    var name = postnummer.Postdistrikt ?? string.Empty;
    if (name.IndexOf(queryLower, StringComparison.OrdinalIgnoreCase) >= 0)
    {
      return true;
    }

    return postnummer.Postnummer.StartsWith(queryLower, StringComparison.Ordinal);
  }

  private static int RankKey(PostnummerDto postnummer, string queryLower)
  {
    var name = (postnummer.Postdistrikt ?? string.Empty).ToLower(CultureInfo.GetCultureInfo("da-DK"));
    if (name.StartsWith(queryLower, StringComparison.Ordinal))
    {
      return 0;
    }

    if (postnummer.Postnummer.StartsWith(queryLower, StringComparison.Ordinal))
    {
      return 1;
    }

    return 2;
  }
}