using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;

namespace vos.Service.Intake.Services;

// Apart from a change to a study, because a change returns a decided submission to review and asking for its places must not.
public sealed class LayoutRequestService(IntakeMyceliumClient mycelium, ModelClock clock, ILogger<LayoutRequestService> logger)
{
    private const string LayoutAskedForAt = "layoutAskedForAt";

    // False where the reference and the address name no submission between them.
    public Task<bool> AskAsync(string submissionId, string emailAddress, CancellationToken cancellation) =>
        AskAsync(submissionId, study => AddressVerification.IsTheSame(study.ContactAddress, emailAddress), cancellation);

    // False where no submission proposes the site.
    public async Task<bool> AskInReviewAsync(Guid site, string token, CancellationToken cancellation)
    {
        var asked = false;
        await MyceliumModelToken.ActingForAsync(token, async () =>
        {
            var proposal = await mycelium.ReadSnapshotAsync(StudyChangeReader.SubmissionOfSelector(site), cancellation);
            if (StudyChangeReader.SubmissionIdOf(proposal, site) is { } submissionId)
                asked = await AskAsync(submissionId, _ => true, cancellation);
        });
        return asked;
    }

    private async Task<bool> AskAsync(string submissionId, Func<HeldStudy, bool> isTheirs, CancellationToken cancellation)
    {
        var snapshot = await mycelium.ReadSnapshotAsync(StudyChangeReader.StudyAloneSelector(submissionId), cancellation);
        var studyId = StableIdentity.Derive(submissionId, SubmissionFragmentComposer.StudyRole);
        if (StudyChangeReader.ReadStudy(snapshot, submissionId) is not { } held || !isTheirs(held) || held.Owned(studyId) is null)
            return false;

        await mycelium.ApplyFragmentAsync(
            new ModelFragment("A request for the places of a study",
            [
                new FragmentThing(studyId, held.NameOf(studyId), new Dictionary<string, TypedValue>
                {
                    [LayoutAskedForAt] = TypedValue.Written(VosTypeNames.DateTime, clock.GetUtcNow().UtcDateTime),
                }),
            ], []), cancellation);
        logger.LogInformation("The places of submission {Reference} were asked for", submissionId);
        return true;
    }
}
