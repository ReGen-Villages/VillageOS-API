using System.IO.Compression;
using System.Text;

namespace vos.Service.Tributary.Helpers;

// A bulk file of many megabytes holds one JSON document in each line, of which a registration wants a few hundred lines.
public static class ZippedLines
{
    public static async Task<string> ReadAsync(Stream archive, string holding, CancellationToken cancellationToken)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read);
        var kept = new StringBuilder("[");
        foreach (var entry in zip.Entries)
        {
            using var lines = new StreamReader(entry.Open(), Encoding.UTF8);
            while (await lines.ReadLineAsync(cancellationToken) is { } line)
            {
                if (!line.Contains(holding, StringComparison.Ordinal)) continue;
                if (kept.Length > 1) kept.Append(',');
                kept.Append(line);
            }
        }
        return kept.Append(']').ToString();
    }
}
