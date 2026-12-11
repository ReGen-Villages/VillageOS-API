using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public static class StudyStepsReader
{
    public static SubscriptionSelector Selector(Role edition, Guid? contactId, Guid? studyId) => new()
    {
        Ids = [edition.Id],
    };

    public static StudySteps Read(JsonElement snapshot, Role edition, Guid? studyId) =>
        new(new Dictionary<string, string>(), []);
}
