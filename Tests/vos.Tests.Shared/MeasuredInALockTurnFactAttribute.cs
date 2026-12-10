using Xunit;

namespace vos.Tests.Shared;

// A measurement needs a machine nothing else is building on, so it runs only in a lock turn that names its file.
public sealed class MeasuredInALockTurnFactAttribute : FactAttribute
{
    public const string FileVariable = "VOS_MEASURED_FIGURES_FILE";

    public MeasuredInALockTurnFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(FileVariable)))
            Skip = $"Measured only in a lock turn that sets {FileVariable}.";
    }

    public static void Write(string figure) =>
        File.AppendAllText(Environment.GetEnvironmentVariable(FileVariable)!, figure + Environment.NewLine);
}
