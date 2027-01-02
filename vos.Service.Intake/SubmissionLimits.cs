using vos.Service.Intake.Models;

namespace vos.Service.Intake;

// What a submission may contain, and the check that it does. Anyone may post to this service, so every
// bound here is a bound on what a stranger can make the model hold.
//
// A refusal names the field and never quotes the value back. Contact details arrive on this route by
// design, and a message that echoed one would put it in whatever reads the response — see
// "Handling personal data" in docs/LAND_INTAKE.md.
public static class SubmissionLimits
{
    // A submission is a form's worth of answers and a drawn boundary — kilobytes. The cap is
    // generous against that and small enough that a body cannot cost the service its memory before
    // anything has looked at it.
    public const long MaximumBodyBytes = 256 * 1024;

    // A verification body is an address and a six-figure code. Nothing that size can cost this
    // service anything, and a body far past it was never one.
    public const long MaximumVerificationBytes = 1024;

    // One pause's worth of edits on the largest table a page shows, each naming two or three identifiers.
    public const int MostChanges = 100;
    public const long MaximumChangesBytes = 32 * 1024;

    // A name, a country, a relationship, an address, a phone number.
    public const int LongestText = 200;

    // A field a person writes sentences into.
    public const int LongestProse = 4_000;

    public const int MostAllocations = 50;
    public const int MostHazards = 50;
    public const int MostLayerFeatures = 50;
    public const int MostEntrances = 20;
    public const int MostDrawnZones = 20;
    public const double LargestZoneFigure = 1_000_000;

    // Generous against a hand-drawn parcel and against a boundary imported from a survey file,
    // which is where a corner count of any size would come from.
    public const int MostBoundaryCorners = 2_000;
    public const int FewestBoundaryCorners = 3;

    // Larger than any single landholding and smaller than a country, so a figure entered in
    // square metres is caught rather than composed.
    public const double LargestAreaHectares = 1_000_000;

    public const long LargestPopulation = 10_000_000;
    // The highest the land-intake template gives householdSize, so a submission states nothing the model then refuses to change.
    public const double LargestHouseholdSize = 12;

    private sealed record Bounds(double Least, double Most, string OfWhat);

    private static readonly Bounds LatitudeBounds = new(-90, 90, "degrees of latitude");
    private static readonly Bounds LongitudeBounds = new(-180, 180, "degrees of longitude");

    private sealed record FieldRule(DescribedField Described, Action<Submission>? Enforce = null);

    // SubmissionFragmentComposer refuses a submission without a required field, because only there is it known to be whole.
    private static readonly IReadOnlyList<FieldRule> Rules =
    [
        new(new DescribedField("submissionId", "identifier", Required: true),
            submission => Identifier(submission.SubmissionId)),

        Group("site", required: true),
        TextField("site.name", submission => [submission.Site?.Name], required: true),
        NumberField("site.latitude", submission => [submission.Site?.Latitude], LatitudeBounds),
        NumberField("site.longitude", submission => [submission.Site?.Longitude], LongitudeBounds),
        NumberField("site.statedAreaHectares", submission => [submission.Site?.StatedAreaHectares],
            new Bounds(0, LargestAreaHectares, "hectares")),
        NumberField("site.population", submission => [submission.Site?.Population],
            new Bounds(0, LargestPopulation, "residents"), type: "wholeNumber"),
        NumberField("site.householdSize", submission => [submission.Site?.HouseholdSize],
            new Bounds(1, LargestHouseholdSize, "people to a household")),

        Group("project", required: true),
        TextField("project.name", submission => [submission.Project?.Name], required: true),
        TextField("project.country", submission => [submission.Project?.Country]),
        TextField("project.nearestCity", submission => [submission.Project?.NearestCity]),
        TextField("project.existingDataNotes", submission => [submission.Project?.ExistingDataNotes], longest: LongestProse),

        Group("contact", required: true),
        TextField("contact.name", submission => [submission.Contact?.Name]),
        TextField("contact.relationshipToProject", submission => [submission.Contact?.RelationshipToProject]),
        new(new DescribedField("contact.emailAddress", "emailAddress", Required: true, MostCharacters: LongestText),
            submission =>
            {
                NoLongerThan(submission.Contact?.EmailAddress, LongestText, "contact.emailAddress");
                EmailAddress(submission.Contact?.EmailAddress, "contact.emailAddress");
            }),
        TextField("contact.phoneNumber", submission => [submission.Contact?.PhoneNumber]),

        Group("parcel", required: true),
        TextField("parcel.boundarySource", submission => [submission.Parcel?.BoundarySource], required: true),
        new(new DescribedField("parcel.boundary", "list", Required: true,
                FewestEntries: FewestBoundaryCorners, MostEntries: MostBoundaryCorners),
            submission => Boundary(submission.Parcel?.Boundary, "parcel.boundary")),
        new(CornerFigure("parcel.boundary[].latitude", LatitudeBounds)),
        new(CornerFigure("parcel.boundary[].longitude", LongitudeBounds)),

        ListField("allocations", submission => submission.Allocations, MostAllocations, "shares of the land"),
        TextField("allocations[].category", submission => submission.Allocations?.Select(allocation => allocation.Category) ?? [],
            required: true, refusedAs: "allocation.category"),
        NumberField("allocations[].sharePercent",
            submission => submission.Allocations?.Select(allocation => allocation.SharePercent) ?? [],
            new Bounds(0, 100, "per cent"), refusedAs: "allocation.sharePercent"),

        ListField("hazards", submission => submission.Hazards, MostHazards, "assessments"),
        TextField("hazards[].hazardType", submission => submission.Hazards?.Select(hazard => hazard.HazardType) ?? [],
            required: true, refusedAs: "hazard.hazardType"),
        TextField("hazards[].reportedLevel", submission => submission.Hazards?.Select(hazard => hazard.ReportedLevel) ?? [],
            refusedAs: "hazard.reportedLevel"),
        Group("hazards[].source"),
        TextField("hazards[].source.name", submission => submission.Hazards?.Select(hazard => hazard.Source?.Name) ?? [],
            required: true, refusedAs: "hazard.source.name"),
        TextField("hazards[].source.coverageDescription",
            submission => submission.Hazards?.Select(hazard => hazard.Source?.CoverageDescription) ?? [],
            longest: LongestProse, refusedAs: "hazard.source.coverageDescription"),
    ];

