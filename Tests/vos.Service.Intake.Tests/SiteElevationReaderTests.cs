using System.Text.Json;
using FluentAssertions;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared.Subscriptions;
using Xunit;

namespace vos.Service.Intake.Tests;

public class SiteElevationReaderTests
{
    private static readonly Guid SiteId = Guid.NewGuid();
    private static readonly Guid ParcelId = Guid.NewGuid();
    private static readonly Guid StudyId = Guid.NewGuid();
    private static readonly Guid SiteArchetypeId = Guid.NewGuid();
    private static readonly Guid ParcelArchetypeId = Guid.NewGuid();

    private static readonly IReadOnlyList<BoundaryPoint> Border =
    [
        new() { Latitude = 25.00, Longitude = 55.40 }, new() { Latitude = 25.00, Longitude = 55.44 },
        new() { Latitude = 25.04, Longitude = 55.44 }, new() { Latitude = 25.04, Longitude = 55.40 },
    ];

    private static readonly IReadOnlyList<BoundaryPoint> MovedBorder =
        [.. Border.Select(corner => new BoundaryPoint { Latitude = corner.Latitude + 0.01, Longitude = corner.Longitude })];

    private static SnapshotProperty Value(object value) => new(JsonSerializer.SerializeToElement(value), null, null);

    // How the platform holds a value written for a name the Thing's archetype declares: in an override set under
    // that archetype, not among the Thing's own properties.
    private static SnapshotThing Stating(Guid id, Guid archetypeId, Dictionary<string, SnapshotProperty> values) =>
        new(id, null, false, [], new Dictionary<string, InheritedPropertySet>
        {
            [archetypeId.ToString()] = new(null, values, null),
        }, [], null);

    private static SnapshotDocument Holding(params SnapshotThing[] things) => new(0, [.. things], []);

    private static SnapshotThing ParcelWith(IReadOnlyList<BoundaryPoint> border) =>
        Stating(ParcelId, ParcelArchetypeId, new() { ["boundary"] = Value(BoundaryGeometry.ToGeoJson(border)) });

    private static SnapshotThing SiteWith(params string[] figures) =>
        Stating(SiteId, SiteArchetypeId, figures.ToDictionary(figure => figure, _ => Value(30.0)));

    [Fact]
    public void A_site_holding_every_figure_for_the_posted_border_is_not_looked_up_again()
    {
        var held = SiteElevationReader.Read(
            Holding(ParcelWith(Border), SiteWith("elevationMetres", "elevationMinimumMetres", "elevationMaximumMetres")),
            SiteId, ParcelId, StudyId);

        held.NeedsLookupFor(Border).Should().BeFalse();
        held.BorderMovedFrom(Border).Should().BeFalse();
    }

    [Fact]
    public void A_moved_border_is_looked_up_again()
    {
        var held = SiteElevationReader.Read(
            Holding(ParcelWith(Border), SiteWith("elevationMetres", "elevationMinimumMetres", "elevationMaximumMetres")),
            SiteId, ParcelId, StudyId);

        held.NeedsLookupFor(MovedBorder).Should().BeTrue();
        held.BorderMovedFrom(MovedBorder).Should().BeTrue();
    }

    [Theory]
    [InlineData("elevationMinimumMetres", "elevationMaximumMetres")]
    [InlineData("elevationMetres", "elevationMaximumMetres")]
    public void A_site_missing_any_figure_is_looked_up_again(params string[] stated)
    {
        var held = SiteElevationReader.Read(Holding(ParcelWith(Border), SiteWith(stated)), SiteId, ParcelId, StudyId);

        held.NeedsLookupFor(Border).Should().BeTrue();
        held.FiguresStated.Should().Equal(stated);
    }

    [Fact]
    public void An_answer_gives_its_centre_and_its_range_only_where_it_holds_them()
    {
        SiteElevationReader.FiguresIn(new AnsweredElevation(100, 84, 112, null))
            .Should().Equal("elevationMetres", "elevationMinimumMetres", "elevationMaximumMetres");
        SiteElevationReader.FiguresIn(new AnsweredElevation(100, null, 112, null)).Should().Equal("elevationMetres");
        SiteElevationReader.FiguresIn(new AnsweredElevation(null, 84, 112, null))
            .Should().Equal("elevationMinimumMetres", "elevationMaximumMetres");
        SiteElevationReader.FiguresIn(null).Should().BeEmpty();
    }

    [Fact]
    public void A_first_submission_is_looked_up()
    {
        var held = SiteElevationReader.Read(Holding(), SiteId, ParcelId, StudyId);

        held.Boundary.Should().BeNull();
        held.FiguresStated.Should().BeEmpty();
        held.NeedsLookupFor(Border).Should().BeTrue();
        held.StampsStated.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SiteElevationReader.GroundWorkedOutStamp)]
    [InlineData(SiteElevationReader.ClimateWorkedOutStamp)]
    public void A_study_is_read_with_the_stamps_it_states(string stamp)
    {
        var study = Stating(StudyId, Guid.NewGuid(), new() { [stamp] = Value("2031-06-01T09:30:00Z") });

        SiteElevationReader.Read(Holding(ParcelWith(Border), SiteWith(), study), SiteId, ParcelId, StudyId).StampsStated.Should().Equal(stamp);
        SiteElevationReader.Read(Holding(ParcelWith(Border), SiteWith()), SiteId, ParcelId, StudyId).StampsStated.Should().BeEmpty();
    }

    // The archetype declares the figures too, and a reader resolving up the `is` chain would find a declaration
    // there for a site that has stated nothing.
    [Fact]
    public void A_figure_the_site_has_not_stated_is_not_read_from_its_archetype()
    {
        var archetype = new SnapshotThing(SiteArchetypeId, "Site", true,
            new() { ["elevationMinimumMetres"] = Value(1.0), ["elevationMaximumMetres"] = Value(2.0) }, null, [], null);

        var held = SiteElevationReader.Read(Holding(archetype, ParcelWith(Border), SiteWith()), SiteId, ParcelId, StudyId);

        held.FiguresStated.Should().BeEmpty();
    }

    [Theory]
    [InlineData(84.0, null)]
    [InlineData(null, 112.0)]
    public void An_answer_holding_one_end_of_the_range_is_no_range(double? lowest, double? highest)
    {
        new AnsweredElevation(100, lowest, highest, null).Range.Should().BeNull();
    }

    [Fact]
    public void The_read_asks_for_the_site_parcel_and_study_alone()
    {
        var selector = SiteElevationReader.Selector(SiteId, ParcelId, StudyId);

        selector.Ids.Should().Equal(SiteId, ParcelId, StudyId);
        selector.IncludeIsAncestors.Should().BeFalse();
        selector.IncludeRelationships.Should().BeFalse();
    }
}
