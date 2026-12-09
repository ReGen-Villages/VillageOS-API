namespace vos.Hypha;

public enum HyphaTransport
{
    Local,
    Https,
}

public sealed record HyphaSettings(HyphaTransport Transport, string? HyphaUrl, int HeldCallers)
{
    public const int DefaultHeldCallers = 1000;

    public static HyphaSettings Parse(string[] args, Func<string, string?> environment) =>
        new(HyphaTransport.Local, null, DefaultHeldCallers);
}
