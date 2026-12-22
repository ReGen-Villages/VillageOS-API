namespace vos.Hypha;

public enum HyphaTransport
{
    Local,
    Https,
}

public sealed record HyphaSettings(
    HyphaTransport Transport, string? HyphaUrl, string? SignInServerUrl, int HeldCallers, string? IntakeUrl, string? PublicFormUrl)
{
    public const int DefaultHeldCallers = 1000;

    private const string TransportArgument = "--transport=";
    private const string HyphaUrlArgument = "--hypha-url=";
    private const string HyphaUrlVariable = "VOS_HYPHA_URL";
    private const string SignInServerUrlArgument = "--sign-in-server-url=";
    private const string SignInServerUrlVariable = "VOS_SIGN_IN_SERVER_URL";
    private const string HeldCallersVariable = "VOS_HYPHA_HELD_CALLERS";
    private const string IntakeUrlArgument = "--intake-url=";
    private const string IntakeUrlVariable = "VOS_INTAKE_URL";
    private const string PublicFormUrlArgument = "--public-form-url=";
    private const string PublicFormUrlVariable = "VOS_PUBLIC_FORM_URL";

    public static HyphaSettings Parse(string[] args, Func<string, string?> environment)
    {
        var transport = ArgumentValue(args, TransportArgument) == "http" ? HyphaTransport.Https : HyphaTransport.Local;
        var hyphaUrl = ArgumentValue(args, HyphaUrlArgument) ?? NonEmpty(environment(HyphaUrlVariable));
        if (transport == HyphaTransport.Https && hyphaUrl is null)
            throw new ArgumentException(
                $"Hypha answers over HTTPS only at its own address: set {HyphaUrlVariable} or {HyphaUrlArgument}.");

        var signInServerUrl = ArgumentValue(args, SignInServerUrlArgument) ?? NonEmpty(environment(SignInServerUrlVariable));
        if (transport == HyphaTransport.Https && signInServerUrl is null)
            throw new ArgumentException(
                $"Hypha over HTTPS names the public address where a chat application signs in: set {SignInServerUrlVariable} or {SignInServerUrlArgument}.");

        return new HyphaSettings(
            transport, hyphaUrl, signInServerUrl, HeldCallersIn(environment(HeldCallersVariable)),
            ArgumentValue(args, IntakeUrlArgument) ?? NonEmpty(environment(IntakeUrlVariable)),
            ArgumentValue(args, PublicFormUrlArgument) ?? NonEmpty(environment(PublicFormUrlVariable)));
    }

    private static int HeldCallersIn(string? set) =>
        NonEmpty(set) is not { } value ? DefaultHeldCallers
        : int.TryParse(value, out var held) && held > 0 ? held
        : throw new ArgumentException($"{HeldCallersVariable} must be a positive whole number; it is '{value}'.");

    private static string? ArgumentValue(string[] args, string prefix) =>
        args.Where(arg => arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(arg => arg[prefix.Length..])
            .LastOrDefault();

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
