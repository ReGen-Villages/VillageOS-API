namespace vos.Service.Intake.Models;

public sealed record StudySteps(IReadOnlyDictionary<string, string> Wording, IReadOnlyList<StudyStep> Steps);

public sealed record StudyStep(Guid? PageRole, IReadOnlyDictionary<string, string> Wording, bool Opens);
