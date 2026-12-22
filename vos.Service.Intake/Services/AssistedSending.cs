using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;

namespace vos.Service.Intake.Services;

public sealed record SendingOutcome(IReadOnlyList<PendingSubmission> Submissions, TimeSpan? Wait = null, Exception? Failure = null)
{
    public bool AFileIsNotAttached => Submissions.Any(submission => submission is { Written: true, Sent: false });
}

public sealed class AssistedSending(
    AssistedSubmissions assisted, UnsentFiles files, SubmissionIntakeService intake, SharedDocumentService documents,
    SubmissionTicket tickets, SubmissionsPerAddress submissionsPerAddress, HeldDeclarations declarations,
    ILogger<AssistedSending> logger)
{
    public async Task<SendingOutcome?> SendAsync(string handle, Submission form, CancellationToken cancellation)
    {
        if (assisted.BeginSending(handle) is not { } held) return null;

        var ticket = tickets.Issue(held.EmailAddress);
        var addressMark = tickets.AddressMarkOf(ticket)!;
        var submissions = held.Submissions.ToArray();
        try
        {
            for (var next = 0; next < submissions.Length; next++)
            {
                if (submissions[next].Sent) continue;
                if (!submissions[next].Written)
                {
                    if (submissionsPerAddress.WaitBeforeAnother(addressMark) is { } wait)
                        return new SendingOutcome(submissions, Wait: wait);
                    await intake.SubmitAsync(await FilledInAsync(form, submissions[next], cancellation), cancellation);
                    submissions[next] = submissions[next] with { Written = true };
                    logger.LogInformation("Submission {Reference} was written into the model", submissions[next].Reference);
                }
                var hasNoPlaceForItsFile = false;
                if (held.File is { } file)
                {
                    var outcome = await AttachAsync(file, submissions[next].Reference, ticket, cancellation);
                    if (outcome is not (ShareOutcome.Shared or ShareOutcome.NotTakenHere)) return new SendingOutcome(submissions);
                    hasNoPlaceForItsFile = outcome == ShareOutcome.NotTakenHere;
                }
                submissions[next] = submissions[next] with { Sent = true, HasNoPlaceForItsFile = hasNoPlaceForItsFile };
            }
            return new SendingOutcome(submissions);
        }
        catch (Exception error) when (error is SubmissionError or ModelNotSeededError or HttpRequestException
                                      || (error is TaskCanceledException && !cancellation.IsCancellationRequested))
        {
            return new SendingOutcome(submissions, Failure: error);
        }
        finally
        {
            assisted.EndSending(held, submissions);
        }
    }

    private async Task<Submission> FilledInAsync(Submission form, PendingSubmission pending, CancellationToken cancellation)
    {
        form = form with { SubmissionId = pending.Reference };
        if (pending.Site is not { } chosen) return form;

        var options = await declarations.ReadAsync(FormOptionsReader.Selector(), FormOptionsReader.Read, cancellation);
        var imported = options.BoundarySources.FirstOrDefault(source => source.Role == LandIntakeRoles.BoundaryImportedFromFile.Id)
            ?? throw new ModelNotSeededError("this model declares no word for a border read from a file. Seed it from the land-intake template.");
        var middle = BoundaryGeometry.MiddleOfExtent(chosen.Boundary);
        var filledIn = form with
        {
            Site = (form.Site ?? new SubmittedSite()) with
            {
                Name = chosen.Name ?? form.Site?.Name ?? form.Project?.Name,
                Latitude = middle.Latitude,
                Longitude = middle.Longitude,
            },
            Parcel = new SubmittedParcel { BoundarySource = imported.Id.ToString(), Boundary = chosen.Boundary },
        };
        SubmissionLimits.Enforce(filledIn);
        return filledIn;
    }

    private async Task<ShareOutcome> AttachAsync(UnsentFile file, string reference, string ticket, CancellationToken cancellation)
    {
        var shared = await documents.ShareAsync(
            reference, address => tickets.WasIssuedFor(ticket, address), file.FileName, file.ContentType,
            description: null, () => files.Open(file), chosenKinds: null, cancellation);
        if (shared.Outcome == ShareOutcome.NotTakenHere)
            logger.LogWarning("Submission {Reference} was sent without its file, because the model declares no place for one", reference);
        return shared.Outcome;
    }
}
