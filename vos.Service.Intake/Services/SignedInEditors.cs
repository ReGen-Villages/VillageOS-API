using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using vos.Service.Shared;

namespace vos.Service.Intake.Services;

public enum SignInVerdict { MayChange, MayNotChange, NotSignedIn, Unreachable }

public sealed class SignedInEditors(PlatformCallers callers, IntakeMyceliumClient mycelium, TimeProvider time)
{
    private sealed record Accepted(string Account, DateTimeOffset ExpiresAt);

    // By digest, so a token is not kept in memory after its request.
    private readonly ConcurrentDictionary<string, Accepted> _accepted = new(StringComparer.Ordinal);

    public async Task<SignInVerdict> CheckAsync(string? token, CancellationToken cancellation)
    {
        if (string.IsNullOrEmpty(token)) return SignInVerdict.NotSignedIn;

        var (verdict, holder) = await callers.CheckAsync(token, cancellation);
        if (verdict == CallerVerdict.Unreachable) return SignInVerdict.Unreachable;
        if (holder is not { Kind: TokenHolderKind.Person })
        {
            _accepted.TryRemove(DigestOf(token), out _);
            return SignInVerdict.NotSignedIn;
        }

        Remember(token, holder);
        if (ModelScopedBearer.Read(await mycelium.GetTokenAsync()) is not { } served) return SignInVerdict.Unreachable;
        return holder.ModelId == served.ModelId && holder.Role is "admin" or "editor"
            ? SignInVerdict.MayChange
            : SignInVerdict.MayNotChange;
    }

    // Null until the platform has accepted the token, because anyone can write a name into a token of their own.
    public string? AccountOf(string? token) =>
        !string.IsNullOrEmpty(token) && _accepted.TryGetValue(DigestOf(token), out var accepted) && accepted.ExpiresAt > time.GetUtcNow()
            ? accepted.Account
            : null;

    private void Remember(string token, TokenHolder holder)
    {
        if (ModelScopedBearer.Read(token) is not { } bearer) return;

        var now = time.GetUtcNow();
        foreach (var (digest, accepted) in _accepted)
            if (accepted.ExpiresAt <= now) _accepted.TryRemove(digest, out _);
        _accepted[DigestOf(token)] = new Accepted($"{bearer.ModelId}:{holder.Name}", bearer.ExpiresAt);
    }

    private static string DigestOf(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
