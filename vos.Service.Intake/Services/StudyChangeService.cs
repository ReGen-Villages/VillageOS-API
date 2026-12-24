using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed class StudyChangeService(IntakeMyceliumClient mycelium, HeldDeclarations declarations, ILogger<StudyChangeService> logger)
{
    // A change is judged on what the study holds, so a second request on the same study reads only after the first has
    // written. A fixed number of turns is shared by every study, so nothing is kept for one after its request.
    private readonly SemaphoreSlim[] _turns = [.. Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1))];

    public async Task<StudyChangeVerdict?> ChangeAsync(
        string submissionId, string emailAddress, IReadOnlyList<StudyChange?> changes, CancellationToken cancellation) =>
        await ChangeAsync(
            submissionId, changes, await InputsAsync(cancellation), ChangingSide.Submitter,
            snapshot => TheirStudyIn(snapshot, submissionId, emailAddress), cancellation);

    // The inputs are read before the person's token is taken up, because they are kept for every caller and the
    // person may see less of the model than the service does.
    public async Task<StudyChangeVerdict?> ChangeInReviewAsync(
        Guid site, string token, IReadOnlyList<StudyChange?> changes, CancellationToken cancellation)
    {
        var inputs = await InputsAsync(cancellation);
        StudyChangeVerdict? verdict = null;
        await MyceliumModelToken.ActingForAsync(token, async () =>
        {
            var proposal = await mycelium.ReadSnapshotAsync(StudyChangeReader.SubmissionOfSelector(site), cancellation);
            if (StudyChangeReader.SubmissionIdOf(proposal, site) is { } submissionId)
                verdict = await ChangeAsync(
                    submissionId, changes, inputs, ChangingSide.Reviewing,
                    snapshot => StudyChangeReader.ReadStudy(snapshot, submissionId), cancellation);
        });
        return verdict;
    }

    private Task<AdjustableInputs> InputsAsync(CancellationToken cancellation) =>
        declarations.ReadAsync(StudyChangeReader.InputsSelector(), StudyChangeReader.ReadInputs, cancellation);

    private async Task<StudyChangeVerdict?> ChangeAsync(
        string submissionId, IReadOnlyList<StudyChange?> changes, AdjustableInputs inputs, ChangingSide side,
        Func<SnapshotDocument, HeldStudy?> studyIn, CancellationToken cancellation)
    {
        var site = StableIdentity.Derive(submissionId, SubmissionFragmentComposer.SiteRole);
        var turn = _turns[(uint)site.GetHashCode() % _turns.Length];
        await turn.WaitAsync(cancellation);
        try
        {
            var snapshot = await mycelium.ReadSnapshotAsync(StudyChangeReader.StudySelector(submissionId, changes, inputs), cancellation);
            if (studyIn(snapshot) is not { } study) return null;

            var verdict = StudyChangeJudge.Judge(changes, inputs, study, side);
            if (verdict.Fragment is null && verdict.Withdrawals.Count == 0) return verdict;

            if (verdict.Fragment is { } fragment) await mycelium.ApplyFragmentAsync(fragment, cancellation);
            foreach (var (thing, property) in verdict.Withdrawals)
                await mycelium.RetractPropertyAsync(thing, property, cancellation);
            logger.LogInformation("The study of submission {Reference} was changed by the side {Side}", submissionId, side);
            return await WithdrewALaterDecisionAsync(submissionId, inputs, cancellation) ? verdict with { ReturnedToReview = true } : verdict;
        }
        finally
        {
            turn.Release();
        }
    }

    public async Task<StudyChangeHistory?> HistoryAsync(string submissionId, string emailAddress, CancellationToken cancellation)
    {
        var inputs = await InputsAsync(cancellation);
        var snapshot = await mycelium.ReadSnapshotAsync(StudyChangeHistoryReader.StudySelector(submissionId, inputs), cancellation);
        if (TheirStudyIn(snapshot, submissionId, emailAddress) is not { } study) return null;

        var (things, properties, predicates) = StudyChangeHistoryReader.MarkedIn(inputs, study);
        return StudyChangeHistoryReader.Read(inputs, study, things.Count == 0
            ? new ModelChanges(More: false, [])
            : await mycelium.ReadChangesAsync(things, properties, predicates, cancellation));
    }

    public async Task<StudySources?> SourcesAsync(string submissionId, string emailAddress, string language, CancellationToken cancellation)
    {
        var snapshot = await mycelium.ReadSnapshotAsync(StudySourcesReader.StudySelector(submissionId), cancellation);
        return TheirStudyIn(snapshot, submissionId, emailAddress) is { } study
            ? await declarations.ReadAsync(
                StudySourcesReader.AssumptionsSelector(), assumptions => StudySourcesReader.Read(assumptions, study, language), cancellation)
            : null;
    }

    // Null where the reference and the address name no submission between them.
    private static HeldStudy? TheirStudyIn(SnapshotDocument snapshot, string submissionId, string emailAddress) =>
        StudyChangeReader.ReadStudy(snapshot, submissionId) is { } study && AddressVerification.IsTheSame(study.ContactAddress, emailAddress)
            ? study
            : null;

    // A reviewer may decide between the read and the write, on the study as it was before the change.
    private async Task<bool> WithdrewALaterDecisionAsync(string submissionId, AdjustableInputs inputs, CancellationToken cancellation)
    {
        var snapshot = await mycelium.ReadSnapshotAsync(StudyChangeReader.DecisionSelector(submissionId, inputs), cancellation);
        if (StudyChangeJudge.ReturnToReview(inputs, StudyChangeReader.ReadDecision(snapshot, submissionId)) is not { } withdrawal)
            return false;
        await mycelium.ApplyFragmentAsync(withdrawal, cancellation);
        return true;
    }
}
