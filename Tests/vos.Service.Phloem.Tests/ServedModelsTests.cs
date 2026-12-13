using FluentAssertions;
using vos.Service.Phloem.Services;
using vos.Service.Shared;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Phloem.Tests;

public class ServedModelsTests
{
    private static readonly Guid LaunchModel = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid HandedOverModel = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly ModelScopedBearer Launched = ModelScopedBearer.Read(TestTokens.For(LaunchModel))!;
    private static readonly ModelScopedBearer HandedOver = ModelScopedBearer.Read(TestTokens.For(HandedOverModel))!;

    private static (ServedModels Served, ModelTokens Tokens) Serving()
    {
        var tokens = new ModelTokens(new LaunchToken(Launched.Token));
        tokens.Hold(HandedOver);
        return (new ServedModels(tokens, LaunchModel), tokens);
    }

    private static async Task<List<string?>> TokensTheWorkRanUnder(ServedModels served)
    {
        var ranUnder = new List<string?>();
        await served.ForEachAsync(() =>
        {
            ranUnder.Add(MyceliumModelToken.Current);
            return Task.CompletedTask;
        });
        return ranUnder;
    }

    [Fact]
    public async Task Background_work_runs_once_for_the_launch_model_and_once_under_each_handed_over_token()
    {
        var (served, _) = Serving();

        (await TokensTheWorkRanUnder(served)).Should().Equal(null, HandedOver.Token);
    }

    [Fact]
    public async Task The_launch_model_whose_token_was_dropped_has_no_more_background_work_and_a_handed_over_model_keeps_its()
    {
        var (served, tokens) = Serving();

        tokens.Drop(Launched);

        (await TokensTheWorkRanUnder(served)).Should().Equal(HandedOver.Token);
    }

    [Fact]
    public async Task A_handed_over_model_whose_token_was_dropped_has_no_more_background_work_and_the_launch_model_keeps_its()
    {
        var (served, tokens) = Serving();

        tokens.Drop(HandedOver);

        (await TokensTheWorkRanUnder(served)).Should().Equal(new string?[] { null });
    }

    [Fact]
    public void A_dropped_models_state_is_gone_and_the_model_handed_over_again_starts_afresh()
    {
        var (served, tokens) = Serving();
        var before = served.HandedOver(HandedOverModel);

        tokens.Drop(HandedOver);
        served.All.Should().NotContain(before);

        tokens.Hold(HandedOver);
        WorkInHandUnder(served, HandedOver.Token).Should().NotBeSameAs(before);
    }

    [Fact]
    public void Work_still_in_hand_under_a_dropped_token_does_not_bring_back_that_models_state()
    {
        var (served, tokens) = Serving();
        served.HandedOver(HandedOverModel);

        tokens.Drop(HandedOver);
        WorkInHandUnder(served, HandedOver.Token);

        served.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Background_work_that_fails_for_several_models_reports_each_failure()
    {
        var (served, _) = Serving();

        var running = () => served.ForEachAsync(() => throw new InvalidOperationException(MyceliumModelToken.Current ?? "launch"));

        (await running.Should().ThrowAsync<AggregateException>()).Which.InnerExceptions.Select(failure => failure.Message)
            .Should().Equal("launch", HandedOver.Token);
    }

    [Fact]
    public async Task A_model_a_launch_token_that_is_not_a_service_token_is_scoped_to_is_served_under_the_token_handed_over_for_it()
    {
        var launchToken = new LaunchToken(TestTokens.Jwt(new Dictionary<string, object>
        {
            ["vos:model_id"] = LaunchModel.ToString(),
            ["vos:token_type"] = "api_key",
            ["exp"] = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),
        }));
        var tokens = new ModelTokens(launchToken);
        var served = new ServedModels(tokens, ServedModels.LaunchModelOf(launchToken));

        tokens.Hold(Launched);

        (await TokensTheWorkRanUnder(served)).Should().Equal(null, Launched.Token);
    }

    [Fact]
    public void The_launch_model_is_the_model_its_launch_token_is_scoped_to()
    {
        ServedModels.LaunchModelOf(new LaunchToken(Launched.Token)).Should().Be(LaunchModel);
    }

    [Fact]
    public void A_service_launched_without_a_token_or_with_one_scoped_to_no_model_serves_no_launch_model()
    {
        ServedModels.LaunchModelOf(null).Should().Be(Guid.Empty);
        ServedModels.LaunchModelOf(new LaunchToken("service-token")).Should().Be(Guid.Empty);
    }

    private static ServedModel WorkInHandUnder(ServedModels served, string token)
    {
        ServedModel? inHand = null;
        MyceliumModelToken.ActingForAsync(token, () =>
        {
            inHand = served.OfTheWorkInHand();
            return Task.CompletedTask;
        }).GetAwaiter().GetResult();
        return inHand!;
    }
}
