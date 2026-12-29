using System.Text.RegularExpressions;

namespace vos.Taproot;

// A command line as it is reported to the broker and on to the people the model names. Passwords are
// prompted for rather than typed, but a person can still type a key or a token as an option or as a
// property's value, and a message sent to a phone must never carry one.
public static class ReportedCommandLine
{
    public const string Mask = "****";

    private static readonly Regex SensitiveName = new("password|secret|token|key", RegexOptions.IgnoreCase);

    private static readonly Regex NamedValue = new("^(?<name>-{0,2}[^=\\s]+)=.+$");

    public static string For(string input)
    {
        // Text after a mark that is never closed is one word to its end, so what it holds cannot be told apart.
        string[] words = [.. CommandWords.Read(input).Select(word => word.IsClosed ? WithoutNamedSecrets(word.AsTyped) : Mask)];

        // set <thing> <property> <value...> and create property <thing> <property> <type> <value...>
        var (propertyAt, valueFrom) = words switch
        {
            [var verb, ..] when verb.Equals("set", StringComparison.OrdinalIgnoreCase) => (2, 3),
            [var verb, var noun, ..] when verb.Equals("create", StringComparison.OrdinalIgnoreCase)
                                          && noun.StartsWith("property", StringComparison.OrdinalIgnoreCase) => (3, 5),
            _ => (-1, -1),
        };

        if (propertyAt >= 0 && words.Length > valueFrom && SensitiveName.IsMatch(words[propertyAt]))
            words = [.. words[..valueFrom], Mask];

        return string.Join(' ', words);
    }

    private static string WithoutNamedSecrets(string word)
    {
        if (NamedValue.Match(word) is { Success: true } named && SensitiveName.IsMatch(named.Groups["name"].Value))
            return $"{named.Groups["name"].Value}={Mask}";

        return word.Contains(' ') ? string.Join(' ', word.Split(' ').Select(WithoutNamedSecrets)) : word;
    }
}
