using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests;

public class ModelTokensTests
{
    private static readonly Guid Model = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static ModelScopedBearer Issued(DateTimeOffset expiresAt) =>
        ModelScopedBearer.Read(TestTokens.For(Model, expiresAt))!;

    [Fact]
    public void A_service_token_the_service_was_launched_with_is_held_as_its_models()
    {
        var launched = TestTokens.For(Model);

        new ModelTokens(new LaunchToken(launched)).For(Model).Should().Be(launched);
    }

    public static TheoryData<string> TokensTheBrokerWouldNotRenew => new()
    {
        "not-a-token",
        TestTokens.Jwt(new { exp = DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds() }),
        TestTokens.Jwt(new Dictionary<string, object>
        {
            ["vos:model_id"] = Model.ToString(),
            ["vos:token_type"] = "api_key",
            ["exp"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
        }),
    };

    [Theory]
    [MemberData(nameof(TokensTheBrokerWouldNotRenew))]
    public void A_launch_token_the_broker_would_not_renew_is_not_held(string launched)
    {
        var tokens = new ModelTokens(new LaunchToken(launched));

        tokens.Held.Should().BeEmpty();
        tokens.HasDropped(Model).Should().BeFalse();
    }

    [Fact]
    public void The_launch_model_is_the_model_its_launch_token_is_scoped_to()
    {
        ModelTokens.LaunchModelOf(new LaunchToken(TestTokens.For(Model))).Should().Be(Model);
    }

    [Fact]
    public void A_service_launched_without_a_token_or_with_one_scoped_to_no_model_serves_no_launch_model()
    {
        ModelTokens.LaunchModelOf(null).Should().Be(Guid.Empty);
        ModelTokens.LaunchModelOf(new LaunchToken("service-token")).Should().Be(Guid.Empty);
    }

    [Fact]
    public void A_hand_over_for_the_launch_model_replaces_the_launch_token()
    {
        var launchToken = new LaunchToken(TestTokens.For(Model, DateTimeOffset.UtcNow.AddHours(1)));
        var tokens = new ModelTokens(launchToken);
        var handedOver = Issued(DateTimeOffset.UtcNow.AddHours(24));

        tokens.Hold(handedOver);

        launchToken.Current.Should().Be(handedOver.Token);
        tokens.For(Model).Should().Be(handedOver.Token);
    }

    [Fact]
    public void Dropping_a_token_a_hand_over_has_already_replaced_keeps_the_model_under_the_new_one()
    {
        var tokens = new ModelTokens();
        var presented = Issued(DateTimeOffset.UtcNow.AddHours(1));
        var handedOverAgain = Issued(DateTimeOffset.UtcNow.AddHours(24));
        tokens.Hold(presented);
        tokens.Hold(handedOverAgain);

        tokens.Drop(presented).Should().BeFalse();

        tokens.For(Model).Should().Be(handedOverAgain.Token);
        tokens.HasDropped(Model).Should().BeFalse();
    }

    [Fact]
    public void A_renewal_of_a_token_a_hand_over_has_already_replaced_keeps_the_model_under_the_hand_overs_token()
    {
        var launchToken = new LaunchToken(TestTokens.For(Model, DateTimeOffset.UtcNow.AddHours(1)));
        var tokens = new ModelTokens(launchToken);
        var presented = ModelScopedBearer.Read(launchToken.Current)!;
        var handedOverAgain = Issued(DateTimeOffset.UtcNow.AddHours(24));
        tokens.Hold(handedOverAgain);

        tokens.Replace(presented, Issued(DateTimeOffset.UtcNow.AddHours(12))).Should().BeFalse();

        tokens.For(Model).Should().Be(handedOverAgain.Token);
        launchToken.Current.Should().Be(handedOverAgain.Token);
    }

    [Fact]
    public void A_dropped_model_handed_over_again_is_held_and_no_longer_dropped()
    {
        var tokens = new ModelTokens();
        var dropped = Issued(DateTimeOffset.UtcNow.AddHours(1));
        var handedOverAgain = Issued(DateTimeOffset.UtcNow.AddHours(24));
        tokens.Hold(dropped);
        tokens.Drop(dropped);

        tokens.Hold(handedOverAgain);

        tokens.For(Model).Should().Be(handedOverAgain.Token);
        tokens.HasDropped(Model).Should().BeFalse();
    }

    [Fact]
    public void A_model_is_announced_as_held_when_first_handed_over_and_again_after_a_drop_but_not_when_its_token_is_replaced()
    {
        var tokens = new ModelTokens();
        var announced = new List<ModelScopedBearer>();
        tokens.ModelHeld += announced.Add;
        var first = Issued(DateTimeOffset.UtcNow.AddHours(1));
        var replacement = Issued(DateTimeOffset.UtcNow.AddHours(2));
        var afterTheDrop = Issued(DateTimeOffset.UtcNow.AddHours(3));

        tokens.Hold(first);
        tokens.Hold(replacement);
        tokens.Drop(replacement);
        tokens.Hold(afterTheDrop);

        announced.Should().Equal(first, afterTheDrop);
    }

    [Fact]
    public void A_model_is_announced_as_dropped_when_its_held_token_is_dropped_but_not_when_a_newer_token_was_held_meanwhile()
    {
        var tokens = new ModelTokens();
        var announced = new List<Guid>();
        tokens.ModelDropped += announced.Add;
        var first = Issued(DateTimeOffset.UtcNow.AddHours(1));
        var replacement = Issued(DateTimeOffset.UtcNow.AddHours(2));

        tokens.Hold(first);
        tokens.Hold(replacement);
        tokens.Drop(first);
        tokens.Drop(replacement);

        announced.Should().Equal(Model);
    }
}
