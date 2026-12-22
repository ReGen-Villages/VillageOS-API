using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using vos.Service.Intake.Services;
using Xunit;

namespace vos.Service.Intake.Tests;

public sealed class UnsentFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "intake-unsent-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private UnsentFiles Holding(long mostBytes) => new(_folder, mostBytes, NullLogger<UnsentFiles>.Instance);

    private static FormFile Added(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "land.kml")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/vnd.google-earth.kml+xml",
        };
    }

    [Fact]
    public async Task A_file_that_is_already_gone_gives_its_room_back()
    {
        var files = Holding(mostBytes: 4);
        var kept = await files.KeepAsync(Added("land"), CancellationToken.None);
        Directory.Delete(_folder, recursive: true);

        files.Remove(kept!).Should().BeTrue();

        (await files.KeepAsync(Added("land"), CancellationToken.None)).Should().NotBeNull();
    }

    [Fact]
    public async Task A_file_that_cannot_be_removed_keeps_its_room_and_is_removed_when_asked_again()
    {
        if (OperatingSystem.IsWindows()) return;
        var files = Holding(mostBytes: 4);
        var kept = await files.KeepAsync(Added("land"), CancellationToken.None);
        var usual = File.GetUnixFileMode(_folder);

        File.SetUnixFileMode(_folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            files.Remove(kept!).Should().BeFalse();
        }
        finally
        {
            File.SetUnixFileMode(_folder, usual);
        }
        (await files.KeepAsync(Added("land"), CancellationToken.None)).Should().BeNull();

        files.Remove(kept!).Should().BeTrue();
        Directory.GetFiles(_folder).Should().BeEmpty();
    }

    [Fact]
    public async Task A_file_whose_writing_is_stopped_leaves_nothing_and_takes_no_room()
    {
        var files = Holding(mostBytes: 4);

        await files.Awaiting(it => it.KeepAsync(Added("land"), new CancellationToken(canceled: true)))
            .Should().ThrowAsync<OperationCanceledException>();

        Directory.GetFiles(_folder).Should().BeEmpty();
        (await files.KeepAsync(Added("land"), CancellationToken.None)).Should().NotBeNull();
    }
}
