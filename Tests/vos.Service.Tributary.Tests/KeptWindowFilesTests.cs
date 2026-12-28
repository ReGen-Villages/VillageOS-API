using FluentAssertions;
using vos.Service.Tributary.Services;
using Xunit;

namespace vos.Service.Tributary.Tests;

public sealed class KeptWindowFilesTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private readonly string _folder = Directory.CreateTempSubdirectory("tributary-kept-windows-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_copy_written_after_a_later_one_does_not_replace_it_on_disk()
    {
        var budget = Guid.NewGuid();
        var files = new KeptWindowFiles(_folder);

        files.Write(new KeptWindow(budget, 2, [Start, Start.AddHours(1)]));
        files.Write(new KeptWindow(budget, 1, [Start]));

        new KeptWindowFiles(_folder).Read(budget).Should().Equal(Start, Start.AddHours(1));
    }
}
