using System.Text.Json;

namespace vos.Hypha.Tools.Intake;

public sealed record IntakeAnswer(int Status, JsonElement Body, TimeSpan? RetryAfter);

public sealed class IntakeClient(string intakeUrl, HttpMessageHandler? transport = null, TimeProvider? time = null)
{
    public Task<JsonElement> ReadFormAsync(CancellationToken cancellation) => throw new NotSupportedException();

    public Task<IntakeAnswer> AskForACodeAsync(string emailAddress, CancellationToken cancellation) => throw new NotSupportedException();

    public Task<IntakeAnswer> ReadStateAsync(string handle, CancellationToken cancellation) => throw new NotSupportedException();

    public Task<IntakeAnswer> SendAsync(string handle, object form, CancellationToken cancellation) => throw new NotSupportedException();

    public Task<IntakeAnswer> ReadFindingsAsync(
        string handle, string reference, string emailAddress, Guid page, CancellationToken cancellation) => throw new NotSupportedException();
}
