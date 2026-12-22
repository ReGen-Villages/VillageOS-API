using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;

namespace vos.Service.Intake.Services;

public sealed record ReducedForSubmitter(int Status, string Body, string Address);

// What the platform worked out about one submitter's land, answered to the submitter and to nobody else.
//
// Two things have to hold before anything is read. The reference is known to whoever submitted and to
// anybody who guessed one, so on its own it names a submission without establishing whose it is; the
// ticket says somebody answered a code sent to a particular mailbox, and says nothing about which
// submission. Together they are the whole claim: this mailbox, and the submission that names it.
//
// A reference nothing was submitted under and a reference naming a different address are refused in one
// wording. Told apart, answering would say whether a reference exists for anybody who tried one.
public sealed class SubmissionFindingsService(
    IntakeMyceliumClient mycelium, ILogger<SubmissionFindingsService> logger)
{
    // What a caller is told when the reference names no submission, names one under another
    // address, or names one that has been cleared. One wording, because telling them apart answers
    // "was anything ever submitted under this reference" to whoever asks.
    public const string NotYourSubmission =
        "No submission was found for that reference and address. Check both, and note that a submission "
        + "is cleared once it has been dealt with.";

    // The findings for one submission, or null where the reference and the address do not name
    // one between them.
    public async Task<Findings?> ReadAsync(
        string submissionId, string emailAddress, Role page, bool namesHeld, CancellationToken cancellation)
    {
        var declarations = await ReadDeclarationsAsync(submissionId, emailAddress, page, cancellation);
        if (declarations is null) return null;

        var siteId = StableIdentity.Derive(submissionId, SiteRole);
        using var reading = await ReadSiteAsync(siteId, declarations.Specification, namesHeld, cancellation);

        var things = FindingsReader.ThingsToAnswerWith(
            reading.RootElement, declarations.PersonalDetailArchetype);

        // The site itself, not merely something the walk reached: a reference whose submission has been
        // cleared reads the same as one nothing was ever submitted under, which is what it is.
        if (!things.Any(thing => FindingsReader.Identifier(thing) == siteId)) return null;

        var relationships = FindingsReader.RelationshipsToAnswerWith(reading.RootElement, things);
        logger.LogInformation("Findings for submission {Reference} were read", submissionId);

        var takesEdits = FindingsReader.TakesEdits(declarations.Specification);
        if (takesEdits && namesHeld)
            relationships.AddRange(FindingsReader.WhoMaySetInputsNotAnswered(reading.RootElement, things));
        var apart = takesEdits && !namesHeld
            ? InputNames.SetApart(reading.RootElement, declarations.Specification, things, relationships)
            : null;

        var awaitsDiscovery = FindingsReader.HoldsState(things, siteId, declarations.AwaitingDiscoveryState);
        return new Findings(
            declarations.Specification,
            siteId,
            Copied(apart?.Things ?? things),
            Copied(apart?.Relationships ?? relationships),
            await RangesAsync(FindingsReader.JudgedThings(things), cancellation),
            awaitsDiscovery,
            awaitsDiscovery && await DiscoveryCallBlockedAsync(siteId, declarations.AwaitingDiscoveryState!, cancellation),
            apart is null ? null : new AnsweredNames(Copied(apart.Names.Things), Copied(apart.Names.Relationships)));
    }

    private static List<JsonElement> Copied(IReadOnlyList<JsonElement> entities) => [.. entities.Select(entity => entity.Clone())];

    private async Task<bool> DiscoveryCallBlockedAsync(Guid siteId, string awaitingState, CancellationToken cancellation)
    {
        using var reading = await mycelium.ReadAsync(FindingsReader.CallRecordSelector(siteId), cancellation);

        // Each record is read by its own route because the platform writes a call's state onto it without
        // announcing it, so a selection may carry an older reading.
        var reads = FindingsReader.CallRecordsOf(reading.RootElement, siteId)
            .Select(record => mycelium.ReadRelationshipAsync(record, cancellation))
            .ToArray();
        var blocked = false;
        foreach (var document in await Task.WhenAll(reads))
        {
            if (document is null) continue;
            using (document) blocked |= FindingsReader.IsBlockedCallEnteredFor(document.RootElement, awaitingState);
        }
        return blocked;
    }

    // The kinds are checked before anything of the site is read, and their members are read on their own so that
    // none of the walks from the site is taken from them.
    public async Task<JsonDocument> ReadSiteAsync(
        Guid siteId, string specification, bool namesHeld, CancellationToken cancellation)
    {
        var kinds = FindingsReader.KindsListedWithNoWalk(specification);
        if (kinds.Count == 0)
            return await mycelium.ReadAsync(FindingsReader.FindingsSelector(siteId, specification, namesHeld), cancellation);

        using (var kindsRead = await mycelium.ReadAsync(FindingsReader.KindsSelector(kinds), cancellation))
            FindingsReader.RefuseKindsNotShared(kindsRead.RootElement, kinds);
        using var members = await mycelium.ReadAsync(FindingsReader.MembersSelector(specification), cancellation);
        using var findings = await mycelium.ReadAsync(FindingsReader.FindingsSelector(siteId, specification, namesHeld), cancellation);
        return FindingsReader.Joined(findings.RootElement, members.RootElement);
    }

    // A reduction over one of the submission's own site's series, or null where the ticket was
    // issued for no address the submission names. The page names no Thing: the service supplies the site,
    // which is the one guarantee this route gives — a ticket reduces its own land and nobody else's.
    public async Task<ReducedForSubmitter?> ReduceAsync(
        string submissionId, Func<string, bool> ticketIssuedFor, JsonElement question, CancellationToken cancellation)
    {
        var contactId = StableIdentity.Derive(submissionId, ContactRole);
        using var contact = await mycelium.ReadAsync(FindingsReader.ContactSelector(contactId), cancellation);
        var address = FindingsReader.ReadContactAddress(contact.RootElement, contactId);
        if (address is null || !ticketIssuedFor(address)) return null;

        var asked = new Dictionary<string, object?> { ["thingId"] = StableIdentity.Derive(submissionId, SiteRole) };
        foreach (var field in question.EnumerateObject())
            if (!string.Equals(field.Name, "thingId", StringComparison.OrdinalIgnoreCase))
                asked[field.Name] = field.Value;
        var (status, body) = await mycelium.ReduceAsync(asked, cancellation);
        return new ReducedForSubmitter(status, body, address);
    }

    private const string SiteRole = "site";
    private const string ContactRole = SubmissionFragmentComposer.ContactRole;

    private async Task<SubmitterDeclarations?> ReadDeclarationsAsync(
        string submissionId, string emailAddress, Role page, CancellationToken cancellation)
    {
        var contactId = StableIdentity.Derive(submissionId, ContactRole);
        using var declared = await mycelium.ReadAsync(
            FindingsReader.DeclarationSelector(contactId, page), cancellation);

        var declarations = FindingsReader.ReadDeclarations(declared.RootElement, contactId, page);

        // The ticket proved a mailbox and the reference named a submission; this is where the two meet.
        // Compared under the same normalisation a code was answered under, so somebody who verified one
        // spelling of their address and submitted another is not turned away with nothing to correct.
        return declarations.ContactAddress is { } named
               && string.Equals(
                   AddressVerification.Key(named), AddressVerification.Key(emailAddress), StringComparison.Ordinal)
            ? declarations
            : null;
    }

    private async Task<Dictionary<string, JsonElement>> RangesAsync(
        List<Guid> judged, CancellationToken cancellation)
    {
        // One read each, run together: they do not read each other's answers, and a page waiting on them
        // one after another would wait a round trip per balance the model judges.
        var reads = judged.Select(id => mycelium.ReadRangesAsync(id, cancellation)).ToArray();
        var answered = await Task.WhenAll(reads);

        var ranges = new Dictionary<string, JsonElement>();
        foreach (var (id, document) in judged.Zip(answered))
        {
            if (document is null) continue;
            using (document) ranges[id.ToString()] = document.RootElement.Clone();
        }
        return ranges;
    }
}
