using System.Text.Json;
using vos.Service.Intake.Models;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// Fragment is null where nothing is to be written: a change was refused, or a submission still waiting already holds everything asked for.
public sealed record StudyChangeVerdict(ModelFragment? Fragment, IReadOnlyList<RefusedChange> Refused, bool ReturnedToReview);

// The platform enforces neither the bounds nor the marks on a write, so every change is judged here before any is written.
public static class StudyChangeJudge
{
    private const double StepTolerance = 1e-6;

    private sealed class Refusing(string code, string error, params (string Name, object? Value)[] values) : Exception(error)
    {
        public RefusedChange At(int index) => new(index, code, Message, values.Length == 0 ? null : Refusal.With(values));
    }

    public static StudyChangeVerdict Judge(IReadOnlyList<StudyChange?> changes, AdjustableInputs inputs, HeldStudy study)
    {
        var refused = new List<RefusedChange>();
        var changed = new HashSet<(Guid Thing, Guid Input)>();
        var raised = new HashSet<Guid>();
        var values = new Dictionary<Guid, Dictionary<string, TypedValue>>();
        var relationships = new List<FragmentRelationship>();
        var retractions = new List<FragmentRelationship>();

        for (var index = 0; index < changes.Count; index++)
        {
            try
            {
                if (changes[index] is not { ThingId: { } thingId, InputId: { } inputId } change
                    || (change.Value is null) == (change.ChosenId is null))
                    throw Unreadable("A change names a Thing, an input of it, and either a value or the Thing chosen.");
                if (!changed.Add((thingId, inputId)))
                    throw Unreadable("The same input of the same Thing is changed twice.");
                var thing = study.Owned(thingId)
                    ?? throw new Refusing(RefusalCode.ChangeNotYours, "This change names a Thing that is not part of the submission.");

                if (inputs.Properties.GetValueOrDefault(inputId) is { } property && property.Kinds.Overlaps(study.KindsOf(thingId)))
                {
                    if (ValueToWrite(change, thing, property, study, raised) is not { } written) continue;
                    if (!values.TryGetValue(thingId, out var ofThing)) values[thingId] = ofThing = [];
                    ofThing[property.Name] = written;
                }
                else if (inputs.Choices.GetValueOrDefault(inputId) is { } choice)
                    Choose(change, thing, choice, study, relationships, retractions);
                else
                    throw NotAdjustable();
            }
            catch (Refusing refusal)
            {
                refused.Add(refusal.At(index));
            }
        }

        if (refused.Count > 0) return new StudyChangeVerdict(null, refused, ReturnedToReview: false);

        // Asked for even where every value already stands: an earlier request may have written them and then failed to withdraw a decision.
        var returned = ReturnToReview(inputs, study);
        if (values.Count == 0 && relationships.Count == 0 && returned is null)
            return new StudyChangeVerdict(null, [], ReturnedToReview: false);

        var things = values.Select(of => new FragmentThing(of.Key, study.NameOf(of.Key), of.Value)).ToList();
        return new StudyChangeVerdict(
            new ModelFragment("A submitter's changes", things, [.. relationships, .. returned?.Relationships ?? []])
            {
                Retractions = [.. retractions, .. returned?.Retractions ?? []],
            },
            [], ReturnedToReview: returned is not null);
    }

    // Withdraws the decision a submission holds and keeps it as the former one. Null where it holds none.
    public static ModelFragment? ReturnToReview(AdjustableInputs inputs, HeldStudy study)
    {
        var submission = study.SubmissionId;
        var decided = study.TargetsAlong(submission, inputs.ResolvedAs.Id).ToList();
        if (decided.Count == 0) return null;

        var former = decided[0];
        return new ModelFragment("A decided submission changed", [],
            [Related(study, submission, inputs.FormerlyResolvedAs, former)])
        {
            Retractions =
            [
                .. decided.Select(decision => Related(study, submission, inputs.ResolvedAs, decision)),
                .. study.TargetsAlong(submission, inputs.FormerlyResolvedAs.Id).Where(older => older != former)
                    .Select(older => Related(study, submission, inputs.FormerlyResolvedAs, older)),
            ],
        };
    }

    private static FragmentRelationship Related(HeldStudy study, Guid subject, SnapshotThing predicate, Guid target) =>
        new($"{study.NameOf(subject)} {predicate.Name} {study.NameOf(target)}", subject, predicate.Id, target);

