using Microsoft.AspNetCore.Builder;
using Serilog;
using vos.Service.Auth;

namespace vos.Service.Shared.Hosting;

public static class MyceliumSignIn
{
    public static void AddMyceliumSignIn(
        this WebApplicationBuilder builder, string? verificationKey, string? issuer, string? audience)
    {
        if (string.IsNullOrEmpty(verificationKey))
            throw new InvalidOperationException(
                "No VerificationKey is set. Give the service Mycelium's public signing key so it can check each call's token.");

        builder.AddMyceliumTokenAuth(verificationKey, issuer, audience);
        Log.Information("JWT authentication enabled for incoming mycelium requests (issuer={Issuer}, audience={Audience})",
            issuer, audience);
    }
}
