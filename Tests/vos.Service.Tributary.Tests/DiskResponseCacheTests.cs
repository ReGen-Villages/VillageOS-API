using FluentAssertions;
using vos.Service.Tributary.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace vos.Service.Tributary.Tests;

// Unit tests for DiskResponseCache — the on-disk store behind the DiskCache kind.
// Files carry real extensions derived from the media type so a cached tile opens in any
// viewer; unknown types fall back to .bin plus a sidecar carrying the exact Content-Type.
public class DiskResponseCacheTests : IDisposable
{
    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0xFF, 0xFE, 0x00, 0x01 };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "vos-cache-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 8, 18, 12, 0, 0, TimeSpan.Zero));

    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);

    private DiskResponseCache Cache(long limitInBytes = DiskResponseCache.DefaultLimitInBytes) => new(_root, limitInBytes, _clock);

    private static string KeyOf(int number) => DiskResponseCache.CacheKey(new Uri($"https://api.test/{number}"), null);

    private static byte[] Answer(int length) => new byte[length];

    private void WriteOneAMinute(DiskResponseCache cache, string endpointName, int from, int count, int length)
    {
        foreach (var number in Enumerable.Range(from, count))
        {
            cache.Write(endpointName, KeyOf(number), Answer(length), "application/json", OneDay);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }
    }

    private int[] KeptOf(DiskResponseCache cache, string endpointName, int count) =>
        [.. Enumerable.Range(0, count).Where(number => cache.TryRead(endpointName, KeyOf(number), OneDay) is not null)];

    [Fact]
    public void Write_PastTheLimit_RemovesTheOldestUntilNineTenthsOfItAreLeft()
    {
        var cache = Cache(limitInBytes: 1000);

        WriteOneAMinute(cache, "First", 0, 6, length: 100);
        WriteOneAMinute(cache, "Second", 6, 5, length: 100);

        KeptOf(cache, "First", 11).Should().Equal([2, 3, 4, 5], "eleven hundred bytes pass the limit, and nine hundred are kept");
        KeptOf(cache, "Second", 11).Should().Equal([6, 7, 8, 9, 10]);
    }

    [Fact]
    public void Write_AtTheLimit_RemovesNothing()
    {
        var cache = Cache(limitInBytes: 1000);

        WriteOneAMinute(cache, "EP", 0, 10, length: 100);

        KeptOf(cache, "EP", 10).Should().HaveCount(10);
    }

    [Fact]
    public void Write_AfterARestart_CountsWhatWasKeptBefore()
    {
        WriteOneAMinute(Cache(limitInBytes: 1000), "EP", 0, 10, length: 100);
        var restarted = Cache(limitInBytes: 1000);

        WriteOneAMinute(restarted, "EP", 10, 1, length: 100);

        KeptOf(restarted, "EP", 11).Should().Equal(2, 3, 4, 5, 6, 7, 8, 9, 10);
    }

    [Fact]
    public void Write_ReplacingAnAnswer_CountsItOnce()
    {
        var cache = Cache(limitInBytes: 1000);
        WriteOneAMinute(cache, "EP", 0, 5, length: 100);

        for (var again = 0; again < 20; again++) WriteOneAMinute(cache, "EP", 0, 1, length: 100);

        KeptOf(cache, "EP", 5).Should().HaveCount(5);
    }

    [Fact]
    public void Write_AnAnswerLargerThanATenthOfTheLimit_IsNotKept()
    {
        var cache = Cache(limitInBytes: 1000);

        WriteOneAMinute(cache, "EP", 0, 1, length: 101);
        WriteOneAMinute(cache, "EP", 1, 1, length: 100);

        KeptOf(cache, "EP", 2).Should().Equal(1);
    }

    [Fact]
    public void Write_RemovesTheFoldersAnswersPastTheirTime()
    {
        var cache = Cache();
        cache.Write("EP", KeyOf(0), PngBytes, "application/x-lerc", OneDay);
        cache.Write("Other", KeyOf(0), PngBytes, "image/png", OneDay);
        _clock.Advance(OneDay + TimeSpan.FromMinutes(1));

        cache.Write("EP", KeyOf(1), PngBytes, "image/png", OneDay);

        Directory.GetFiles(Path.Combine(_root, "EP")).Select(Path.GetFileName).Should().Equal(KeyOf(1) + ".png");
        Directory.GetFiles(Path.Combine(_root, "Other")).Should().ContainSingle("only the folder written to is cleared");
    }

    [Fact]
    public void Write_LooksForAnswersPastTheirTimeOnceAnHour()
    {
        var cache = Cache();
        var shortLife = TimeSpan.FromMinutes(5);
        cache.Write("EP", KeyOf(0), PngBytes, "image/png", shortLife);
        _clock.Advance(TimeSpan.FromMinutes(59));

        cache.Write("EP", KeyOf(1), PngBytes, "image/png", shortLife);
        Directory.GetFiles(Path.Combine(_root, "EP")).Should().HaveCount(2);

        _clock.Advance(TimeSpan.FromMinutes(1));
        cache.Write("EP", KeyOf(2), PngBytes, "image/png", shortLife);
        Directory.GetFiles(Path.Combine(_root, "EP")).Should().HaveCount(2, "the first is past its time, the second is not");
    }

    [Fact]
    public void Write_NeverRemovesAFileThatIsNotAnAnswer()
    {
        var budgets = Directory.CreateDirectory(Path.Combine(_root, "request-budgets"));
        var keptWindow = Path.Combine(budgets.FullName, Guid.NewGuid() + ".json");
        File.WriteAllBytes(keptWindow, Answer(5000));
        File.SetLastWriteTimeUtc(keptWindow, _clock.GetUtcNow().UtcDateTime - TimeSpan.FromDays(30));
        var cache = Cache(limitInBytes: 1000);

        WriteOneAMinute(cache, "request-budgets", 0, 10, length: 100);

        File.Exists(keptWindow).Should().BeTrue();
        KeptOf(cache, "request-budgets", 10).Should().HaveCount(10, "a file that is not an answer does not count either");
    }

    [Fact]
    public async Task TryRead_WhileTheSameAnswerIsWritten_GetsAWholeAnswer()
    {
        var cache = Cache();
        var whole = Enumerable.Repeat((byte)7, 200_000).ToArray();
        cache.Write("EP", KeyOf(0), whole, "application/json", OneDay);

        var writing = Task.Run(() =>
        {
            for (var again = 0; again < 300; again++) cache.Write("EP", KeyOf(0), whole, "application/json", OneDay);
        });
        var reads = 0;
        while (!writing.IsCompleted)
        {
            cache.TryRead("EP", KeyOf(0), OneDay)!.Value.Bytes.Length.Should().Be(whole.Length);
            reads++;
        }
        await writing;

        reads.Should().BePositive();
    }

    [Theory]
    [InlineData(null, DiskResponseCache.DefaultLimitInBytes)]
    [InlineData("500000", 500_000L)]
    public void LimitFrom_ReadsTheSettingOrTakesTheDefault(string? stated, long expected) =>
        DiskResponseCache.LimitFrom(Settings(stated)).Should().Be(expected);

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("plenty")]
    public void LimitFrom_ASettingThatIsNotAWholeNumberAboveNought_IsRefusedByName(string stated)
    {
        var reading = () => DiskResponseCache.LimitFrom(Settings(stated));

        reading.Should().Throw<InvalidOperationException>().WithMessage($"*{DiskResponseCache.LimitSetting}*");
    }

    private static IConfiguration Settings(string? limit) =>
        new ConfigurationBuilder().AddInMemoryCollection([new(DiskResponseCache.LimitSetting, limit)]).Build();

    [Fact]
    public void CacheKey_SameAddressAndAccept_IsStable()
    {
        var a = DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/1"), "image/webp");
        var b = DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/1"), "image/webp");

        a.Should().Be(b);
        a.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public void CacheKey_DiffersByAddressAndByAccept()
    {
        var baseline = DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/1"), "image/webp");

        DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/2"), "image/webp")
            .Should().NotBe(baseline);
        DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/1"), "image/jpeg")
            .Should().NotBe(baseline);
        DiskResponseCache.CacheKey(new Uri("https://tiles.test/tile/1/0/1"), null)
            .Should().NotBe(baseline);
    }

    [Fact]
    public void WriteThenRead_RoundTripsBytesAndContentType_AsARealExtensionFile()
    {
        var cache = Cache();
        var key = DiskResponseCache.CacheKey(new Uri("https://tiles.test/t"), null);

        cache.Write("WorldImagery", key, PngBytes, "image/png", OneDay);
        var hit = cache.TryRead("WorldImagery", key, TimeSpan.FromMinutes(5));

        hit.Should().NotBeNull();
        hit!.Value.Bytes.Should().Equal(PngBytes);
        hit.Value.ContentType.Should().Be("image/png");
        File.Exists(Path.Combine(_root, "WorldImagery", key + ".png")).Should().BeTrue();
    }

    [Fact]
    public void Write_MediaTypeWithParameters_MapsOnTheBareType()
    {
        var cache = Cache();
        var key = DiskResponseCache.CacheKey(new Uri("https://api.test/data"), null);

        cache.Write("EP", key, PngBytes, "image/jpeg; profile=x", OneDay);
        var hit = cache.TryRead("EP", key, TimeSpan.FromMinutes(5));

        File.Exists(Path.Combine(_root, "EP", key + ".jpg")).Should().BeTrue();
        hit!.Value.ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public void Write_UnknownContentType_FallsBackToBinWithSidecarCarryingTheExactType()
    {
        var cache = Cache();
        var key = DiskResponseCache.CacheKey(new Uri("https://api.test/lerc"), null);

        cache.Write("EP", key, PngBytes, "application/x-lerc", OneDay);
        var hit = cache.TryRead("EP", key, TimeSpan.FromMinutes(5));

        File.Exists(Path.Combine(_root, "EP", key + ".bin")).Should().BeTrue();
        File.Exists(Path.Combine(_root, "EP", key + ".meta.json")).Should().BeTrue();
        hit!.Value.ContentType.Should().Be("application/x-lerc");
    }

    [Fact]
    public void TryRead_PastTimeToLive_MissesAndOverwriteReplacesTheOldExtension()
    {
        var cache = Cache();
        var key = DiskResponseCache.CacheKey(new Uri("https://tiles.test/t"), null);
        cache.Write("EP", key, PngBytes, "image/png", OneDay);

        _clock.Advance(TimeSpan.FromMinutes(10));

        cache.TryRead("EP", key, TimeSpan.FromMinutes(5)).Should().BeNull();

        var fresher = new byte[] { 1, 2, 3 };
        cache.Write("EP", key, fresher, "image/webp", OneDay);
        var hit = cache.TryRead("EP", key, TimeSpan.FromMinutes(5));

        hit!.Value.Bytes.Should().Equal(fresher);
        hit.Value.ContentType.Should().Be("image/webp");
        File.Exists(Path.Combine(_root, "EP", key + ".webp")).Should().BeTrue();
        File.Exists(Path.Combine(_root, "EP", key + ".png")).Should().BeFalse("a rewrite must not leave a stale twin under the old extension");
    }

    [Fact]
    public void TryRead_UnknownKey_Misses()
    {
        Cache().TryRead("EP", new string('0', 64), TimeSpan.FromMinutes(5)).Should().BeNull();
    }

    // A link to a missing file is found but cannot be read, like an answer that a write removes in between.
    [Fact]
    public void TryRead_AnAnswerRemovedAfterItWasFound_Misses()
    {
        var found = Path.Combine(_root, "EP", KeyOf(0) + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(found)!);
        File.CreateSymbolicLink(found, Path.Combine(_root, "removed.json"));
        File.Exists(found).Should().BeTrue("the read must find the answer before it misses it");

        Cache().TryRead("EP", KeyOf(0), OneDay).Should().BeNull();
    }

    [Fact]
    public void EndpointName_WithPathHostileCharacters_IsSanitizedIntoOneDirectory()
    {
        var cache = Cache();
        var key = DiskResponseCache.CacheKey(new Uri("https://api.test/x"), null);

        cache.Write(@"A/B:C..\D", key, PngBytes, "image/png", OneDay);

        Directory.GetDirectories(_root).Should().HaveCount(1,
            "a hostile endpoint name must stay one directory under the root, not traverse out of it");
        cache.TryRead(@"A/B:C..\D", key, TimeSpan.FromMinutes(5)).Should().NotBeNull();
    }
}
