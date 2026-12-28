using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Shared.Hosting;
using vos.Service.Shared.Subscriptions;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Shared.Tests.Hosting;

// A token lasts a day and a service runs for longer, so each model's token is swapped before it runs out.
public class ModelTokenRenewalTests
{
    private const string MyceliumUrl = "http://localhost:7243";
    private static readonly Guid Model = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid HandedOverModel = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset LaunchTokenExpiry = new(2026, 11, 8, 19, 5, 54, TimeSpan.Zero);

    private sealed class RecordingExchange : IServiceTokenExchange
    {
        private readonly Func<ModelScopedBearer, ServiceTokenExchangeAnswer> _answer;
        public RecordingExchange(Func<ModelScopedBearer, ServiceTokenExchangeAnswer> answer) => _answer = answer;

        public List<string> PresentedBearers { get; } = new();

        public Task<ServiceTokenExchangeAnswer> ExchangeAsync(string bearer, CancellationToken cancellationToken = default)
        {
            lock (PresentedBearers) PresentedBearers.Add(bearer);
            return Task.FromResult(_answer(ModelScopedBearer.Read(bearer)!));
        }
    }

    private static ModelScopedBearer Issued(Guid model, DateTimeOffset expiresAt) =>
        ModelScopedBearer.Read(TestTokens.For(model, expiresAt))!;

    private static ServiceTokenExchangeAnswer RenewedForADay(ModelScopedBearer presented) =>
        ServiceTokenExchangeAnswer.IssuedAs(Issued(presented.ModelId, presented.ExpiresAt.AddHours(22)));

    private static ModelTokenRenewal Renewal(ModelTokens tokens, IServiceTokenExchange exchange, TimeSpan? checkInterval = null) =>
        new(tokens, exchange, NullLogger.Instance, checkInterval ?? TimeSpan.FromMinutes(15));

