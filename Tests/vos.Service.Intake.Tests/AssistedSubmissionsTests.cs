using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using vos.Service.Intake.Services;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Intake.Tests;

public sealed class AssistedSubmissionsTests : IDisposable
{
    private const string Ana = "ana.ferreira@example.pt";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "intake-unsent-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 22, 9, 0, 0, TimeSpan.Zero));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private sealed class WhenAFileCannotBeRemoved : ILogger<UnsentFiles>
    {
        public Action Happens { get; set; } = () => { };

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Happens();
    }

    private static FormFile Added() => new(new MemoryStream([1, 2, 3]), 0, 3, "file", "land.kml")
    {
        Headers = new HeaderDictionary(),
        ContentType = "application/vnd.google-earth.kml+xml",
    };

    private static readonly ChosenSite ASite = new("north field", null, [], 84);

    public static TheoryData<string, Action<AssistedSubmissions, AssistedSubmission, UnsentFile, FakeTimeProvider>> LettingGoOfAFile => new()
    {
        { "its time ends", (_, _, _, clock) => clock.Advance(AssistedSubmissions.ValidFor + TimeSpan.FromMinutes(1)) },
        { "another file takes its place", (assisted, opened, other, _) => assisted.Add(opened.Link, other) },
        {
            "every site is sent", (assisted, opened, _, _) =>
            {
                assisted.Choose(opened.Link, assisted.WithHandle(opened.Handle)!.File!, [ASite]);
                var sending = assisted.BeginSending(opened.Handle)!;
                assisted.EndSending(sending, [.. sending.Submissions.Select(submission => submission with { Sent = true })]);
            }
        },
        {
            "no more can be held", (assisted, _, _, _) =>
            {
                for (var others = 0; others < AssistedSubmissions.MostHeld; others++) assisted.Open(Ana);
            }
        },
    };

    private static bool AnswersAnother(AssistedSubmissions assisted, string handle) =>
        Task.Run(() => assisted.WithHandle(handle)).Wait(Settle.Ceiling);

    [Theory]
    [MemberData(nameof(LettingGoOfAFile))]
    public async Task Nobody_waits_while_a_file_is_removed_and_one_that_could_not_be_is_removed_within_a_minute(
        string when, Action<AssistedSubmissions, AssistedSubmission, UnsentFile, FakeTimeProvider> letGo)
    {
        if (OperatingSystem.IsWindows()) return;
        var log = new WhenAFileCannotBeRemoved();
        var files = new UnsentFiles(_folder, mostBytes: 100, log);
        using var assisted = new AssistedSubmissions(_clock, files);
        var opened = assisted.Open(Ana);
        assisted.Verified(opened.Handle);
        var kept = (await files.KeepAsync(Added(), CancellationToken.None))!;
        var other = (await files.KeepAsync(Added(), CancellationToken.None))!;
        assisted.Add(opened.Link, kept).Should().BeTrue();
        var answeredMeanwhile = new List<bool>();
        log.Happens = () => answeredMeanwhile.Add(AnswersAnother(assisted, opened.Handle));
        var usual = File.GetUnixFileMode(_folder);

        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            letGo(assisted, opened, other, _clock);
        }
        finally
        {
            File.SetUnixFileMode(_folder, usual);
        }

        answeredMeanwhile.Should().NotBeEmpty(when).And.OnlyContain(answered => answered);
        File.Exists(Path.Combine(_folder, kept.StoredAs)).Should().BeTrue();
        _clock.Advance(TimeSpan.FromMinutes(1));
        File.Exists(Path.Combine(_folder, kept.StoredAs)).Should().BeFalse();
    }

    [Fact]
    public async Task A_file_that_arrives_after_its_submission_ended_is_refused_and_removed_at_once()
    {
        var files = new UnsentFiles(_folder, mostBytes: 100, NullLogger<UnsentFiles>.Instance);
        using var assisted = new AssistedSubmissions(_clock, files);
        var opened = assisted.Open(Ana);
        assisted.Verified(opened.Handle);
        var late = (await files.KeepAsync(Added(), CancellationToken.None))!;
        _clock.Advance(AssistedSubmissions.ValidFor);

        assisted.Add(opened.Link, late).Should().BeFalse();

        File.Exists(Path.Combine(_folder, late.StoredAs)).Should().BeFalse();
    }

    [Fact]
    public async Task Sites_chosen_from_a_file_that_another_has_replaced_are_refused()
    {
        var files = new UnsentFiles(_folder, mostBytes: 100, NullLogger<UnsentFiles>.Instance);
        using var assisted = new AssistedSubmissions(_clock, files);
        var opened = assisted.Open(Ana);
        assisted.Verified(opened.Handle);
        var replaced = (await files.KeepAsync(Added(), CancellationToken.None))!;
        var other = (await files.KeepAsync(Added(), CancellationToken.None))!;
        assisted.Add(opened.Link, replaced);
        assisted.Add(opened.Link, other);

        assisted.Choose(opened.Link, replaced, [ASite]).Should().BeFalse();

        assisted.WithHandle(opened.Handle)!.AwaitsAChoiceOfSites.Should().BeTrue();
        assisted.Choose(opened.Link, other, [ASite]).Should().BeTrue();
    }

    [Fact]
    public async Task Sites_chosen_after_the_submission_ended_are_refused()
    {
        var files = new UnsentFiles(_folder, mostBytes: 100, NullLogger<UnsentFiles>.Instance);
        using var assisted = new AssistedSubmissions(_clock, files);
        var untilTheNextRemoval = TimeSpan.FromSeconds(30);
        _clock.Advance(untilTheNextRemoval);
        var opened = assisted.Open(Ana);
        assisted.Verified(opened.Handle);
        var kept = (await files.KeepAsync(Added(), CancellationToken.None))!;
        assisted.Add(opened.Link, kept);
        _clock.Advance(AssistedSubmissions.ValidFor - TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(1));

        assisted.Choose(opened.Link, kept, [ASite]).Should().BeFalse();
    }
}
