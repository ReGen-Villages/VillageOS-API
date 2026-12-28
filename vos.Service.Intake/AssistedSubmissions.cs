using System.Buffers.Text;
using System.Security.Cryptography;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;

namespace vos.Service.Intake;

public enum AssistedState { Waiting, Verified, Ended }

public sealed record ChosenSite(string? Name, int? Part, IReadOnlyList<BoundaryPoint> Boundary, double Hectares);

// Written is kept apart from Sent, so a file that could not be attached is tried again without a second submission.
public sealed record PendingSubmission(
    string Reference, ChosenSite? Site, bool Written = false, bool Sent = false, bool HasNoPlaceForItsFile = false)
{
    public static PendingSubmission For(ChosenSite? site) => new(Guid.NewGuid().ToString(), site);
}

public sealed record AssistedSubmission(string Handle, string Link, string EmailAddress, DateTimeOffset EndsAt, AssistedState State)
{
    public UnsentFile? File { get; init; }
    public IReadOnlyList<PendingSubmission> Submissions { get; init; } = [PendingSubmission.For(null)];
    public bool IsBeingSent { get; init; }

    public bool AwaitsAChoiceOfSites => File is not null && Submissions is [{ Site: null }];
}

// The assistant holds the handle and the person holds the link, so whoever reads the link in the chat cannot send under it.
// Held in memory only: a restart loses them, and the person starts again.
public sealed class AssistedSubmissions : IDisposable
{
    public const string HandleHeaderName = "X-Submission-Handle";
    public const int MostHeld = 1_000;

    public static readonly TimeSpan ValidFor = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan BetweenRemovals = TimeSpan.FromMinutes(1);
    private const int SecretBytes = 32;

    private readonly TimeProvider _time;
    private readonly UnsentFiles _files;
    private readonly ITimer _removals;
    private readonly Dictionary<string, AssistedSubmission> _byHandle = [];
    private readonly Dictionary<string, string> _handleOfLink = [];
    // Removed outside the lock, which every request to this service takes.
    private readonly List<UnsentFile> _filesToRemove = [];
    private readonly Lock _gate = new();

    public AssistedSubmissions(TimeProvider time, UnsentFiles files)
    {
        _time = time;
        _files = files;
        _removals = time.CreateTimer(_ => LetGoOfTheEnded(), null, BetweenRemovals, BetweenRemovals);
    }

    public AssistedSubmission Open(string emailAddress)
    {
        var now = _time.GetUtcNow();
        var opened = new AssistedSubmission(Secret(), Secret(), emailAddress, now + ValidFor, AssistedState.Waiting);
        lock (_gate)
        {
            MakeRoom(now);
            _byHandle[opened.Handle] = opened;
            _handleOfLink[opened.Link] = opened.Handle;
        }
        RemoveFiles();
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
            return _handleOfLink.TryGetValue(link, out var handle)
                   && AsItStands(_byHandle[handle]) is
                       { State: not AssistedState.Ended, IsBeingSent: false, Submissions: [{ Site: null, Written: false }] } held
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

    public bool Add(string link, UnsentFile file)
    {
        AssistedSubmission? open;
        lock (_gate)
        {
            open = OpenAt(link);
            if (open is not null) _byHandle[open.Handle] = open with { File = file };
            if ((open is null ? file : open.File) is { } unused) _filesToRemove.Add(unused);
        }
        RemoveFiles();
        return open is not null;
    }

    // The sites were read from one file, so a choice made after another file took its place is refused.
    public bool Choose(string link, UnsentFile readFrom, IReadOnlyList<ChosenSite> sites)
    {
        lock (_gate)
        {
            if (OpenAt(link) is not { } held || held.File != readFrom) return false;
            _byHandle[held.Handle] = held with { Submissions = [.. sites.Select(PendingSubmission.For)] };
            return true;
        }
    }

    public AssistedSubmission? BeginSending(string handle)
    {
        lock (_gate)
        {
            if (WithHandle(handle) is not { State: AssistedState.Verified, IsBeingSent: false, AwaitsAChoiceOfSites: false } held)
                return null;
            return _byHandle[handle] = held with { IsBeingSent = true };
        }
    }

    // A sending reads the file, so a handle that ended or was dropped meanwhile leaves its file to be removed here.
    public void EndSending(AssistedSubmission sending, IReadOnlyList<PendingSubmission> submissions)
    {
        lock (_gate)
        {
            var isHeld = _byHandle.ContainsKey(sending.Handle);
            var isOver = !isHeld || _time.GetUtcNow() >= sending.EndsAt || submissions.All(submission => submission.Sent);
            if (isOver && sending.File is { } file) _filesToRemove.Add(file);
            if (isHeld)
                _byHandle[sending.Handle] = sending with
                {
                    Submissions = submissions,
                    IsBeingSent = false,
                    File = isOver ? null : sending.File,
                };
        }
        RemoveFiles();
    }

    public void Dispose() => _removals.Dispose();

    private AssistedSubmission AsItStands(AssistedSubmission held) =>
        _time.GetUtcNow() >= held.EndsAt ? held with { State = AssistedState.Ended } : held;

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
        if (held is { File: { } file, IsBeingSent: false }) _filesToRemove.Add(file);
    }

    private void LetGoOfTheEnded()
    {
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            foreach (var ended in _byHandle.Values
                         .Where(held => held is { Submissions.Count: > 0, IsBeingSent: false } && now >= held.EndsAt).ToList())
            {
                if (ended.File is { } file) _filesToRemove.Add(file);
                _byHandle[ended.Handle] = ended with { File = null, Submissions = [] };
            }
        }
        RemoveFiles();
    }

    // A file that cannot be removed stays listed, so the next minute tries again.
    private void RemoveFiles()
    {
        UnsentFile[] files;
        lock (_gate)
        {
            files = [.. _filesToRemove];
            _filesToRemove.Clear();
        }
        var remaining = files.Where(file => !_files.Remove(file)).ToList();
        lock (_gate) _filesToRemove.AddRange(remaining);
    }

    private static string Secret() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(SecretBytes));
}
