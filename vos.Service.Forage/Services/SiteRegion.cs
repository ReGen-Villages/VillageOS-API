namespace vos.Service.Forage.Services;

// The division values worked out for a site, empty where none were, and why none were where the site needed them.
public sealed record SiteRegion(IReadOnlyDictionary<string, string> Values, MissingDivision? Missing = null)
{
    public static readonly SiteRegion NothingToWorkOut = new(new Dictionary<string, string>());

    public static SiteRegion NotWorkedOut(string reason) => new(NothingToWorkOut.Values, new MissingDivision(reason, IsSettled: false));

    public static SiteRegion NoneMatches(string reason) => new(NothingToWorkOut.Values, new MissingDivision(reason, IsSettled: true));
}

// IsSettled where the lookups were answered and asking them again would be answered the same.
public sealed record MissingDivision(string Reason, bool IsSettled);
