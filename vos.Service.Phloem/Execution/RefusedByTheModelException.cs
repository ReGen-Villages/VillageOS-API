namespace vos.Service.Phloem.Execution;

// A write the model does not take however often it is sent, unlike one that failed because the broker was busy or away.
public sealed class RefusedByTheModelException(string message) : InvalidOperationException(message);
