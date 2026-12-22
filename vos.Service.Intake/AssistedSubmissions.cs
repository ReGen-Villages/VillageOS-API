using System.Buffers.Text;
using System.Security.Cryptography;

namespace vos.Service.Intake;

public enum AssistedState { Waiting, Verified, Ended }

public sealed record AssistedSubmission(string Handle, string Link, string EmailAddress, DateTimeOffset EndsAt, AssistedState State);

// The assistant holds the handle and the person holds the link, so whoever reads the link in the chat cannot send under it.
// Held in memory only: a restart loses them, and the person starts again.
public sealed class AssistedSubmissions(TimeProvider time)
{
    public const string HandleHeaderName = "X-Submission-Handle";
    public const int MostHeld = 1_000;

    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    private const int SecretBytes = 32;

    private readonly Dictionary<string, AssistedSubmission> _byHandle = [];
    private readonly Dictionary<string, string> _handleOfLink = [];
    private readonly Lock _gate = new();

    public AssistedSubmission Open(string emailAddress)
    {
        var now = time.GetUtcNow();
        var opened = new AssistedSubmission(Secret(), Secret(), emailAddress, now + ValidFor, AssistedState.Waiting);
        lock (_gate)
        {
            MakeRoom(now);
            _byHandle[opened.Handle] = opened;
            _handleOfLink[opened.Link] = opened.Handle;
        }
        return opened;
    }

    public AssistedSubmission? WithHandle(string? handle)
    {
        lock (_gate)
            return handle is not null && _byHandle.TryGetValue(handle, out var held) ? AsItStands(held) : null;
    }

    public AssistedSubmission? OpenAt(string link)
    {
        lock (_gate)
            return _handleOfLink.TryGetValue(link, out var handle) && AsItStands(_byHandle[handle]) is { State: not AssistedState.Ended } held
                ? held
                : null;
    }

    public void Verified(string handle)
    {
        lock (_gate)
        {
            if (_byHandle.TryGetValue(handle, out var held)) _byHandle[handle] = held with { State = AssistedState.Verified };
        }
    }

    private AssistedSubmission AsItStands(AssistedSubmission held) =>
        time.GetUtcNow() >= held.EndsAt ? held with { State = AssistedState.Ended } : held;

    private void MakeRoom(DateTimeOffset now)
    {
        if (_byHandle.Count < MostHeld) return;

        foreach (var ended in _byHandle.Values.Where(held => now >= held.EndsAt).ToList()) Drop(ended);
        while (_byHandle.Count >= MostHeld) Drop(_byHandle.Values.MinBy(held => held.EndsAt)!);
    }

    private void Drop(AssistedSubmission held)
    {
        _byHandle.Remove(held.Handle);
        _handleOfLink.Remove(held.Link);
    }

    private static string Secret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretBytes));
}
