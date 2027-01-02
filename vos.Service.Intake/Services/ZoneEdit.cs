using System.Text.Json;
using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Intake.Services;

// A zone is named by its identifier, because one that came in a layer file is changed in the same way as one that was drawn.
public sealed record ZoneEdit(ZoneChange Change, ZoneDeclarations Declared, DateTimeOffset At) : IStudyEdit
{
    private const string FigureProperty = "limitFigure";
    private const string SourceProperty = "statedSource";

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
            .. Change.Id is { } zone ? Declared.WhatCanBeLimited.Keys.Select(limited => LimitOf(submissionId, zone, limited)).Prepend(zone) : [],
            .. Declared.Uses.Keys, Declared.PlanningZone.Id, inputs.ReviewingSide.Id,
        ],
        Names = [PlatformPredicates.Is, SubmissionFragmentComposer.HasPredicateName],
        IncludeIsAncestors = false,
        Traverse = [new TraverseRule { Predicate = inputs.ResolvedAs.Id.ToString() }],
        Relationships =
        [
            new RelationshipRule { Predicate = SubmissionFragmentComposer.HasPredicateName, Direction = "incoming" },
            new RelationshipRule { Predicate = Declared.DoesNotAllow.Id.ToString() },
            new RelationshipRule { Predicate = Declared.OfLayerKind.ToString() },
            .. StudyChangeReader.DecisionRules(inputs),
            new RelationshipRule { Predicate = inputs.LastChangedBy.Id.ToString() },
        ],
    };

    public StudyChangeVerdict Judge(string submissionId, SnapshotDocument snapshot, AdjustableInputs inputs, HeldStudy study, ChangingSide side)
    {
        RefuseWhatTheModelDoesNotOffer();
        if (Change.Remove && Change.Id is null)
            throw new SubmissionError(RefusalCode.FieldMissing, "'id' is missing.", Refusal.With(("field", "id")));
        if ((Change.Id is null) == (Change.Corners is null))
            throw new SubmissionError(RefusalCode.ZoneUnreadable, "A zone is drawn with its corners, or changed by its identifier.");

        var held = Change.Id is { } named ? study.Owned(named) : null;
        if (held is not null && !study.TargetsAlong(held.Id, Declared.OfLayerKind).Contains(Declared.PlanningZone.Id)) held = null;
        if (held is null && Change.Remove) return StudyChangeJudge.Changed([], [], [], [], inputs, study, side);
        if (held is null && Change.Id is not null)
            throw new SubmissionError(RefusalCode.ChangeNotYours, "The site has no zone with this identifier.");

        var writing = new Writing(submissionId, Declared, study);
        var zone = held?.Id ?? Drawn(writing);
        if (Change.Remove) writing.Remove(held!);
        else
        {
            if (Change.Source is { } source) writing.State(zone, SourceProperty, source);
            if (Change.UsesNotAllowed is { } uses) writing.AllowNoneOf(zone, uses);
            foreach (var limit in Change.Limits ?? []) writing.Limit(zone, limit!);
        }

        return writing.Judged(inputs, side, At) with { Zone = Change.Remove ? null : zone };
    }

    private void RefuseWhatTheModelDoesNotOffer()
    {
        SubmissionLimits.NoLongerThan(Change.Source, SubmissionLimits.LongestProse, "source");
        if (Change.UsesNotAllowed?.All(Declared.Uses.ContainsKey) == false)
            throw new SubmissionError(RefusalCode.ChangeNotOffered, "The model offers no such use of the land.");

        foreach (var limit in Change.Limits ?? [])
        {
            if (limit is null || !Declared.WhatCanBeLimited.ContainsKey(limit.Limit))
                throw new SubmissionError(RefusalCode.ChangeNotOffered, "The model offers no such limit.");
            SubmissionLimits.NoLongerThan(limit.Source, SubmissionLimits.LongestProse, "limits.source");
            if (limit.Figure is { } figure && figure is not (>= 0 and <= SubmissionLimits.LargestZoneFigure))
                throw new SubmissionError(RefusalCode.FieldOutOfRange, $"A limit is between 0 and {SubmissionLimits.LargestZoneFigure}.",
                    Refusal.With(("field", "limits.figure"), ("least", 0), ("most", SubmissionLimits.LargestZoneFigure)));
        }

        if (Change.Limits?.DistinctBy(limit => limit!.Limit).Count() < Change.Limits?.Count)
            throw new SubmissionError(RefusalCode.ChangeUnreadable, "The same limit is changed twice.");
    }

    private Guid Drawn(Writing writing)
    {
        if (Change.Corners!.Contains(null))
            throw new SubmissionError(RefusalCode.ZoneUnreadable, "A corner of the zone has no position.");
        IReadOnlyList<BoundaryPoint> corners = [.. Change.Corners!.OfType<BoundaryPoint>()];
        SubmissionLimits.Boundary(corners, "corners");
        if (corners.Distinct().Count() < SubmissionLimits.FewestBoundaryCorners)
            throw new SubmissionError(RefusalCode.ZoneUnreadable, $"A zone has at least {SubmissionLimits.FewestBoundaryCorners} corners.");

        var (submissionId, study) = (writing.SubmissionId, writing.Study);
        var border = study.Owned(StableIdentity.Derive(submissionId, SubmissionFragmentComposer.ParcelRole)) is { } parcel ? ParcelBorder.Read(parcel) : null;
        if (border is null)
            throw new SubmissionError(RefusalCode.NoBorder, "The site has no border yet, so no zone can be drawn on it.");

        var frame = LocalFrame.Around(border);
        PlaneShape ShapeOf(IEnumerable<Position> ring) => new([new PlanePolygon([.. ring.Select(frame.At)], [])]);
        if (ShapeOf(corners.Select(corner => new Position(corner.Latitude, corner.Longitude))).OverlapSquareMetres(ShapeOf(border)) <= 0)
            throw new SubmissionError(RefusalCode.ZoneOutsideTheSite, "The zone covers no ground of the site.");

        var geometry = BoundaryGeometry.ToGeoJson(corners);
        var drawn = Numbers.Select(number => study.Owned(IdentifierOf(submissionId, number))).ToList();
        if (drawn.FirstOrDefault(zone => zone is not null && IsSameShape(zone, geometry)) is { } standing) return standing.Id;

        var free = drawn.IndexOf(null);
        if (free < 0)
            throw new SubmissionError(RefusalCode.ZonesTooMany, $"A site has at most {SubmissionLimits.MostDrawnZones} drawn zones.",
                Refusal.With(("most", SubmissionLimits.MostDrawnZones)));
        return writing.Add(IdentifierOf(submissionId, free + 1), free + 1, geometry);
    }

    private static bool IsSameShape(SnapshotThing zone, string geometry)
    {
        if (HeldStudy.StatedOn(zone, SiteLayerReader.GeometryProperty) is not { } stated) return false;
        using var asked = JsonDocument.Parse(geometry);
        if (stated.ValueKind != JsonValueKind.String) return JsonElement.DeepEquals(stated, asked.RootElement);
        using var held = JsonDocument.Parse(stated.GetString()!);
        return JsonElement.DeepEquals(held.RootElement, asked.RootElement);
    }

    private static IEnumerable<int> Numbers => Enumerable.Range(1, SubmissionLimits.MostDrawnZones);

    private static Guid IdentifierOf(string submissionId, int number) => StableIdentity.Derive(submissionId, $"zone:{number}");

    private static Guid LimitOf(string submissionId, Guid zone, Guid limited) => StableIdentity.Derive(submissionId, $"zone:{zone}:limit:{limited}");

    private sealed class Writing(string submissionId, ZoneDeclarations declared, HeldStudy study)
    {
        private readonly Dictionary<Guid, (string Name, Dictionary<string, TypedValue> Values)> _things = [];
        private readonly List<FragmentRelationship> _relationships = [];
        private readonly List<FragmentRelationship> _retractions = [];
        private readonly List<StatedValue> _withdrawals = [];

        public string SubmissionId => submissionId;
        public HeldStudy Study => study;

        private Guid Site => StableIdentity.Derive(submissionId, SubmissionFragmentComposer.SiteRole);

        public Guid Add(Guid zone, int number, string geometry)
        {
            var name = $"{study.NameOf(Site)} zone {number}";
            Values(zone, name)[SiteLayerReader.GeometryProperty] = TypedValue.Written(VosTypeNames.GeoJson, geometry);
            Relate(zone, declared.Is, declared.Feature.Id, $"{name} is {declared.Feature.Name}");
            Relate(zone, declared.OfLayerKind, declared.PlanningZone.Id, $"{name} of kind {declared.PlanningZone.Name}");
            Relate(Site, declared.Holding, zone, $"{study.NameOf(Site)} has {name}");
            return zone;
        }

        // Its uses and limits go too, because the next zone drawn may take its identifier.
        public void Remove(SnapshotThing zone)
        {
            _retractions.Add(new($"{study.NameOf(Site)} has {study.NameOf(zone.Id)}", Site, declared.Holding, zone.Id));
            AllowNoneOf(zone.Id, []);
            foreach (var limited in declared.WhatCanBeLimited.Keys) Withdraw(zone.Id, limited);
            State(zone.Id, SourceProperty, "");
        }

        public void State(Guid thing, string property, string text)
        {
            var stated = study.Owned(thing) is { } held ? HeldStudy.StatedOn(held, property)?.GetString() : null;
            var wanted = text.Trim();
            if (wanted == (stated ?? "")) return;
            if (wanted.Length == 0) _withdrawals.Add(new StatedValue(thing, property));
            else Values(thing, NameOf(thing))[property] = TypedValue.Written(VosTypeNames.String, wanted);
        }

        public void AllowNoneOf(Guid zone, IReadOnlyList<Guid> uses)
        {
            var held = study.TargetsAlong(zone, declared.DoesNotAllow.Id).ToList();
            FragmentRelationship To(Guid use) =>
                new($"{NameOf(zone)} {declared.DoesNotAllow.Name} {declared.Uses.GetValueOrDefault(use)}", zone, declared.DoesNotAllow.Id, use);
            _relationships.AddRange(uses.Distinct().Except(held).Select(To));
            _retractions.AddRange(held.Except(uses).Select(To));
        }

        public void Limit(Guid zone, ZoneLimitChange change)
        {
            if (change.Figure is not { } figure)
            {
                Withdraw(zone, change.Limit);
                return;
            }

            var limit = LimitOf(submissionId, zone, change.Limit);
            var held = study.Owned(limit);
            var name = $"{NameOf(zone)} {declared.WhatCanBeLimited[change.Limit]}";
            if (held?.StatedNumber(FigureProperty) != figure) Values(limit, name)[FigureProperty] = TypedValue.Written(VosTypeNames.Double, figure);
            if (held is null)
            {
                Relate(limit, declared.Is, declared.ZoneLimit.Id, $"{name} is {declared.ZoneLimit.Name}");
                Relate(limit, declared.Limits.Id, change.Limit, $"{name} {declared.Limits.Name} {declared.WhatCanBeLimited[change.Limit]}");
                Relate(zone, declared.Holding, limit, $"{NameOf(zone)} has {name}");
            }
            if (change.Source is { } source) State(limit, SourceProperty, source);
        }

        public StudyChangeVerdict Judged(AdjustableInputs inputs, ChangingSide side, DateTimeOffset at)
        {
            if (_things.Count + _relationships.Count + _retractions.Count + _withdrawals.Count > 0)
            {
                var studyId = StableIdentity.Derive(submissionId, SubmissionFragmentComposer.StudyRole);
                Values(studyId, study.NameOf(studyId))[StudyMarks.SiteLayersChangedAt] = TypedValue.Written(VosTypeNames.DateTime, at.UtcDateTime);
            }

            return StudyChangeJudge.Changed(
                [.. _things.Select(thing => new FragmentThing(thing.Key, thing.Value.Name, thing.Value.Values))], _relationships, _retractions, _withdrawals,
                inputs, study, side);
        }

        private void Withdraw(Guid zone, Guid limited)
        {
            var limit = LimitOf(submissionId, zone, limited);
            if (study.Owned(limit) is null) return;
            _retractions.Add(new($"{NameOf(zone)} has {study.NameOf(limit)}", zone, declared.Holding, limit));
            State(limit, SourceProperty, "");
        }

        private string NameOf(Guid thing) => _things.TryGetValue(thing, out var written) ? written.Name : study.NameOf(thing);

        private Dictionary<string, TypedValue> Values(Guid thing, string name)
        {
            if (!_things.TryGetValue(thing, out var written)) _things[thing] = written = (name, []);
            return written.Values;
        }

        private void Relate(Guid subject, Guid predicate, Guid target, string name) => _relationships.Add(new(name, subject, predicate, target));
    }
}
