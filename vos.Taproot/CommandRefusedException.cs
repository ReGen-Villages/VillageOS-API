namespace vos.Taproot;

public sealed class CommandRefusedException(string? message) : Exception(message);
