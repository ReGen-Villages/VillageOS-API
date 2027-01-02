using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace vos.Hypha.Registry;

public sealed record Agreed(JsonObject? NotWritten, bool PersonWasAsked);

public sealed record Agreement(
    RequestContext<CallToolRequestParams> Call, bool Preview, string? DigestGiven, CancellationToken Cancellation)
{
    public const string WhetherToPreview = "True to answer what would be written without writing it; false to write it once agreed.";
    public const string DigestShown = "The digest a call answered with, where the person was shown the change and agreed to it.";

    public async Task<Agreed> AskAsync(string shown, JsonObject unwritten, string restsOn = "")
    {
        if (Preview)
        {
            unwritten["digest"] = Confirmation.DigestOf(shown, restsOn);
            return new Agreed(unwritten, PersonWasAsked: false);
        }

        var confirmed = await Confirmation.AskAsync(Call, shown, DigestGiven, Cancellation, restsOn);
        if (confirmed.MayWrite) return new Agreed(null, confirmed.PersonWasAsked);

        unwritten["digest"] = confirmed.Digest;
        unwritten["refusal"] = confirmed.Refusal;
        return new Agreed(unwritten, PersonWasAsked: confirmed.PersonWasAsked);
    }
}
