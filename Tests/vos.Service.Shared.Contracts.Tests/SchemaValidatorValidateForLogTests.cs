using FluentAssertions;
using Microsoft.Extensions.Logging;
using vos.Service.Shared.Contracts.Validation;
using Xunit;

namespace vos.Service.Shared.Contracts.Tests;

// Tests for the "log instead of throw" failure policy that
// SchemaValidator.ValidateForLog implements. Pairs with the existing
// SchemaValidator.ValidateOrThrow -- one explicit policy per method, so
// callers (MyceliumClientBase) can pick via #if DEBUG and both paths stay
// unit-testable regardless of the test assembly's build configuration.
public class SchemaValidatorValidateForLogTests
{
    private const string TokenResponseSchemaId = "https://villageos/contracts/token-response.schema.json";

    private static readonly SchemaRegistry Registry = new();
    private static readonly SchemaValidator Validator = new();

    [Fact]
    public void ValidateForLog_ValidJson_DoesNotLog_DoesNotThrow()
    {
        var logger = new RecordingLogger();
        var schema = Registry.Get(TokenResponseSchemaId);

        var act = () => Validator.ValidateForLog("{\"access_token\":\"abc.def.ghi\",\"token_type\":\"Bearer\"}", schema, TokenResponseSchemaId, logger);

        act.Should().NotThrow();
        logger.Entries.Should().BeEmpty("valid payloads must not emit log entries");
    }

    [Fact]
    public void ValidateForLog_InvalidJson_LogsSingleWarning_DoesNotThrow()
    {
        var logger = new RecordingLogger();
        var schema = Registry.Get(TokenResponseSchemaId);

        var act = () => Validator.ValidateForLog("{\"wrong\":\"shape\"}", schema, TokenResponseSchemaId, logger);

        act.Should().NotThrow("Release-build policy never blocks the caller");
        logger.Entries.Should().HaveCount(1, "one warning per call -- not one per error");
        var entry = logger.Entries[0];
        entry.Level.Should().Be(LogLevel.Warning);
        entry.Message.Should().Contain(TokenResponseSchemaId, "schemaId must be in the message");
    }

    [Fact]
    public void ValidateForLog_InvalidJson_LogMessageContainsFirstErrorPathCodeAndMessage()
    {
        var logger = new RecordingLogger();
        var schema = Registry.Get(TokenResponseSchemaId);

        // Token missing -> error code "Required" at path "#/token"
        Validator.ValidateForLog("{}", schema, TokenResponseSchemaId, logger);

        var entry = logger.Entries.Should().ContainSingle().Subject;
        entry.Message.Should().Contain("Required", "the normalized error code must surface in the warning");
        entry.Message.Should().Contain("token", "the failing path must surface in the warning");
    }

    [Fact]
    public void ValidateForLog_NullLogger_Throws()
    {
        var schema = Registry.Get(TokenResponseSchemaId);

        var act = () => Validator.ValidateForLog("{\"access_token\":\"x\",\"token_type\":\"Bearer\"}", schema, TokenResponseSchemaId, logger: null!);

        act.Should().Throw<ArgumentNullException>();
    }

    private sealed class RecordingLogger : ILogger
    {
        public readonly List<(LogLevel Level, string Message)> Entries = new();

        IDisposable? ILogger.BeginScope<TState>(TState state) => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
