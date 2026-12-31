using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

public sealed record EntranceEdit(EntranceChange Change) : IStudyEdit
{
    private const string NumberProperty = "number";
    private const string LatitudeProperty = "latitude";
    private const string LongitudeProperty = "longitude";
    private const string HubsProperty = "mobilityHubs";

    // Working out the nearest point of the border again moves it by a rounding error.
    private const double SamePlaceMetres = 1;

    // By identifier, because a study also has every home and street that was drawn for it.
    public SubscriptionSelector Selector(string submissionId, AdjustableInputs inputs) => new()
    {
        Ids =
        [
            .. new[]
            {
                SubmissionFragmentComposer.SiteRole, SubmissionFragmentComposer.StudyRole, SubmissionFragmentComposer.ParcelRole,
                SubmissionFragmentComposer.SubmissionRole, SubmissionFragmentComposer.ContactRole,
            }.Select(role => StableIdentity.Derive(submissionId, role)),
            .. Numbers.Select(number => IdentifierOf(submissionId, number)),
            inputs.ReviewingSide.Id,
            LandIntakeRoles.VillageEntrance.Id,
        ],
        Names = [PlatformPredicates.Is, SubmissionFragmentComposer.HasPredicateName, RoleBindings.BindsPredicateName],
        IncludeIsAncestors = false,
        Traverse = [RoleBindings.FollowBindings, new TraverseRule { Predicate = inputs.ResolvedAs.Id.ToString() }],
        Relationships =
        [
            RoleBindings.CarryBindings,
            new RelationshipRule { Predicate = SubmissionFragmentComposer.HasPredicateName, Direction = "incoming" },
            .. StudyChangeReader.DecisionRules(inputs),
            new RelationshipRule { Predicate = inputs.LastChangedBy.Id.ToString() },
        ],
    };

