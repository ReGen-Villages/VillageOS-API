using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using vos.Tests.Shared;
using Xunit;

namespace vos.Service.Delta.Tests;

public class ServiceLoggingTests
{
    private const string StartLine = "VillageOS Delta Service";

    [Fact]
    public async Task A_service_under_Testing_prints_what_it_logs_to_standard_output()
    {
        var delta = Start(DeltaStart("Testing", UnusedPort()));
        try
        {
            await UntilOrItExits(delta, () => delta.PrintedItsStartLine, "Delta prints its start line");
        }
        finally
        {
            Stop(delta);
        }
    }

    [Fact]
    public async Task A_folder_given_at_launch_receives_the_log_file()
    {
        var folder = Directory.CreateTempSubdirectory("delta-logs-");
        var delta = Start(DeltaStart("Development", UnusedPort(), $"--logDirectory={folder.FullName}"));
        try
        {
            await UntilTheLogIsWritten(delta, folder);
        }
        finally
        {
            Stop(delta);
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Bug8796_A_service_given_only_the_environment_the_broker_passes_writes_its_log_file()
    {
        var folder = Directory.CreateTempSubdirectory("delta-logs-");
        var start = DeltaStart("Development", UnusedPort(), $"--logDirectory={folder.FullName}");
        KeepOnlyWhatTheBrokerPasses(start.Environment);
        var delta = Start(start);
        try
        {
            await UntilTheLogIsWritten(delta, folder);
        }
        finally
        {
            Stop(delta);
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Bug8796_A_service_whose_log_file_cannot_be_opened_says_so_on_standard_error()
    {
        var notAFolder = new FileInfo(Path.Combine(Path.GetTempPath(), $"delta-logs-{Guid.NewGuid():N}"));
        using (notAFolder.Create()) { }
        var delta = Start(DeltaStart("Development", UnusedPort(), $"--logDirectory={notAFolder.FullName}"));
        try
        {
            await UntilOrItExits(delta, () => delta.SaidOnStandardError(notAFolder.FullName),
                "Delta says on standard error that it cannot open its log file");
        }
        finally
        {
            Stop(delta);
            notAFolder.Delete();
        }
    }

    // A copy of the broker's own list of the names it passes a service, which this repository cannot reference.
    private static void KeepOnlyWhatTheBrokerPasses(IDictionary<string, string?> environment)
    {
        string[] passed = ["PATH", "HOME", "LANG", "LANGUAGE", "ASPNETCORE_ENVIRONMENT", "DOTNET_ROOT"];
        foreach (var name in environment.Keys
                     .Where(name => !passed.Contains(name) && !name.StartsWith("LC_", StringComparison.Ordinal)).ToList())
            environment.Remove(name);
    }

    [Fact]
    public async Task Bug8414_A_service_that_exits_before_writing_its_log_fails_the_wait_at_once_and_says_how_it_exited()
    {
        var folder = Directory.CreateTempSubdirectory("delta-logs-");
        var delta = Start(DeltaStart("Development", port: 0, $"--logDirectory={folder.FullName}"));
        try
        {
            var failure = await Assert.ThrowsAnyAsync<Exception>(() => UntilTheLogIsWritten(delta, folder));
            var startedToWaitEnded = DateTime.Now - delta.StartedAt;
            var startedToExited = delta.Service.ExitTime - delta.StartedAt;

            Assert.True(TheWaitEndedWhenItExited(startedToExited, startedToWaitEnded),
                $"the wait ended {(startedToWaitEnded - startedToExited).TotalSeconds:0.#} seconds after Delta exited, not when it exited");
            Assert.Contains("exited with code 1", failure.Message);
        }
        finally
        {
            Stop(delta);
            folder.Delete(recursive: true);
        }
    }

    public static TheoryData<double, double, bool> WaitsAndWhetherTheyEndedWhenDeltaExited() => new()
    {
        { 16.85, 16.9, true },
        { 0.1, 0.2, true },
        { 0.1, 30, false },
    };

    [Theory]
    [MemberData(nameof(WaitsAndWhetherTheyEndedWhenDeltaExited))]
    public void Bug10465_A_wait_ends_when_Delta_exited_however_long_Delta_took_to_start(
        double secondsToExit, double secondsToWaitEnd, bool endedWhenItExited)
    {
        Assert.Equal(endedWhenItExited,
            TheWaitEndedWhenItExited(TimeSpan.FromSeconds(secondsToExit), TimeSpan.FromSeconds(secondsToWaitEnd)));
    }

    private static bool TheWaitEndedWhenItExited(TimeSpan startedToExited, TimeSpan startedToWaitEnded) =>
        startedToWaitEnded - startedToExited < Settle.Ceiling / 2;

    private static Task UntilTheLogIsWritten(RunningDelta delta, DirectoryInfo folder) =>
        UntilOrItExits(delta,
            () => folder.EnumerateFiles("delta-*.log").Any(file => file.Length > 0),
            "Delta writes its log into the folder it was given",
            () => $"Files in the folder: {FilesIn(folder)}");

    private static string FilesIn(DirectoryInfo folder)
    {
        var files = folder.EnumerateFiles().Select(file => $"{file.Name} ({file.Length} bytes)").ToList();
        return files.Count == 0 ? "none" : string.Join(", ", files);
    }

    private static async Task UntilOrItExits(
        RunningDelta delta, Func<bool> condition, string expectation, Func<string>? alsoSay = null)
    {
        try
        {
            await Settle.UntilAsync(() => condition() || delta.Service.HasExited, expectation);
        }
        catch (TimeoutException timedOut)
        {
            Assert.Fail($"{timedOut.Message}\n{delta.Describe(alsoSay)}");
        }
        if (!condition())
            Assert.Fail($"Delta exited before this was true: {expectation}\n{delta.Describe(alsoSay)}");
    }

    private static ProcessStartInfo DeltaStart(string environment, int port, params string[] extraArguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            Environment = { ["ASPNETCORE_ENVIRONMENT"] = environment },
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "vos.Service.Delta.dll"));
        start.ArgumentList.Add($"--port={port}");
        start.ArgumentList.Add("--myceliumUrl=http://127.0.0.1:1");
        new TestHostSignIn().AddTo(start);
        foreach (var argument in extraArguments)
            start.ArgumentList.Add(argument);
        return start;
    }

    private static RunningDelta Start(ProcessStartInfo start)
    {
        var delta = new RunningDelta(Process.Start(start)!);
        delta.Service.OutputDataReceived += (_, line) => delta.Printed(line.Data);
        delta.Service.ErrorDataReceived += (_, line) => delta.Complained(line.Data);
        delta.Service.BeginOutputReadLine();
        delta.Service.BeginErrorReadLine();
        return delta;
    }

    private static int UnusedPort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private static void Stop(RunningDelta delta)
    {
        delta.Service.Kill(entireProcessTree: true);
        delta.Service.WaitForExit();
        delta.Service.Dispose();
    }

    // Only the newest lines of each stream are kept, so a service that loops on an error cannot fill the build log.
    private sealed class RunningDelta(Process service)
    {
        private const int LinesKept = 40;
        private readonly Queue<string> _output = new();
        private readonly Queue<string> _errors = new();
        private readonly Stopwatch _sinceStart = Stopwatch.StartNew();
        private volatile bool _printedItsStartLine;

        public Process Service { get; } = service;

        // Process.StartTime throws on macOS once the process has exited.
        public DateTime StartedAt { get; } = DateTime.Now;

        public bool PrintedItsStartLine => _printedItsStartLine;

        public void Printed(string? line)
        {
            if (line is null) return;
            if (line.Contains(StartLine)) _printedItsStartLine = true;
            Keep(_output, line);
        }

        public void Complained(string? line)
        {
            if (line is not null) Keep(_errors, line);
        }

        public bool SaidOnStandardError(string text)
        {
            lock (_errors) return _errors.Any(line => line.Contains(text, StringComparison.Ordinal));
        }

        public string Describe(Func<string>? alsoSay)
        {
            var seconds = _sinceStart.Elapsed.TotalSeconds;
            string state;
            if (Service.HasExited)
            {
                Service.WaitForExit();
                state = $"Delta exited with code {Service.ExitCode}";
            }
            else state = "Delta is still running";

            return string.Create(CultureInfo.InvariantCulture, $"{state}, {seconds:0.#} seconds after it was started; ")
                + $"its start line {(PrintedItsStartLine ? "reached" : "never reached")} standard output."
                + (alsoSay is null ? "" : $"\n{alsoSay()}")
                + $"\nStandard output, last {LinesKept} lines:\n{Newest(_output)}"
                + $"\nStandard error, last {LinesKept} lines:\n{Newest(_errors)}";
        }

        private static void Keep(Queue<string> lines, string line)
        {
            lock (lines)
            {
                lines.Enqueue(line);
                if (lines.Count > LinesKept) lines.Dequeue();
            }
        }

        private static string Newest(Queue<string> lines)
        {
            lock (lines) return lines.Count == 0 ? "(nothing)" : string.Join("\n", lines);
        }
    }
}
