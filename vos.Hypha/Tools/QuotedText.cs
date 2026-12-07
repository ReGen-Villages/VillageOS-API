using System.Text.Encodings.Web;
using System.Text.Json;

namespace vos.Hypha.Tools;

public static class QuotedText
{
    private static readonly JsonSerializerOptions KeepingEveryLetter =
        new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // A text a person, a model or a service wrote is given as a JSON string, so a line break or a quotation mark in it
    // cannot end the value and start a sentence of the tool's own.
    public static string Of(string? writtenByAnother) => JsonSerializer.Serialize(writtenByAnother, KeepingEveryLetter);
}
