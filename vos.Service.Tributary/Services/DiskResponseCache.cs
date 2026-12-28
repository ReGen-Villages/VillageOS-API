using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace vos.Service.Tributary.Services;

public readonly record struct CachedResponse(byte[] Bytes, string ContentType);

// The on-disk store behind the DiskCache kind. Entries are real files with real
// extensions — a cached tile opens in any viewer — under one directory per endpoint. The
// extension is derived from the media type by a small generic map (media types, not sources);
// a type the map does not know falls back to `.bin` plus a `.meta.json` sidecar carrying the
// exact Content-Type, so nothing is ever unservable. Freshness is judged from the file's
// write time against the caller's TTL.
public sealed class DiskResponseCache
{
    private const string UnknownTypeExtension = "bin";
    private const string SidecarExtension = "meta.json";
    private const string UnfinishedExtension = "new";
    private static readonly int KeyLength = SHA256.HashSizeInBytes * 2;
    private static readonly TimeSpan BetweenClearings = TimeSpan.FromHours(1);

    private readonly string _rootDirectory;
    private readonly long _limitInBytes;
    private readonly TimeProvider _time;

    private readonly Lock _writing = new();
    private readonly Dictionary<string, DateTimeOffset> _lastCleared = [];
    private long? _keptBytes;

