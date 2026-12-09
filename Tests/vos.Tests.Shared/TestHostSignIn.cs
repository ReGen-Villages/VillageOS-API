using System.Diagnostics;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;

namespace vos.Tests.Shared;

// A daemon refuses to start without a key and no setting may switch that off, so each test host makes its own.
public sealed class TestHostSignIn
{
    public const string Issuer = "VillageOS";
    public const string Audience = "service-under-test";

    private readonly MyceliumSigner _mycelium = new();

    public string VerificationKey => _mycelium.VerificationKey;

    public void AddSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("VerificationKey", VerificationKey);
        builder.UseSetting("Issuer", Issuer);
        builder.UseSetting("Audience", Audience);
    }

    public void AddTo(ProcessStartInfo start)
    {
        start.Environment["VerificationKey"] = VerificationKey;
        start.ArgumentList.Add($"--issuer={Issuer}");
        start.ArgumentList.Add($"--audience={Audience}");
    }

    public string Token() => _mycelium.Token(Issuer, Audience);

    public void SignIn(HttpClient client) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token());

    public static HttpResponseMessage SwappedToken() => TokenRoute.Granted(TestTokens.For(Guid.Empty));
}
