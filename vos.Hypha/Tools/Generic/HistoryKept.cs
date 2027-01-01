using System.Net;
using System.Text.Json;
using ModelContextProtocol;
using vos.PlatformClient;

namespace vos.Hypha.Tools.Generic;

public sealed record HistoryKept(string Mode, int? Number)
{
    private const string Full = "FullHistory";
    private const string Ring = "RingBuffer";
    private const string ByObservations = "SampledByObservations";
    private const string ByTime = "SampledByTime";
    private const string Current = "CurrentOnly";

    private bool TakesANumber => Mode is Ring or ByObservations or ByTime;

    internal int? RingBufferSize => Mode == Ring ? Number : null;
    internal int? SampleRate => Mode == ByObservations ? Number : null;
    internal int? SampleSeconds => Mode == ByTime ? Number : null;

    public static HistoryKept Stated(string mode, int? number)
    {
        if (mode is not (Full or Ring or ByObservations or ByTime or Current))
            throw new McpException($"mode is {Full}, {Ring}, {ByObservations}, {ByTime} or {Current}, and {QuotedText.Of(mode)} is none of them.");

        var stated = new HistoryKept(mode, number);
        if (stated.TakesANumber && number is not > 0) throw new McpException($"{mode} needs a number above zero.");
        if (!stated.TakesANumber && number is not null) throw new McpException($"{mode} takes no number.");
        return stated;
    }

    public static HistoryKept From(JsonElement answered, string ringBufferSize = "RingBufferCapacity")
    {
        var mode = answered.GetStringOrDefault("Mode", "");
        var number = mode switch
        {
            Ring => ringBufferSize,
            ByObservations => "SampleRate",
            ByTime => "SampleSeconds",
            _ => null,
        };
        return new HistoryKept(mode, number is null ? null : answered.GetProperty(number).GetInt32());
    }

    public static async Task<HistoryKept?> UnlessNotFoundAsync(Func<Task<JsonElement>> read)
    {
        try
        {
            return From(await read());
        }
        catch (HttpRequestException refused) when (refused.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    internal string Lost => Mode switch
    {
        Full => "Every value is kept from now on. Values that were not kept until now stay lost.",
        Ring => $"Memory holds the newest {Number} values and every value is still kept on disk, so nothing is lost.",
        ByObservations => $"Of every {Number} readings one is kept. {TheRestIsLost}",
        ByTime => $"Of the readings in each {Number} seconds only the newest is kept. {TheRestIsLost}",
        _ => $"Only the value it has now is kept, and every value replaced from now on is lost. {TheRestIsLost}",
    };

    private const string TheRestIsLost = "What is not kept cannot be recovered: stating the earlier setting again does not bring it back.";
}
