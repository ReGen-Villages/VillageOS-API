using FluentAssertions;
using vos.Hypha.Https;
using Xunit;

namespace vos.Hypha.Tests.Https;

public class ConnectionsThatDrawViewsTests
{
    [Fact]
    public void A_connection_that_declared_nothing_draws_no_views() =>
        new ConnectionsThatDrawViews(most: 2).Draws("a").Should().BeFalse();

    [Fact]
    public void Remembering_one_more_than_the_most_forgets_the_least_recently_used()
    {
        var connections = new ConnectionsThatDrawViews(most: 2);
        connections.Remember("a", drawsViews: true);
        connections.Remember("b", drawsViews: true);
        connections.Draws("a").Should().BeTrue();

        connections.Remember("c", drawsViews: true);

        connections.Draws("a").Should().BeTrue();
        connections.Draws("b").Should().BeFalse();
        connections.Draws("c").Should().BeTrue();
    }

    [Fact]
    public void Remembering_a_connection_again_forgets_no_other()
    {
        var connections = new ConnectionsThatDrawViews(most: 2);
        connections.Remember("a", drawsViews: true);
        connections.Remember("b", drawsViews: false);

        connections.Remember("b", drawsViews: true);

        connections.Draws("a").Should().BeTrue();
        connections.Draws("b").Should().BeTrue();
    }

    [Fact]
    public void Connections_remembered_at_the_same_time_are_each_answered_as_they_declared()
    {
        var connections = new ConnectionsThatDrawViews(most: 1000);

        Parallel.For(0, 1000, number => connections.Remember($"{number}", drawsViews: number % 2 == 0));

        Enumerable.Range(0, 1000).Should().OnlyContain(number => connections.Draws($"{number}") == (number % 2 == 0));
    }
}
