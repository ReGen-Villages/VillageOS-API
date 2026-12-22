using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;

namespace vos.Service.Intake.Services;

public sealed class StudyStepsService(IntakeMyceliumClient mycelium, ILogger<StudyStepsService> logger)
{
    // Null where the reference names no submission made under this address.
    public async Task<StudySteps?> ReadAsync(
        Role edition, string emailAddress, string? submissionId, CancellationToken cancellation)
    {
        Guid? contactId = submissionId is null ? null : StableIdentity.Derive(submissionId, "contact");
        Guid? studyId = submissionId is null ? null : StableIdentity.Derive(submissionId, SubmissionFragmentComposer.StudyRole);
        using var reading = await mycelium.ReadAsync(StudyStepsReader.Selector(edition, contactId, studyId), cancellation);

        if (contactId is { } contact
            && !(FindingsReader.ReadContactAddress(reading.RootElement, contact) is { } named
                 && string.Equals(AddressVerification.Key(named), AddressVerification.Key(emailAddress), StringComparison.Ordinal)))
            return null;

        logger.LogInformation("Study steps of {Edition} were read", edition.Word);
        return StudyStepsReader.Read(reading.RootElement, edition, studyId);
    }
}
