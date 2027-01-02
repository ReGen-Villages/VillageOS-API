using System.Text.Json;
using Moq;
using Xunit;
using vos.Tests.Shared;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

public class EnginesCommandHandlerTests
{
    private readonly Mock<MyceliumClient> _myceliumMock;
    private readonly StringWriter _writer;

    public EnginesCommandHandlerTests()
    {
        _myceliumMock = new Mock<MyceliumClient>("https://localhost:7243") { CallBase = false };
        _writer = new StringWriter();
    }

    private async Task ExecuteHandler(string arg)
    {
        var handler = new EnginesCommandHandler(arg, _writer, _myceliumMock.Object);
        await CommandHandler.RunAsync(handler.ExecuteAsync, _writer);
    }

    private string[] OutputLines() =>
        _writer.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private static readonly string Summary = """
        {"ModelId":"m1","ModelName":"TestModel",
         "Ranges":{"RegisteredRanges":12,"RangesWithBindings":3,"PropertyDependencyEdges":20,
                   "StateDependencyEdges":4,"BindingDependencyEdges":6,"DependencyEdges":30,
                   "EstimatedBytes":17088},
         "DerivedProperties":{"ThingsOwningDerivedProperties":2,"Definitions":5,"MemberEdges":40,"EstimatedBytes":5120},
         "EstimatedBytesTotal":22208}
        """;

    [Fact]
    public async Task Execute_NoArgs_PrintsBothEnginesTotalsAndTheDrillInHint()
    {
        _myceliumMock.Setup(m => m.GetEngineMetricsAsync()).ReturnsAsync(Parse(Summary));

        await TestCulture.InAsync(TestCulture.CommaDecimal, () => ExecuteHandler(""));

        var output = _writer.ToString();
        Assert.Contains("TestModel", output);
        Assert.Contains("Range evaluation", output);
        Assert.Contains("Reactive computation", output);
        Assert.Contains("12", output);
        Assert.Contains("30", output);
        Assert.Contains("40", output);
        Assert.Contains("16.7 KB", output);
        Assert.Contains("5.0 KB", output);
        Assert.Contains("21.7 KB", output);
        Assert.Contains("engines ranges", output);
        Assert.Contains("engines derived", output);
    }