    // Null where the Thing already states the value.
    private static TypedValue? ValueToWrite(
        StudyChange change, SnapshotThing thing, AdjustableProperty property, HeldStudy study, HashSet<Guid> raised)
    {
        if (change.Value is not { } asked)
            throw Unreadable($"'{property.Name}' takes a value, not a Thing.");

        var type = study.DeclaredTypeOf(thing.Id, property.Name)
            ?? throw new ModelNotSeededError($"no kind of '{thing.Name}' declares the type of '{property.Name}'.");
        switch (type)
        {
            case VosTypeNames.Boolean when asked.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return thing.StatedValue(property.Name)?.Value.ValueKind == asked.ValueKind ? null : TypedValue.Written(type, asked.GetBoolean());

            case VosTypeNames.LongInteger when asked.ValueKind == JsonValueKind.Number && asked.TryGetInt64(out var whole):
                return WithinBounds(whole, thing, property, raised) ? TypedValue.Written(type, whole) : null;

            case VosTypeNames.Double when asked.ValueKind == JsonValueKind.Number && asked.TryGetDouble(out var number) && double.IsFinite(number):
                return WithinBounds(number, thing, property, raised) ? TypedValue.Written(type, number) : null;

            default:
                throw Unreadable($"'{property.Name}' does not take a value of this type.");
        }
    }

    // False where the Thing already states the value.
    private static bool WithinBounds(double asked, SnapshotThing thing, AdjustableProperty property, HashSet<Guid> raised)
    {
        var held = thing.StatedNumber(property.Name);
        if (held == asked) return false;

        var isRaise = held is null || asked > held;
        var highestHeld = isRaise && property.HighestHeldIn is { } figure ? thing.StatedNumber(figure) : null;
        var most = highestHeld is { } room && !(property.Highest < room) ? room : property.Highest;
        if (asked < property.Lowest || asked > most)
            throw new Refusing(RefusalCode.ChangeOutOfRange, $"'{property.Name}' must be between {property.Lowest} and {most}.",
                ("least", property.Lowest), ("most", most));

        if (property.StepSize is { } step)
        {
            var steps = (asked - (property.Lowest ?? 0)) / step;
            if (Math.Abs(steps - Math.Round(steps)) > StepTolerance)
                throw new Refusing(RefusalCode.ChangeOffStep, $"'{property.Name}' moves in steps of {step} from {property.Lowest ?? 0}.",
                    ("step", step), ("least", property.Lowest ?? 0));
        }

        // Each raise is judged on the room before the request, so two could together pass what both share.
        if (isRaise && property.HighestHeldIn is not null && !raised.Add(property.Id))
            throw new Refusing(RefusalCode.ChangesRaisedTogether,
                $"Only one '{property.Name}' is raised in one request, because what one takes the others cannot.");
        return true;
    }

    private static void Choose(
        StudyChange change, SnapshotThing thing, AdjustableChoice choice, HeldStudy study,
        List<FragmentRelationship> relationships, List<FragmentRelationship> retractions)
    {
        var kinds = study.KindsOf(thing.Id);
        var rules = choice.Rules.Where(rule => rule.RequiredBy.Overlaps(kinds)).ToList();
        if (rules.Count == 0) throw NotAdjustable();
        if (change.ChosenId is not { } chosen)
            throw Unreadable($"'{choice.Name}' takes a Thing, not a value.");
        if (!rules.Any(rule => rule.Reaching.Overlaps(study.KindsOf(chosen))))
            throw new Refusing(RefusalCode.ChangeNotOffered, "The Thing chosen is not one of those offered.");

        var held = study.TargetsAlong(thing.Id, choice.Predicate).ToList();
        if (held is [var only] && only == chosen) return;

        FragmentRelationship To(Guid target) =>
            new($"{thing.Name} {choice.Name} {study.NameOf(target)}", thing.Id, choice.Predicate, target);
        relationships.Add(To(chosen));
        retractions.AddRange(held.Where(target => target != chosen).Select(To));
    }

    private static Refusing Unreadable(string error) => new(RefusalCode.ChangeUnreadable, error);

    private static Refusing NotAdjustable() => new(RefusalCode.ChangeNotAdjustable, "The model does not let a submitter change this input.");
}