    public StudyChangeVerdict Judge(string submissionId, SnapshotDocument snapshot, AdjustableInputs inputs, HeldStudy study, ChangingSide side)
    {
        var studyId = StableIdentity.Derive(submissionId, SubmissionFragmentComposer.StudyRole);
        var has = Named(snapshot, SubmissionFragmentComposer.HasPredicateName);
        FragmentRelationship Held(Guid entrance, string name) => new($"{study.NameOf(studyId)} has {name}", studyId, has, entrance);

        var held = Numbers
            .Select(number => study.Owned(IdentifierOf(submissionId, number)) is { } thing ? new HeldEntrance(number, thing) : null)
            .OfType<HeldEntrance>().ToList();
        var changing = held.SingleOrDefault(entrance => entrance.Number == Change.Number);

        if (Change.Remove)
        {
            if (Change.Number is null) throw new SubmissionError(RefusalCode.FieldMissing, "'number' is missing.", Refusal.With(("field", "number")));
            return StudyChangeJudge.Changed([], [], changing is null ? [] : [Held(changing.Thing.Id, study.NameOf(changing.Thing.Id))], [], inputs, study, side);
        }

        var kind = snapshot.Bound(LandIntakeRoles.VillageEntrance) is [var only] ? only : null;
        StudyChangeVerdict Written(HeldEntrance entrance, Position standsAt, Dictionary<string, TypedValue> values)
        {
            var hadAHub = (entrance.Thing.StatedNumber(HubsProperty) ?? kind?.StatedNumber(HubsProperty)) > 0;
            var hasAHub = Change.MobilityHub ?? hadAHub;
            if (hasAHub != hadAHub) values[HubsProperty] = HubsOf(hasAHub);
            return StudyChangeJudge.Changed(
                values.Count == 0 ? [] : [new FragmentThing(entrance.Thing.Id, study.NameOf(entrance.Thing.Id), values)], [], [], [], inputs, study, side) with
            {
                Entrance = new MarkedEntrance(entrance.Number, standsAt.Latitude, standsAt.Longitude, hasAHub),
            };
        }

        var switchesOnly = Change is { Number: not null, MobilityHub: not null, Latitude: null, Longitude: null };
        if (!switchesOnly && Change is not { Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 })
            throw new SubmissionError(RefusalCode.PositionMissing, "An entrance is marked at a latitude and a longitude.");
        if (Change.Number is not null && changing is null)
            throw new SubmissionError(RefusalCode.ChangeNotYours, $"The study has no entrance {Change.Number}.");
        if (switchesOnly)
            return changing!.Position is { } where
                ? Written(changing, where, [])
                : throw new SubmissionError(RefusalCode.PositionMissing, $"Entrance {Change.Number} stands at no position yet.");

        var border = study.Owned(StableIdentity.Derive(submissionId, SubmissionFragmentComposer.ParcelRole)) is { } parcel ? ParcelBorder.Read(parcel) : null;
        if (border is null)
            throw new SubmissionError(RefusalCode.NoBorder, "The site has no border yet, so no entrance can be marked on it.");

        var frame = LocalFrame.Around(border);
        var marked = NearestOnTheBorder([.. border.Select(frame.At)], frame.At(new Position(Change.Latitude!.Value, Change.Longitude!.Value)));
        var standing = (changing is null ? held : [changing])
            .FirstOrDefault(entrance => entrance.Position is { } position && Distance(frame.At(position), marked) < SamePlaceMetres);
        if (standing is { Position: { } unchanged }) return Written(standing, unchanged, []);

        var at = frame.PositionOf(marked);
        var values = new Dictionary<string, TypedValue>
        {
            [LatitudeProperty] = TypedValue.Written(VosTypeNames.Double, at.Latitude),
            [LongitudeProperty] = TypedValue.Written(VosTypeNames.Double, at.Longitude),
        };
        if (changing is not null) return Written(changing, at, values);

        if (held.Count == SubmissionLimits.MostEntrances)
            throw new SubmissionError(RefusalCode.EntrancesTooMany, $"A study has at most {SubmissionLimits.MostEntrances} entrances.",
                Refusal.With(("most", SubmissionLimits.MostEntrances)));
        if (kind is null)
            throw new ModelNotSeededError(
                $"the role {LandIntakeRoles.VillageEntrance.Word} binds no single Thing, so no entrance can be marked. Seed the model from the analysis templates.");

        var free = Numbers.Except(held.Select(entrance => entrance.Number)).First();
        var (identifier, name) = (IdentifierOf(submissionId, free), $"{study.NameOf(studyId)} entrance {free}");
        values[NumberProperty] = TypedValue.Written(VosTypeNames.LongInteger, free);
        // Stated on every new entrance, because one removed earlier is used again under its number and may still say 0.
        values[HubsProperty] = HubsOf(Change.MobilityHub ?? true);
        return StudyChangeJudge.Changed(
            [new FragmentThing(identifier, name, values)],
            [new FragmentRelationship($"{name} is {kind.Name}", identifier, Named(snapshot, PlatformPredicates.Is), kind.Id), Held(identifier, name)],
            [], [], inputs, study, side) with
        {
            Entrance = new MarkedEntrance(free, at.Latitude, at.Longitude, Change.MobilityHub ?? true),
        };
    }

    private static TypedValue HubsOf(bool hasAHub) => TypedValue.Written(VosTypeNames.LongInteger, hasAHub ? 1 : 0);

    private sealed record HeldEntrance(int Number, SnapshotThing Thing)
    {
        public Position? Position => Thing.StatedNumber(LatitudeProperty) is { } latitude && Thing.StatedNumber(LongitudeProperty) is { } longitude
            ? new Position(latitude, longitude)
            : null;
    }

    private static IEnumerable<int> Numbers => Enumerable.Range(1, SubmissionLimits.MostEntrances);

    private static Guid IdentifierOf(string submissionId, int number) => StableIdentity.Derive(submissionId, $"entrance:{number}");

    private static Guid Named(SnapshotDocument snapshot, string predicate) =>
        snapshot.Things.FirstOrDefault(thing => thing.Name == predicate)?.Id
        ?? throw new ModelNotSeededError($"the model declares no '{predicate}', so an entrance cannot be changed.");

    private static PlanePoint NearestOnTheBorder(IReadOnlyList<PlanePoint> corners, PlanePoint point) => corners
        .Select((corner, index) => NearestOnTheSide(corner, corners[(index + 1) % corners.Count], point))
        .MinBy(nearest => Distance(nearest, point));

    private static PlanePoint NearestOnTheSide(PlanePoint from, PlanePoint to, PlanePoint point)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        var lengthSquared = x * x + y * y;
        var share = lengthSquared == 0 ? 0 : Math.Clamp(((point.X - from.X) * x + (point.Y - from.Y) * y) / lengthSquared, 0, 1);
        return new(from.X + x * share, from.Y + y * share);
    }

    private static double Distance(PlanePoint from, PlanePoint to) => Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));
}
