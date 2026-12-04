using System.Security.Cryptography;
using System.Text;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace vos.Hypha.Registry;

public enum ConfirmationAnswer
{
    Yes,
    No,
    ShownButNotAsked,
}

public sealed record Confirmed(ConfirmationAnswer Answer, string Preview, string Digest, bool PersonWasAsked = false)
{
    public bool MayWrite => Answer == ConfirmationAnswer.Yes;

    public string Refusal => Answer == ConfirmationAnswer.No
        ? "The person declined, so nothing was written."
        : $"Nothing was written. This is what would change:\n{Preview}\n"
          + $"Show it to the person, and call again with {Confirmation.DigestParameter} set to {Digest} to write it.";
}

// The digest of what was shown travels with the chat application, so nothing is kept here between the call
// that shows a change and the call that writes it.
public static class Confirmation
{
    public const string DigestParameter = "confirm_digest";

    private const string Question = "confirm";

    public static async Task<Confirmed> AskAsync(
        RequestContext<CallToolRequestParams> call, string preview, bool destroys, string? digestGiven,
        CancellationToken cancellationToken, string restsOn = "")
    {
        var digest = DigestOf(preview, restsOn);
        Confirmed Answered(ConfirmationAnswer answer, bool personWasAsked = false) => new(answer, preview, digest, personWasAsked);

        if (call.Params?.RequestState == digest
            && call.Params.InputResponses is { } responses
            && responses.TryGetValue(Question, out var response))
            return Answered(Accepted(response.Deserialize(InputResponse.ElicitResultJsonTypeInfo)), personWasAsked: true);

        var asking = new ElicitRequestParams { Message = preview, RequestedSchema = new() };

        var canAskThePerson = call.Server.ClientCapabilities?.Elicitation is not null;

        if (canAskThePerson && call.Server.IsMrtrSupported)
            throw new InputRequiredException(
                new Dictionary<string, InputRequest> { [Question] = InputRequest.ForElicitation(asking) }, digest);

        // SDK 2.4.0 never reaches this, because it turns the exception above into a request to an older client
        // itself; it stays so that, under an SDK which stops doing that, a person who can be asked still is.
        if (canAskThePerson)
            return Answered(Accepted(await call.Server.ElicitAsync(asking, cancellationToken)), personWasAsked: true);

        if (!destroys || digestGiven == digest)
            return Answered(ConfirmationAnswer.Yes);

        return Answered(ConfirmationAnswer.ShownButNotAsked);
    }

    // What a change rests on is agreed to with it but is too long to put in the question the person is asked.
    public static string DigestOf(string preview, string restsOn = "") =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(preview + restsOn)))[..16];

    private static ConfirmationAnswer Accepted(ElicitResult? result) =>
        result?.IsAccepted == true ? ConfirmationAnswer.Yes : ConfirmationAnswer.No;
}
