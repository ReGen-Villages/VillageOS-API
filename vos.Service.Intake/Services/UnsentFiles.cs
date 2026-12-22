namespace vos.Service.Intake.Services;

public sealed record UnsentFile(string StoredAs, string FileName, string ContentType, long SizeBytes);

// The files people add for a submission an assistant has not sent yet. The service forgets whose they are when it stops,
// so they are removed when it starts.
public sealed class UnsentFiles(string directory, long mostBytes, ILogger<UnsentFiles> logger)
{
    private readonly Lock _gate = new();
    private long _bytesHeld;

    public async Task<UnsentFile?> KeepAsync(IFormFile added, CancellationToken cancellation)
    {
        Directory.CreateDirectory(directory);
        lock (_gate)
        {
            if (_bytesHeld + added.Length > mostBytes) return null;
            _bytesHeld += added.Length;
        }

        var kept = new UnsentFile(
            Guid.NewGuid().ToString("N"), Path.GetFileName(added.FileName), added.ContentType, added.Length);
        try
        {
            await using var written = File.Create(PathOf(kept));
            await added.CopyToAsync(written, cancellation);
        }
        catch
        {
            Remove(kept);
            throw;
        }
        return kept;
    }

    public Stream Open(UnsentFile kept) => File.OpenRead(PathOf(kept));

    public bool Remove(UnsentFile kept)
    {
        try
        {
            if (File.Exists(PathOf(kept))) File.Delete(PathOf(kept));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            logger.LogError(error, "An unsent file could not be removed: {Reason}", error.Message);
            return false;
        }
        lock (_gate) _bytesHeld -= kept.SizeBytes;
        return true;
    }

    public void RemoveEveryFileOfAnEarlierRun()
    {
        if (!Directory.Exists(directory)) return;

        foreach (var file in Directory.EnumerateFiles(directory).Where(file => Guid.TryParseExact(Path.GetFileName(file), "N", out _)))
            File.Delete(file);
    }

    private string PathOf(UnsentFile kept) => Path.Combine(directory, kept.StoredAs);
}
