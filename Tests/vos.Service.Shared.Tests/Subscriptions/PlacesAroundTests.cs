using FluentAssertions;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Shared.Tests.Subscriptions;

public class PlacesAroundTests
{
    [Fact]
    public void Places_come_nearest_first_and_each_once_even_where_they_lie_in_each_other()
    {
        var (site, town, valley, country) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var liesIn = new[] { (site, town), (site, valley), (town, country), (valley, country), (country, town) }.ToLookup(pair => pair.Item1, pair => pair.Item2);

        var rings = PlacesAround.NearestFirst(site, place => liesIn[place]).ToList();

        rings.Should().HaveCount(2);
        rings[0].Should().Equal(town, valley);
        rings[1].Should().Equal(country);
    }

    [Fact]
    public void A_site_whose_place_is_not_known_lies_in_none() => PlacesAround.NearestFirst(Guid.NewGuid(), _ => []).Should().BeEmpty();
}