    [Fact]
    public async Task Execute_Ranges_ListsEachRangeReactor()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[{"OwnerId":"a","OwnerName":"Tank-1","RangeName":"low_quantity",
                        "WatchedProperties":["quantity"],"WatchedStates":[],
                        "DependencyEdges":1,"BindingEdges":0,"EstimatedBytes":1184}],
             "DerivedProperties":[]}
            """));

        await TestCulture.InAsync(TestCulture.CommaDecimal, () => ExecuteHandler("ranges"));

        var output = _writer.ToString();
        Assert.Contains("Tank-1", output);
        Assert.Contains("low_quantity", output);
        Assert.Contains("quantity", output);
        Assert.Contains("1.2 KB", output);
    }

    [Fact]
    public async Task Execute_DerivedProperties_ListsAReductionByItsPathAndWhatItWatches()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[],
             "DerivedProperties":[{"OwnerId":"b","OwnerName":"SolarArray","PropertyName":"total_pv_area",
                         "Watches":["area"],
                         "Function":"Sum","Path":"<-is","RelatedType":"SolarArray",
                         "PropertyPath":"area","Expression":null,
                         "MemberEdges":3,"EstimatedBytes":704,
                         "Scope":"Owner","MaterializedEntries":0}]}
            """));

        await ExecuteHandler("derived");

        var lines = OutputLines();
        Assert.Equal("  SolarArray · total_pv_area = Sum(area) over SolarArray reached by <-is", lines[1]);
        Assert.Equal("    watches: area   members: 3   est. 704 B", lines[2]);
    }

    [Fact]
    public async Task Execute_DerivedProperties_ListsAnExpressionByItsTermsRatherThanAnEmptyReduction()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[],
             "DerivedProperties":[{"OwnerId":"c","OwnerName":"Reservoir-1","PropertyName":"days_of_supply",
                         "Watches":["capacity_m3","draw_rate_m3_per_day"],
                         "Function":null,"Path":null,"RelatedType":null,
                         "PropertyPath":null,"Expression":"capacity_m3 / draw_rate_m3_per_day",
                         "MemberEdges":0,"EstimatedBytes":512,
                         "Scope":"Owner","MaterializedEntries":0}]}
            """));

        await ExecuteHandler("derived");

        var lines = OutputLines();
        Assert.Equal("  Reservoir-1 · days_of_supply = capacity_m3 / draw_rate_m3_per_day", lines[1]);
        Assert.Equal("    watches: capacity_m3, draw_rate_m3_per_day   members: 0   est. 512 B", lines[2]);
    }

    [Fact]
    public async Task Execute_ModelWideReduction_NamesEveryInstanceInsteadOfThePathSymbol()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[],
             "DerivedProperties":[{"OwnerId":"d","OwnerName":"Site","PropertyName":"total_roof_area",
                         "Watches":["roof_area"],
                         "Function":"Sum","Path":"*","RelatedType":"Building",
                         "PropertyPath":"roof_area","Expression":null,
                         "MemberEdges":9,"EstimatedBytes":832,
                         "Scope":"Owner","MaterializedEntries":0}]}
            """));

        await ExecuteHandler("derived");

        var lines = OutputLines();
        Assert.Equal("  Site · total_roof_area = Sum(roof_area) over every Building", lines[1]);
        Assert.Equal("    watches: roof_area   members: 9   est. 832 B", lines[2]);
    }

    [Fact]
    public async Task Execute_EmptyDrillIn_SaysSoInsteadOfPrintingNothing()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync())
            .ReturnsAsync(Parse("""{"Ranges":[],"DerivedProperties":[]}"""));

        await ExecuteHandler("ranges");

        Assert.Contains("No range reactors", _writer.ToString());
    }

    [Fact]
    public async Task Execute_RangeWithNoWatchesAndABigFootprint_PrintsNoneAndTheLargerUnit()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[{"OwnerId":"a","OwnerName":"Tank-2","RangeName":"scheduled_check",
                        "WatchedProperties":[],"WatchedStates":[],
                        "DependencyEdges":0,"BindingEdges":0,"EstimatedBytes":5242880}],
             "DerivedProperties":[]}
            """));

        await TestCulture.InAsync(TestCulture.CommaDecimal, () => ExecuteHandler("ranges"));

        var output = _writer.ToString();
        Assert.Contains("(none)", output);
        Assert.Contains("5.0 MB", output);
    }

    [Fact]
    public async Task Execute_DerivedPropertyWithoutAPropertyPath_PrintsTheBareReductionAndWatchesNothing()
    {
        _myceliumMock.Setup(m => m.GetEngineReactorsAsync()).ReturnsAsync(Parse("""
            {"Ranges":[],
             "DerivedProperties":[{"OwnerId":"b","OwnerName":"SolarArray","PropertyName":"panel_count",
                         "Watches":[],
                         "Function":"Count","Path":"<-is","RelatedType":"SolarArray",
                         "PropertyPath":null,"Expression":null,
                         "MemberEdges":7,"EstimatedBytes":960,
                         "Scope":"Owner","MaterializedEntries":0}]}
            """));

        await ExecuteHandler("derived");

        var lines = OutputLines();
        Assert.Equal("  SolarArray · panel_count = Count over SolarArray reached by <-is", lines[1]);
        Assert.Equal("    watches: (none)   members: 7   est. 960 B", lines[2]);
    }

    [Fact]
    public async Task Execute_WhenTheClientFails_PrintsTheErrorInsteadOfThrowing()
    {
        _myceliumMock.Setup(m => m.GetEngineMetricsAsync())
            .ThrowsAsync(new HttpRequestException("connection refused"));

        await ExecuteHandler("");

        Assert.Contains("Error: connection refused", _writer.ToString());
    }

    [Fact]
    public async Task Execute_UnknownSubcommand_ShowsUsage()
    {
        await ExecuteHandler("bogus");

        var output = _writer.ToString();
        Assert.Contains("Usage:", output);
        Assert.Contains("engines ranges", output);
        Assert.Contains("engines derived", output);
    }
}
