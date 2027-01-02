using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using vos.Hypha.Tools;
using vos.PlatformClient;

namespace vos.Hypha.Registry;

public sealed class ActivityReport(MyceliumClient mycelium, ILogger<ActivityReport> logger)
{
    public const int LongestReason = 500;

    public static string ReasonGiven(string? reason, string whatNeedsIt) =>
        reason?.Trim() is { Length: > 0 and <= LongestReason } trimmed
            ? trimmed
            : throw new McpException($"{whatNeedsIt} needs a reason, in the person's words, of at most {LongestReason} characters.");

    public static string WithTheReason(string description, string reason) =>
        $"{description}, through an assistant, because: {QuotedText.Of(reason)}";

    // A report Mycelium does not take never fails the write it describes, which has already happened.
    public async Task<bool> ReportAsync(string description, bool succeeded = true)
    {
        try
        {
            return await mycelium.ReportActivityAsync(OperatorActivityRoles.ActionActivity, description, succeeded);
        }
        catch (Exception refused) when (refused is HttpRequestException or KeyRefusedException or TaskCanceledException)
        {
            logger.LogWarning("Mycelium did not take the report of a change: {Reason}", OperatorMessage.For(refused));
            return false;
        }
    }

    public async Task<(TWritten Written, bool Reported)> WriteAsync<TWritten>(
        string description, string reason, Func<Task<TWritten>> write, Func<TWritten, string>? addedOnceWritten = null)
    {
        TWritten written;
        try
        {
            written = await write();
        }
        catch (Exception refused) when (refused is HttpRequestException or KeyRefusedException)
        {
            await ReportAsync(WithTheReason(description, reason), succeeded: false);
            throw new McpException($"The platform refused the write, and nothing was written: {refused.Message}");
        }

        return (written, await ReportAsync(WithTheReason(description + addedOnceWritten?.Invoke(written), reason)));
    }
}
