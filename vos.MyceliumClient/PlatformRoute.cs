namespace vos.PlatformClient;

public static class PlatformRoute
{
    private const string Root = "/api/";

    public static Uri AddressOf(string myceliumUrl, string path)
    {
        var route = path.Split('?', 2)[0];
        if (!route.StartsWith(Root, StringComparison.Ordinal)
            || route.Contains('\\')
            || route.Split('/').Skip(1).Select(Uri.UnescapeDataString).Any(StepsOutOfItsPlace))
            throw NotARoute(path);

        var address = new Uri(myceliumUrl.TrimEnd('/') + path);
        // Checked again once built, because the request carries the model's token wherever the address leads.
        return address.AbsolutePath.StartsWith(Root, StringComparison.Ordinal) ? address : throw NotARoute(path);
    }

    // For a route that takes the rest of the path as one value, so a slash in the text reaches the platform as a slash.
    public static string CatchAll(string text) => string.Join('/', text.Split('/').Select(Uri.EscapeDataString));

    // Lets a caller refuse the text before it sends any other request, with the words AddressOf would refuse it with.
    public static void RefuseACatchAllOutOfPlace(string text)
    {
        if (text.Split('/').Any(StepsOutOfItsPlace)) throw NotARoute(text);
    }

    // The steps .NET's Uri removes from an http address, as the address standard removes its dot segments.
    internal static bool IsRemovedFromAnAddress(string step) => step is "." or "..";

    private static bool StepsOutOfItsPlace(string segment) =>
        segment is "" || IsRemovedFromAnAddress(segment) || segment.Contains('/') || segment.Contains('\\');

    private static ArgumentException NotARoute(string path) =>
        new($"'{path}' is not a path to one of the platform's routes, which begin {Root}, take no step up the path and leave no step of it empty.", nameof(path));
}
