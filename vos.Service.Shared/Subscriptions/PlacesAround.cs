namespace vos.Service.Shared.Subscriptions;

public static class PlacesAround
{
    // The places a Thing lies in, then the places those lie in, and so on outward, each place once.
    public static IEnumerable<IReadOnlyList<Guid>> NearestFirst(Guid thing, Func<Guid, IEnumerable<Guid>> placesOf)
    {
        var seen = new HashSet<Guid> { thing };
        List<Guid> places = [.. placesOf(thing).Where(seen.Add)];
        while (places.Count > 0)
        {
            yield return places;
            places = [.. places.SelectMany(placesOf).Where(seen.Add)];
        }
    }
}
