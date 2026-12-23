using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class IntakeReadsWhatChangedOnAStudyTests(TheEngine engine) : IClassFixture<TheEngine>
{
    [FactAgainstTheEngine]
    public async Task A_value_and_a_choice_written_together_are_answered_at_one_instant_and_what_the_study_was_made_with_is_not()
    {
        var run = Guid.NewGuid().ToString("N")[..8];
        var hasStreetLayout = await engine.DeclareAsync($"hasStreetLayout {run}");
        var grid = await engine.DeclareAsync($"GridLayout {run}");
        var radial = await engine.DeclareAsync($"RadialLayout {run}");
        var (study, name) = (Guid.NewGuid(), $"Willow Bend Site Study {run}");
        FragmentThing With(double people) => new(study, name, new Dictionary<string, TypedValue>
        {
            ["people"] = new() { TypeInfo = VosTypeNames.Double, Value = people },
        });
        FragmentRelationship Choosing(Guid layout) => new($"{name} layout", study, hasStreetLayout, layout);
        var mycelium = new IntakeMyceliumClient(
            engine.ClientFactory, NullLogger<IntakeMyceliumClient>.Instance, TheEngine.Url, new LaunchToken(engine.AdminToken),
            TimeSpan.FromSeconds(35));

        await mycelium.ApplyFragmentAsync(new ModelFragment("submission", [With(500)], [Choosing(grid)]), CancellationToken.None);
        await mycelium.ApplyFragmentAsync(
            new ModelFragment("first change", [With(800)], [Choosing(radial)]) { Retractions = [Choosing(grid)] }, CancellationToken.None);
        await mycelium.ApplyFragmentAsync(
            new ModelFragment("second change", [With(900)], [Choosing(grid)]) { Retractions = [Choosing(radial)] }, CancellationToken.None);
        await mycelium.RetractPropertyAsync(study, "people", CancellationToken.None);

        var answered = await mycelium.ReadChangesAsync([study], ["people"], [hasStreetLayout], CancellationToken.None);

        var steps = answered.Changes.GroupBy(change => change.At).ToList();
        steps.Select(step => step.Count()).Should().Equal(3, 3, 1);
        answered.Changes.Where(change => change.Property is not null)
            .Select(change => (change.Before?.GetDouble(), change.After?.GetDouble()))
            .Should().Equal((500, 800), (800, 900), (900, null));
        steps[0].Select(change => change.Relationship).OfType<RelationshipChanged>()
            .Select(relationship => (relationship.TargetId, relationship.Withdrawn))
            .Should().Equal((grid, true), (radial, false));
    }
}
