using System.Diagnostics;
using vos.Tests.Shared;

namespace vos.Pages.Tests;

public class HowLongAPageReadWaitsTests
{
    private const int Rounds = 20;

    [MeasuredInALockTurnFact]
    public async Task The_wait_of_a_page_read_while_another_persons_page_read_is_running_is_measured()
    {
        using var reader = new PageReader();
        await ReadAsync(reader, HandBuiltModel.AsenReservoirId);

        var alone = Stopwatch.StartNew();
        for (var round = 0; round < Rounds; round++)
            await ReadAsync(reader, HandBuiltModel.AsenReservoirId);
        alone.Stop();

        var behindAnother = TimeSpan.Zero;
        for (var round = 0; round < Rounds; round++)
        {
            var running = ReadAsync(reader, HandBuiltModel.AsenReservoirId);
            var asked = Stopwatch.StartNew();
            await ReadAsync(reader, HandBuiltModel.OstraReservoirId);
            behindAnother += asked.Elapsed;
            await running;
        }

        MeasuredInALockTurnFactAttribute.Write(
            $"MEASURED page read: {alone.Elapsed.TotalMilliseconds / Rounds:0.0} ms alone, "
            + $"{behindAnother.TotalMilliseconds / Rounds:0.0} ms when asked while another person's read runs, "
            + "both answered from memory so neither waits on the broker");
    }

    private static Task<IReadOnlyList<string>> ReadAsync(PageReader reader, string scope) =>
        reader.ReadPageAsync(HandBuiltModel.ReservoirLevelsPageId, [scope], "en", new ReadsAnsweredFromMemory(), CancellationToken.None);
}