    private static readonly Dictionary<string, string> ExtensionByMediaType = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/png"] = "png",
        ["image/jpeg"] = "jpg",
        ["image/webp"] = "webp",
        ["image/tiff"] = "tif",
        ["application/vnd.mapbox-vector-tile"] = "pbf",
        ["application/json"] = "json",
    };

    private static readonly Dictionary<string, string> MediaTypeByExtension =
        ExtensionByMediaType.ToDictionary(entry => entry.Value, entry => entry.Key, StringComparer.OrdinalIgnoreCase);

    public const string LimitSetting = "CacheLimitInBytes";
    public const long DefaultLimitInBytes = 2_000_000_000;

    public static long LimitFrom(IConfiguration configuration)
    {
        var stated = configuration[LimitSetting];
        if (string.IsNullOrWhiteSpace(stated)) return DefaultLimitInBytes;
        return long.TryParse(stated, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) && limit > 0
            ? limit
            : throw new InvalidOperationException($"{LimitSetting} must be a whole number of bytes above nought, and it is '{stated}'.");
    }

    public DiskResponseCache(string rootDirectory, long limitInBytes, TimeProvider time)
    {
        _rootDirectory = rootDirectory;
        _limitInBytes = limitInBytes;
        _time = time;
    }

    // The Accept header is part of the identity: the same address can legitimately answer with
    // different formats, and serving one negotiation's bytes to another would be a lie.
    public static string CacheKey(Uri address, string? acceptHeader) =>
        Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(address.AbsoluteUri + "\n" + (acceptHeader ?? string.Empty)))).ToLowerInvariant();

    public CachedResponse? TryRead(string endpointName, string key, TimeSpan timeToLive)
    {
        var directory = DirectoryFor(endpointName);
        foreach (var extension in MediaTypeByExtension.Keys.Append(UnknownTypeExtension))
        {
            var path = PathOf(directory, key, extension);
            if (!File.Exists(path) || IsPastItsTime(File.GetLastWriteTimeUtc(path), timeToLive)) continue;
            try
            {
                var contentType = MediaTypeByExtension.TryGetValue(extension, out var known)
                    ? known
                    : SidecarContentType(directory, key) ?? "application/octet-stream";
                return new CachedResponse(File.ReadAllBytes(path), contentType);
            }
            catch (FileNotFoundException)
            {
                // A write removed it after it was found, so the answer is no longer kept.
            }
        }
        return null;
    }

    /// <summary>Whether the answer was kept; one too large for the limit is not.</summary>
    public bool Write(string endpointName, string key, byte[] bytes, string contentType, TimeSpan timeToLive)
    {
        if (bytes.Length > _limitInBytes / 10) return false;

        var directory = DirectoryFor(endpointName);
        lock (_writing)
        {
            _keptBytes ??= KeptFiles().Sum(file => file.Length);
            Directory.CreateDirectory(directory);

            if (ExtensionByMediaType.TryGetValue(BareMediaType(contentType), out var extension))
            {
                Put(directory, key, extension, bytes);
                RemoveAllBut(directory, key, extension);
            }
            else
            {
                Put(directory, key, SidecarExtension, JsonSerializer.SerializeToUtf8Bytes(new { contentType }));
                Put(directory, key, UnknownTypeExtension, bytes);
                RemoveAllBut(directory, key, SidecarExtension, UnknownTypeExtension);
            }

            RemoveThosePastTheirTime(directory, timeToLive);
            if (_keptBytes > _limitInBytes) RemoveTheOldest();
            return true;
        }
    }

    // Written beside its place and moved there, so a read gets the whole of the old answer or the whole of the new one.
    // The write time is the store's only clock, so it is stamped from the injected TimeProvider.
    private void Put(string directory, string key, string extension, byte[] bytes)
    {
        var unfinished = PathOf(directory, key, UnfinishedExtension);
        File.WriteAllBytes(unfinished, bytes);
        File.SetLastWriteTimeUtc(unfinished, _time.GetUtcNow().UtcDateTime);

        var replaced = new FileInfo(PathOf(directory, key, extension));
        _keptBytes += bytes.Length - (replaced.Exists ? replaced.Length : 0);
        File.Move(unfinished, replaced.FullName, overwrite: true);
    }

    // A provider can answer one address with another media type later, and the older file could otherwise still be served.
    private void RemoveAllBut(string directory, string key, params string[] extensions)
    {
        foreach (var extension in MediaTypeByExtension.Keys.Append(UnknownTypeExtension).Append(SidecarExtension).Except(extensions))
        {
            var older = new FileInfo(PathOf(directory, key, extension));
            if (older.Exists) Remove(older);
        }
    }

    private void RemoveThosePastTheirTime(string directory, TimeSpan timeToLive)
    {
        var now = _time.GetUtcNow();
        if (_lastCleared.TryGetValue(directory, out var last) && now - last < BetweenClearings) return;
        _lastCleared[directory] = now;

        foreach (var file in KeptFilesIn(new DirectoryInfo(directory)).Where(file => IsPastItsTime(file.LastWriteTimeUtc, timeToLive)).ToList())
            Remove(file);
    }

    private void RemoveTheOldest()
    {
        var answers = KeptFiles()
            .GroupBy(file => Path.Combine(file.DirectoryName!, file.Name[..KeyLength]))
            .OrderBy(answer => answer.Min(file => file.LastWriteTimeUtc));
        foreach (var answer in answers)
        {
            if (_keptBytes <= _limitInBytes / 10 * 9) return;
            foreach (var file in answer) Remove(file);
        }
    }

    private void Remove(FileInfo file)
    {
        _keptBytes -= file.Length;
        file.Delete();
    }

    private IEnumerable<FileInfo> KeptFiles() =>
        Directory.Exists(_rootDirectory) ? new DirectoryInfo(_rootDirectory).EnumerateDirectories().SelectMany(KeptFilesIn) : [];

    // The request budgets' files are under the same root, and a budget's count must outlive any answer.
    private static IEnumerable<FileInfo> KeptFilesIn(DirectoryInfo directory) =>
        directory.EnumerateFiles().Where(file =>
            file.Name.Length > KeyLength && file.Name[KeyLength] == '.' && file.Name[..KeyLength].All(char.IsAsciiHexDigitLower));

    private bool IsPastItsTime(DateTime writtenAt, TimeSpan timeToLive) => _time.GetUtcNow().UtcDateTime - writtenAt > timeToLive;

    private static string PathOf(string directory, string key, string extension) => Path.Combine(directory, key + "." + extension);

    private static string? SidecarContentType(string directory, string key)
    {
        var sidecar = PathOf(directory, key, SidecarExtension);
        if (!File.Exists(sidecar)) return null;
        using var document = JsonDocument.Parse(File.ReadAllBytes(sidecar));
        return document.RootElement.TryGetProperty("contentType", out var value) ? value.GetString() : null;
    }

    private static string BareMediaType(string contentType)
    {
        var separator = contentType.IndexOf(';');
        return (separator >= 0 ? contentType[..separator] : contentType).Trim();
    }

    // The endpoint name comes from the model, so it cannot be trusted as a path: anything that is
    // not a letter, digit, dash or underscore collapses to '_', which keeps the entry one directory
    // under the root whatever the name contains.
    private string DirectoryFor(string endpointName)
    {
        var sanitized = new StringBuilder(endpointName.Length);
        foreach (var character in endpointName)
            sanitized.Append(char.IsAsciiLetterOrDigit(character) || character is '-' or '_' ? character : '_');
        return Path.Combine(_rootDirectory, sanitized.ToString());
    }
}
