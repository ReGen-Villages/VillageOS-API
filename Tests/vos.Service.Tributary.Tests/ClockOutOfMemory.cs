namespace vos.Service.Tributary.Tests;

// A reshape that reads the time runs out of memory while it is worked out.
internal sealed class ClockOutOfMemory : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => throw new OutOfMemoryException();
}