    private sealed class RecordingLogger : ILogger
    {
        public List<(LogLevel Level, string Message)> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add((logLevel, formatter(state, exception)));
        }
    }

    // The broker mints this for a key: five minutes long, and refused by the exchange.
    private static string ApiKeyToken(DateTimeOffset expiresAt) => TestTokens.Jwt(new Dictionary<string, object>
    {
        ["vos:model_id"] = Model.ToString(),
        ["vos:token_type"] = "api_key",
        ["exp"] = expiresAt.ToUnixTimeSeconds(),
    });

    private static (ModelTokenRenewal Renewal, ModelTokens Tokens, RecordingExchange Exchange, RecordingLogger Logger) Started(string launched)
    {
        var tokens = new ModelTokens(new LaunchToken(launched));
        var exchange = new RecordingExchange(RenewedForADay);
        var logger = new RecordingLogger();
        return (new ModelTokenRenewal(tokens, exchange, logger, TimeSpan.FromMilliseconds(10)), tokens, exchange, logger);
    }

    [Fact]
    public async Task A_token_minted_for_an_API_key_is_never_offered_for_a_swap_and_its_lapse_is_never_called_a_refusal()
    {
        var (renewal, _, exchange, logger) = Started(ApiKeyToken(DateTimeOffset.UtcNow.AddSeconds(-1)));

        await renewal.StartAsync(CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => logger.Lines.Count > 0, "the renewal says once that it cannot swap the launch token");
        }
        finally
        {
            await renewal.StopAsync(CancellationToken.None);
        }

        exchange.PresentedBearers.Should().BeEmpty();
        logger.Lines.Should().ContainSingle()
            .Which.Should().Be((LogLevel.Information,
                "The token this service was launched with is not a service token, so the broker cannot swap it and it is not renewed"));
    }

    [Fact]
    public async Task A_service_launched_with_a_token_minted_for_an_API_key_still_renews_a_token_handed_over_later()
    {
        var (renewal, tokens, _, _) = Started(ApiKeyToken(DateTimeOffset.UtcNow.AddMinutes(5)));
        var handedOver = Issued(HandedOverModel, DateTimeOffset.UtcNow.AddHours(1));
        tokens.Hold(handedOver);

        await renewal.StartAsync(CancellationToken.None);
        try
        {
            await Settle.UntilAsync(
                () => tokens.For(HandedOverModel) != handedOver.Token, "the renewal replaces the handed-over token by itself");
        }
        finally
        {
            await renewal.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task A_service_token_is_swapped_without_a_warning()
    {
        var (renewal, _, exchange, logger) = Started(TestTokens.For(Model, DateTimeOffset.UtcNow.AddMinutes(30)));

        await renewal.StartAsync(CancellationToken.None);
        try
        {
            await Settle.UntilAsync(() => exchange.PresentedBearers.Count > 0, "the renewal offers a service token for a swap");
        }
        finally
        {
            await renewal.StopAsync(CancellationToken.None);
        }

        logger.Lines.Should().NotContain(line => line.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_launch_token_with_two_hours_or_less_left_is_swapped_and_the_new_one_becomes_current()
    {
        var launched = TestTokens.For(Model, LaunchTokenExpiry);
        var replacement = Issued(Model, LaunchTokenExpiry.AddHours(22));
        var exchange = new RecordingExchange(_ => ServiceTokenExchangeAnswer.IssuedAs(replacement));
        var launchToken = new LaunchToken(launched);
        var tokens = new ModelTokens(launchToken);

        await Renewal(tokens, exchange).RenewDueAsync(LaunchTokenExpiry.AddHours(-2));

        exchange.PresentedBearers.Should().Equal(launched);
        launchToken.Current.Should().Be(replacement.Token);
        tokens.For(Model).Should().Be(replacement.Token);
    }

    [Fact]
    public async Task A_launch_token_with_more_than_two_hours_left_is_kept()
    {
        var launched = TestTokens.For(Model, LaunchTokenExpiry);
        var exchange = new RecordingExchange(RenewedForADay);
        var launchToken = new LaunchToken(launched);

        await Renewal(new ModelTokens(launchToken), exchange).RenewDueAsync(LaunchTokenExpiry.AddHours(-3));

        exchange.PresentedBearers.Should().BeEmpty();
        launchToken.Current.Should().Be(launched);
    }

    [Fact]
    public async Task Each_held_token_is_renewed_and_stays_its_models()
    {
        var launched = TestTokens.For(Model, LaunchTokenExpiry);
        var handedOver = Issued(HandedOverModel, LaunchTokenExpiry);
        var exchange = new RecordingExchange(RenewedForADay);
        var tokens = new ModelTokens(new LaunchToken(launched));
        tokens.Hold(handedOver);

        await Renewal(tokens, exchange).RenewDueAsync(LaunchTokenExpiry.AddHours(-1));

        exchange.PresentedBearers.Should().BeEquivalentTo(launched, handedOver.Token);
        ModelScopedBearer.Read(tokens.For(Model))!.ExpiresAt.Should().Be(LaunchTokenExpiry.AddHours(22));
        ModelScopedBearer.Read(tokens.For(HandedOverModel))!.ExpiresAt.Should().Be(LaunchTokenExpiry.AddHours(22));
        ModelScopedBearer.Read(tokens.For(HandedOverModel))!.ModelId.Should().Be(HandedOverModel);
    }

    [Fact]
    public async Task A_refused_renewal_drops_that_model_and_no_other()
    {
        var launched = TestTokens.For(Model, LaunchTokenExpiry);
        var handedOver = Issued(HandedOverModel, LaunchTokenExpiry);
        var exchange = new RecordingExchange(presented =>
            presented.ModelId == Model ? ServiceTokenExchangeAnswer.RefusedByTheBroker : RenewedForADay(presented));
        var tokens = new ModelTokens(new LaunchToken(launched));
        tokens.Hold(handedOver);
        var renewal = Renewal(tokens, exchange);

        await renewal.RenewDueAsync(LaunchTokenExpiry.AddHours(-1));
        await renewal.RenewDueAsync(LaunchTokenExpiry.AddMinutes(-45));

        tokens.For(Model).Should().BeNull();
        tokens.HasDropped(Model).Should().BeTrue();
        exchange.PresentedBearers.Should().ContainSingle(bearer => bearer == launched, "a refused token is never offered again");
        tokens.HasDropped(HandedOverModel).Should().BeFalse();
        ModelScopedBearer.Read(tokens.For(HandedOverModel))!.ExpiresAt.Should().Be(LaunchTokenExpiry.AddHours(22));
    }

    [Fact]
    public async Task A_renewal_the_broker_did_not_answer_keeps_the_model_and_the_next_check_asks_again()
    {
        var launched = TestTokens.For(Model, LaunchTokenExpiry);
        var exchange = new RecordingExchange(_ => ServiceTokenExchangeAnswer.NotAnswered);
        var launchToken = new LaunchToken(launched);
        var tokens = new ModelTokens(launchToken);
        var renewal = Renewal(tokens, exchange);

        await renewal.RenewDueAsync(LaunchTokenExpiry.AddHours(-1));
        await renewal.RenewDueAsync(LaunchTokenExpiry.AddMinutes(-45));

        exchange.PresentedBearers.Should().Equal(launched, launched);
        launchToken.Current.Should().Be(launched);
        tokens.For(Model).Should().Be(launched);
        tokens.HasDropped(Model).Should().BeFalse();
    }

    [Fact]
    public async Task A_token_that_runs_out_unrenewed_drops_that_model_and_no_other()
    {
        var handedOver = Issued(HandedOverModel, LaunchTokenExpiry.AddHours(12));
        var exchange = new RecordingExchange(RenewedForADay);
        var tokens = new ModelTokens(new LaunchToken(TestTokens.For(Model, LaunchTokenExpiry)));
        tokens.Hold(handedOver);

        await Renewal(tokens, exchange).RenewDueAsync(LaunchTokenExpiry.AddSeconds(1));

        exchange.PresentedBearers.Should().BeEmpty("the broker refuses an expired token");
        tokens.For(Model).Should().BeNull();
        tokens.HasDropped(Model).Should().BeTrue();
        tokens.For(HandedOverModel).Should().Be(handedOver.Token);
    }

    [Fact]
    public async Task Once_started_the_renewal_swaps_a_token_that_falls_due_without_being_asked()
    {
        var launched = TestTokens.For(Model, DateTimeOffset.UtcNow.AddHours(1));
        var replacement = Issued(Model, DateTimeOffset.UtcNow.AddHours(24));
        var exchange = new RecordingExchange(_ => ServiceTokenExchangeAnswer.IssuedAs(replacement));
        var launchToken = new LaunchToken(launched);
        var renewal = Renewal(new ModelTokens(launchToken), exchange, checkInterval: TimeSpan.FromMilliseconds(10));

        await renewal.StartAsync(CancellationToken.None);
        try
        {
            await Settle.UntilAsync(
                () => launchToken.Current == replacement.Token, "the renewal replaces the launch token by itself");
        }
        finally
        {
            await renewal.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void A_service_launched_with_a_token_holds_it_as_its_models_and_runs_its_renewal()
    {
        var services = new ServiceCollection().AddLogging().AddHttpClient();
        var launched = TestTokens.For(Model);

        var launchToken = services.AddLaunchToken(launched, MyceliumUrl);

        launchToken!.Current.Should().Be(launched);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ModelTokens>().For(Model).Should().Be(launched);
        provider.GetServices<IHostedService>().Should().ContainSingle().Which.Should().BeOfType<ModelTokenRenewal>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_service_launched_without_a_token_holds_none_and_runs_no_renewal(string? token)
    {
        var services = new ServiceCollection().AddLogging().AddHttpClient();

        var launchToken = services.AddLaunchToken(token, MyceliumUrl);

        launchToken.Should().BeNull();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<ModelTokens>().Held.Should().BeEmpty();
        provider.GetServices<IHostedService>().Should().BeEmpty();
    }
}
