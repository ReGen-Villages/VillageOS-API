using System.Text;

namespace vos.Taproot;

public sealed record CommandWord(string Text, string AsTyped, int Start, bool IsClosed)
{
    public int End => Start + AsTyped.Length;
}

// Words end at a space. A quotation mark that begins a word, or an option's value after its `=`, keeps the text up to
// the next mark together and is not part of it. Any other mark is kept, because JSON, criteria and names hold them.
public static class CommandWords
{
    private const char Mark = '"';

    public static string[] Split(string text) => [.. Read(text).Select(Closed)];

    // The first words of a command whose last part is JSON or free text, and that part as it was typed.
    public static (string[] Words, string Remainder) Leading(string text, int count)
    {
        var words = Read(text).Take(count).ToList();
        var rest = words.Count == 0 ? string.Empty : text[words[^1].End..].Trim();
        return ([.. words.Select(Closed)], rest);
    }

    // Text that may hold spaces without marks around it, such as a path or a new name.
    public static string WithoutMarksAround(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith(Mark)) return trimmed;

        var words = Split(trimmed);
        return words.Length == 1 ? words[0] : trimmed;
    }

    public static (bool Found, string Remainder) TakeOption(string text, params string[] spellings)
    {
        var options = Read(text).Where(word => spellings.Contains(word.AsTyped, StringComparer.OrdinalIgnoreCase)).Reverse().ToList();
        if (options.Count == 0) return (false, text);

        return (true, options.Aggregate(text, (rest, option) => rest[..option.Start].TrimEnd() + rest[option.End..]).Trim());
    }

    public static IEnumerable<CommandWord> Read(string text)
    {
        var position = 0;
        while (true)
        {
            while (position < text.Length && text[position] == ' ') position++;
            if (position == text.Length) yield break;

            var word = ReadOne(text, position);
            yield return word;
            position = word.End;
        }
    }

    private static CommandWord ReadOne(string text, int start)
    {
        var content = new StringBuilder();
        var (marksGroup, inside) = (false, false);
        var position = start;
        for (; position < text.Length && (inside || text[position] != ' '); position++)
        {
            var character = text[position];
            if (character == Mark && (marksGroup || BeginsAValue(text[start..position])))
                (marksGroup, inside) = (true, !inside);
            else
                content.Append(character);
        }

        return new CommandWord(content.ToString(), text[start..position], start, !inside);
    }

    private static bool BeginsAValue(string typedBefore) =>
        typedBefore.Length == 0
        || (typedBefore.StartsWith("--") && typedBefore.IndexOf('=') == typedBefore.Length - 1);

    private static string Closed(CommandWord word) =>
        word.IsClosed ? word.Text : throw new CommandRefusedException("A quotation mark is opened and never closed. Nothing was sent.");
}
