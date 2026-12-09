namespace vos.Tests.Shared;

public static class ReaderCounts
{
    private const string FolderVariable = "READER_COUNTS_FOLDER";

    public static Action<string>? WrittenWhereTheRunSays() => WrittenInto(Environment.GetEnvironmentVariable(FolderVariable));

    public static Action<string>? WrittenInto(string? folder) =>
        string.IsNullOrEmpty(folder)
            ? null
            : counts => File.WriteAllText(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{Guid.NewGuid():N}.json"), counts);
}