    public static readonly IReadOnlyList<DescribedField> Fields = [.. Rules.Select(rule => rule.Described)];

    public static void Enforce(Submission submission)
    {
        foreach (var rule in Rules) rule.Enforce?.Invoke(submission);
    }

    private static FieldRule Group(string field, bool required = false) => new(new DescribedField(field, "group", required));

    private static FieldRule TextField(
        string field, Func<Submission, IEnumerable<string?>> given, bool required = false, int longest = LongestText,
        string? refusedAs = null) =>
        new(new DescribedField(field, "text", required, MostCharacters: longest), submission =>
        {
            foreach (var value in given(submission)) NoLongerThan(value, longest, refusedAs ?? field);
        });

    private static FieldRule NumberField(
        string field, Func<Submission, IEnumerable<double?>> given, Bounds bounds, string type = "number",
        string? refusedAs = null) =>
        new(new DescribedField(field, type, Required: false, Least: bounds.Least, Most: bounds.Most), submission =>
        {
            foreach (var value in given(submission)) Between(value, bounds, refusedAs ?? field);
        });

    private static FieldRule ListField(
        string field, Func<Submission, IReadOnlyCollection<object?>?> given, int most, string ofWhat) =>
        new(new DescribedField(field, "list", Required: false, MostEntries: most),
            submission => EveryEntryStatedAndAtMost(given(submission), most, field, ofWhat));

    private static DescribedField CornerFigure(string field, Bounds bounds) =>
        new(field, "number", Required: true, Least: bounds.Least, Most: bounds.Most);

    // Every Thing a submission mints derives its identity from this, so two submissions carrying one
    // identifier are one site. Where anybody may post, an identifier anybody could arrive at is a way to
    // write over a submission somebody else made.
    private static void Identifier(string? submissionId)
    {
        if (submissionId is null || Guid.TryParse(submissionId, out _)) return;

        throw new SubmissionError(RefusalCode.IdentifierInvalid,
            "'submissionId' is not a unique identifier: every Thing a submission mints derives its identity "
            + "from it, so it has to be one nobody else could arrive at.",
            Refusal.With(("field", "submissionId")));
    }

    public static void Boundary(IReadOnlyList<BoundaryPoint>? boundary, string field)
    {
        if (boundary is null) return;

        EveryEntryStatedAndAtMost(boundary, MostBoundaryCorners, field, "corners");
        foreach (var corner in boundary)
        {
            Between(corner.Latitude, LatitudeBounds, field);
            Between(corner.Longitude, LongitudeBounds, field);
        }
    }

    // Whoever reviews a submission has to be able to tell the submitter what was decided, and this is the
    // only way back to them. The shape is as far as a form gets on its own: it catches a mistake in the
    // typing, and that somebody reads what is sent there is what verification establishes.
    public static void EmailAddress(string? value, string field)
    {
        if (value is null || CouldBeWrittenTo(value.Trim())) return;

        throw new SubmissionError(RefusalCode.EmailAddressMalformed,
            $"'{field}' is not the shape of an email address: a mailbox, an '@', "
            + "and a host with a dot in it.",
            Refusal.With(("field", field)));
    }

    private static bool CouldBeWrittenTo(string address)
    {
        if (address.Any(char.IsWhiteSpace)) return false;

        var mailboxAndHost = address.Split('@');
        if (mailboxAndHost.Length != 2 || mailboxAndHost[0].Length == 0) return false;

        var labels = mailboxAndHost[1].Split('.');
        return labels.Length >= 2 && labels.All(label => label.Length > 0) && labels[^1].Length >= 2;
    }

    public static void NoLongerThan(string? value, int longest, string field)
    {
        if (value is null || value.Length <= longest) return;

        throw new SubmissionError(RefusalCode.FieldTooLong,
            $"'{field}' is longer than the {longest} characters it holds.",
            Refusal.With(("field", field), ("most", longest)));
    }

    private static void EveryEntryStatedAndAtMost(IReadOnlyCollection<object?>? given, int most, string field, string ofWhat)
    {
        if (given is null) return;

        if (given.Count > most)
            throw new SubmissionError(RefusalCode.FieldTooMany,
                $"'{field}' holds at most {most} {ofWhat}.",
                Refusal.With(("field", field), ("most", most)));

        if (given.Contains(null))
            throw new SubmissionError(RefusalCode.FieldMissing,
                $"'{field}' holds an empty entry: state it or leave it out.",
                Refusal.With(("field", field)));
    }

    private static void Between(double? value, Bounds bounds, string field)
    {
        if (value is null || (value >= bounds.Least && value <= bounds.Most)) return;

        throw new SubmissionError(RefusalCode.FieldOutOfRange,
            $"'{field}' is outside the range it takes, {bounds.Least} to {bounds.Most} {bounds.OfWhat}.",
            Refusal.With(("field", field), ("least", bounds.Least), ("most", bounds.Most)));
    }
}
