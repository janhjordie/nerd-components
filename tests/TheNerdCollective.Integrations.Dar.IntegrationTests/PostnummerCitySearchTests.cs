using TheNerdCollective.Integrations.Dar.Mapping;
using TheNerdCollective.Integrations.Dar.Models;
using Xunit;

namespace TheNerdCollective.Integrations.Dar.IntegrationTests;

public sealed class PostnummerCitySearchTests
{
  [Fact]
  public void FilterAndRank_finds_by_postdistrikt_prefix()
  {
    var source = new[]
    {
      new PostnummerDto { Postnummer = "4180", Postdistrikt = "Sorø" },
      new PostnummerDto { Postnummer = "2000", Postdistrikt = "Frederiksberg" },
    };

    var results = PostnummerCitySearch.FilterAndRank(source, "sor", 10);

    Assert.Single(results);
    Assert.Equal("4180", results[0].Postnummer);
  }

  [Fact]
  public void FilterAndRank_returns_empty_for_short_query()
  {
    var source = new[] { new PostnummerDto { Postnummer = "4180", Postdistrikt = "Sorø" } };
    Assert.Empty(PostnummerCitySearch.FilterAndRank(source, "s", 10));
  }
}