using vos.Service.Forage.Helpers;
using vos.Service.Shared.DagNode;

namespace vos.Service.Forage.Services;

// Works out which administrative division a site stands in, before the run fetches anything.
//
// Every route the hazard portal serves takes a division code, and none takes coordinates, so a site
// reaching no Place that carries one has every grading refused before the provider is contacted. The
// portal's own search takes a name, and answers every division of that name in every country, so the
// choosing takes the site's country — which a reshape expression cannot see and the provider cannot be
// asked to filter by. That is why this is a step in the run rather than seed data.
//
// It writes what it settled on onto the site and addresses this run's calls with it, so a site is graded
// on the run that resolved its division rather than the one after.
public sealed class DivisionResolver
{
    private readonly IEndpointBodyReader _reader;
    private readonly ICoverageWriter _writer;
    private readonly ILogger<DivisionResolver> _logger;

    public DivisionResolver(
        IEndpointBodyReader reader, ICoverageWriter writer, ILogger<DivisionResolver> logger)
    {
        _reader = reader;
        _writer = writer;
        _logger = logger;
    }

    public async Task<SiteRegion> RegionAsync(
        Guid siteId, SiteCoverage coverage, PassedOnRequestDeadline deadline, CancellationToken cancellationToken)
    {
        if (coverage.Lookup is not { } lookup)
        {
            _logger.LogInformation(
                "The model declares no division lookup, so site {SiteId} is addressed with whatever division "
                + "its Places carry", siteId);
            return SiteRegion.NothingToWorkOut;
        }

        // A project that coded its own Place decides. The site's own value and its Places' are already
        // layered here, so anything the model supplies keeps a run from resolving over it — and from
        // calling two providers on every run for a site that needs neither.
        if (coverage.Address.ContainsKey(lookup.CodeProperty)) return SiteRegion.NothingToWorkOut;

        var located = await _reader.ReadAsync(lookup.AreaNameEndpoint, coverage.Address, deadline.TimeLeft, cancellationToken);
        if (located is not EndpointReply.Answered geocoded)
            return SiteRegion.NotWorkedOut(((EndpointReply.Refused)located).Reason);

        if (HazardDivision.PositionIn(geocoded.Body) is not { } position)
        {
            _logger.LogWarning(
                "The area-name lookup answered nothing site {SiteId} can be searched by; no division is "
                + "resolved", siteId);
            return SiteRegion.NotWorkedOut($"{lookup.AreaNameEndpoint} named no country at the site's position.");
        }

        var (supplied, notRelated) = await RelateToCodedPlaceAsync(siteId, coverage, lookup, position, cancellationToken);
        if (supplied is not null) return new SiteRegion(supplied);

        if (position.AreaNames.Count == 0)
        {
            _logger.LogInformation(
                "The area-name lookup answered no county or state for site {SiteId}, so the hazard portal is not "
                + "searched and the site keeps no division code", siteId);
            return notRelated is null
                ? SiteRegion.NoneMatches($"{lookup.AreaNameEndpoint} named no county or state in {position.Country} to search a division by.")
                : SiteRegion.NotWorkedOut(notRelated);
        }

        var (localNames, notNamedLocally) = await LocalAreaNamesAsync(siteId, coverage, lookup, deadline, cancellationToken);
        var terms = HazardDivision.SearchTermsFor(position.AreaNames, localNames);

        foreach (var term in terms)
        {
            var searched = new Dictionary<string, string>(coverage.Address, StringComparer.OrdinalIgnoreCase)
            {
                [lookup.SearchAreaNameParameter] = term,
            };

            // A refused search is not a name the portal holds nothing for, so a coarser name is not asked
            // for: the run leaves the division unresolved and is driven again.
            var found = await _reader.ReadAsync(lookup.SearchEndpoint, searched, deadline.TimeLeft, cancellationToken);
            if (found is not EndpointReply.Answered answered)
                return SiteRegion.NotWorkedOut(((EndpointReply.Refused)found).Reason);
            if (!HazardDivision.ListsDivisions(answered.Body))
                return SiteRegion.NotWorkedOut($"{lookup.SearchEndpoint} gave an answer that cannot be read as a list of divisions.");

            if (HazardDivision.FinestIn(HazardDivision.DivisionsIn(answered.Body), position.Country, term)
                is not { } division)
                continue;

            return await WriteAsync(siteId, lookup, division, cancellationToken);
        }

        // Logged rather than left as an empty hazards table: the portal holds no division of any
        // name this site's position gave, in this site's country.
        _logger.LogInformation(
            "The hazard portal holds no division in {Country} named {Terms}, so site {SiteId} keeps no "
            + "division code", position.Country, string.Join(", ", terms), siteId);

        // A lookup that failed on the way could have found the division, so the search is not settled.
        return (notRelated ?? notNamedLocally) is { } gap
            ? SiteRegion.NotWorkedOut(gap)
            : SiteRegion.NoneMatches(
                $"{lookup.SearchEndpoint} holds no single division in {position.Country} named {string.Join(", ", terms)}.");
    }

