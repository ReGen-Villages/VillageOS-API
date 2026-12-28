using System.Text.Json;
using Xunit;

namespace vos.Pages.Tests;

public class APropertyTwoKindsDeclareTests
{
    private const string English = "en";
    private static readonly CancellationToken s_none = CancellationToken.None;

    private static readonly string[] s_pathsOfTheLossFraction =
    [
        $"{{{HandBuiltModel.ReservoirKindId}}}.{HandBuiltModel.LossFraction}",
        $"{{{HandBuiltModel.TankKindId}}}.{HandBuiltModel.LossFraction}",
    ];

    [Fact]
    public async Task A_figure_read_by_a_name_two_kinds_declare_is_absent_and_the_widget_names_the_full_paths_that_would_read_it()
    {
        var widget = WidgetTitled(await ReadAsync(HandBuiltModel.AsenReservoirId), HandBuiltModel.LossWidget);

        Assert.Equal(JsonValueKind.Null, widget.GetProperty("value").ValueKind);
        var named = Assert.Single(widget.GetProperty("propertiesTwoKindsDeclare").EnumerateArray());
        Assert.Equal(HandBuiltModel.LossFraction, named.GetProperty("property").GetString());
        Assert.Equal(HandBuiltModel.AsenReservoirId, named.GetProperty("thing").GetProperty("id").GetString());
        Assert.Equal("Åsen reservoir", named.GetProperty("thing").GetProperty("name").GetString());
        Assert.Equal(s_pathsOfTheLossFraction, PathsOf(named));
        Assert.Equal(["Reservoir", "Tank"], named.GetProperty("paths").EnumerateArray().Select(path => path.GetProperty("declaredBy").GetString()).Order());
    }

    [Fact]
    public async Task A_table_names_the_full_paths_for_each_row_whose_Thing_two_kinds_declare_the_column_for()
    {
        var widget = WidgetTitled(await ReadAsync(null), HandBuiltModel.LossesTable);

        var named = Assert.Single(widget.GetProperty("propertiesTwoKindsDeclare").EnumerateArray());
        Assert.Equal(HandBuiltModel.AsenReservoirId, named.GetProperty("thing").GetProperty("id").GetString());
        Assert.Equal(s_pathsOfTheLossFraction, PathsOf(named));
    }

    [Fact]
    public async Task A_figure_only_one_kind_declares_is_read_and_names_no_full_path()
    {
        var widget = WidgetTitled(await ReadAsync(HandBuiltModel.OstraReservoirId), HandBuiltModel.LossWidget);

        Assert.Equal(0.1, widget.GetProperty("value").GetDouble());
        Assert.False(widget.TryGetProperty("propertiesTwoKindsDeclare", out _));
    }

    private static async Task<JsonElement> ReadAsync(string? scopeId)
    {
        using var reader = new PageReader();
        var reads = new ReadsAnsweredFromMemory(HandBuiltModel.SelectedWithAPropertyTwoKindsDeclare());
        var answers = await reader.ReadPageAsync(HandBuiltModel.LossesPageId, [scopeId], English, reads, s_none);
        return JsonDocument.Parse(Assert.Single(answers)).RootElement;
    }

    private static IEnumerable<string?> PathsOf(JsonElement named) =>
        named.GetProperty("paths").EnumerateArray().Select(path => path.GetProperty("path").GetString()).Order(StringComparer.Ordinal);

    private static JsonElement WidgetTitled(JsonElement page, string title) =>
        page.GetProperty("sections").EnumerateArray()
            .SelectMany(section => section.GetProperty("widgets").EnumerateArray())
            .Single(widget => widget.GetProperty("title").GetString() == title);
}