    // The names the portal holds a division under, where the model declares the call that answers them.
    // Empty, with the reason, where it was refused or answered nothing: the English names are still worth searching,
    // and a run stopped for a lookup it could do without would grade no Portuguese site for a Polish gap.
    private async Task<(IReadOnlyList<string> Names, string? Gap)> LocalAreaNamesAsync(
        Guid siteId, SiteCoverage coverage, DivisionLookup lookup, PassedOnRequestDeadline deadline,
        CancellationToken cancellationToken)
    {
        if (lookup.LocalAreaNameEndpoint is not { } endpoint) return ([], null);

        var reply = await _reader.ReadAsync(endpoint, coverage.Address, deadline.TimeLeft, cancellationToken);
        if (reply is EndpointReply.Answered answered && HazardDivision.PositionIn(answered.Body) is { } local)
            return (local.AreaNames, null);

        _logger.LogInformation(
            "The local area-name lookup answered nothing site {SiteId} can be searched by; the English "
            + "names alone are searched", siteId);
        return ([], (reply as EndpointReply.Refused)?.Reason ?? $"{endpoint} named no country at the site's position.");
    }

    // By the standard's code the geocoder answers beside the names, because a name matches in one
    // provider's language and not the other's. The finest code first: a region's Place says more about
    // the site than its country's. A Place carrying no division is still related, since the next run
    // reads its values through the relationship, and the search goes on. After a refused relationship too, because
    // the search can still grade the site.
    private async Task<(IReadOnlyDictionary<string, string>? Supplied, string? Gap)> RelateToCodedPlaceAsync(
        Guid siteId, SiteCoverage coverage, DivisionLookup lookup, GeocodedPosition position,
        CancellationToken cancellationToken)
    {
        if (coverage.CodedPlaces is not { } coded) return (null, null);

        foreach (var code in position.StandardCodes)
        {
            var carrying = coded.Places
                .Where(place => string.Equals(place.Code, code, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (carrying.Count == 0) continue;

            // Two Places claiming one code cannot both be where the site is, and relating it to either would
            // be a guess that reads exactly like a right answer.
            if (carrying.Count > 1)
            {
                _logger.LogWarning(
                    "Places {Places} all carry the code {Code}, so site {SiteId} is related to none of them",
                    string.Join(", ", carrying.Select(place => place.Name)), code, siteId);
                continue;
            }

            var place = carrying[0];
            if (!place.SiteIsIn
                && !await _writer.RelateAsync(siteId, coded.NestingPredicateId, place.Id, cancellationToken))
            {
                _logger.LogError(
                    "Site {SiteId} stands in {Place} by the code {Code}, and the relationship could not be "
                    + "written; the portal is searched instead", siteId, place.Name, code);
                return (null, $"The site could not be related to {place.Name}.");
            }

            if (!place.SiteIsIn)
                _logger.LogInformation("Site {SiteId} stands in {Place}, by the code {Code}", siteId, place.Name, code);

            if (!place.Values.TryGetValue(lookup.CodeProperty, out var division)) return (null, null);

            return (new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [lookup.CodeProperty] = division,
                [lookup.NameProperty] = place.Values.GetValueOrDefault(lookup.NameProperty, place.Name),
            }, null);
        }

        return (null, null);
    }

    // The code first, because it is what addresses a grading. A name written beside a code that would not
    // go would read on the page as a division the gradings never came from.
    private async Task<SiteRegion> WriteAsync(
        Guid siteId, DivisionLookup lookup, PortalDivision division, CancellationToken cancellationToken)
    {
        if (!await _writer.WriteFactAsync(siteId, lookup.CodeProperty, division.Code, cancellationToken))
        {
            _logger.LogError(
                "Site {SiteId} stands in {Division}, and the code could not be written onto it; the "
                + "gradings stay outstanding and the next run resolves it again", siteId, division.FullName);
            return SiteRegion.NotWorkedOut($"The site stands in {division.FullName}, and the division's code could not be written onto it.");
        }

        // Not retried: the code is written, so every later run skips the lookup and the label stays
        // missing. Calling two providers again on every run for a label, while the gradings are already
        // right and traceable by the code, would cost more than the gap.
        if (!await _writer.WriteFactAsync(siteId, lookup.NameProperty, division.FullName, cancellationToken))
            _logger.LogWarning(
                "Site {SiteId} is graded at division {Code} and its name could not be written, so nothing "
                + "beside a grade says which division it is for", siteId, division.Code);

        _logger.LogInformation("Site {SiteId} stands in {Division}, graded at {Code}",
            siteId, division.FullName, division.Code);

        return new SiteRegion(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [lookup.CodeProperty] = division.Code,
            [lookup.NameProperty] = division.FullName,
        });
    }
}
