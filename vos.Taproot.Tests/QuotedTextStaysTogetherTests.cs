using System.Text.Json;
using FluentAssertions;
using Moq;
using Xunit;
using static vos.Taproot.Tests.BrokerAnswers;

namespace vos.Taproot.Tests;

public class QuotedTextStaysTogetherTests
{
    private static readonly Guid SiteStudyId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid RainTankId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid PartOfId = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003");
    private static readonly Guid RecordId = Guid.Parse("cccccccc-0000-0000-0000-000000000001");

    private readonly Mock<MyceliumClient> _mycelium = new("https://localhost:7243") { CallBase = false };
    private readonly StringWriter _writer = new();

    public QuotedTextStaysTogetherTests()
    {
        _mycelium.Setup(client => client.GetAllThingsAsync()).ReturnsAsync(Parse($$"""
            [
              {"Id":"{{SiteStudyId}}","Name":"Site Study"},
              {"Id":"{{RainTankId}}","Name":"Rain Tank"},
              {"Id":"{{PartOfId}}","Name":"part of"}
            ]
            """));
    }

    private async Task<string> Run(string line)
    {
        var words = line.Split(' ', 2);
        var handler = new CommandHandler(TextReader.Null, _writer, _mycelium.Object, "https://localhost:7243");
        await CommandHandler.RunAsync(() => handler.HandleCommandAsync(words[0], words.ElementAtOrDefault(1)), _writer);
        return _writer.ToString();
    }

    [Fact]
    public async Task The_examples_of_the_range_command_are_sent_as_one_criterion()
    {
        _mycelium.Setup(client => client.CreateRangeAsync(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<object?>())).ReturnsAsync(Parse("{}"));

        await Run("range create \"Rain Tank\" overheating \"temp > 100\"");
        await Run("range create \"Rain Tank\" nominal \"temp >= 20 AND temp <= 80\" --property temp --bounds-min 20 --bounds-max 80");

        _mycelium.Verify(client => client.CreateRangeAsync(RainTankId, "overheating", "temp > 100", null, null), Times.Once);
        _mycelium.Verify(client => client.CreateRangeAsync(
            RainTankId, "nominal", "temp >= 20 AND temp <= 80", "temp", It.IsNotNull<object>()), Times.Once);
    }

    [Theory]
    [InlineData("\"temp > 100 AND rpm < 5000\"", "temp > 100 AND rpm < 5000")]
    [InlineData("temp > 100 AND rpm < 5000", "temp > 100 AND rpm < 5000")]
    [InlineData("\"status IN ('active', 'pending')\"", "status IN ('active', 'pending')")]
    [InlineData("status = \"running\" AND rpm > 0", "status = \"running\" AND rpm > 0")]
    [InlineData("status=\"running\"", "status=\"running\"")]
    public async Task A_criterion_is_validated_without_the_marks_around_it_and_with_those_inside_it(string typed, string sent)
    {
        _mycelium.Setup(client => client.ValidateCriteriaAsync(It.IsAny<string>())).ReturnsAsync(Parse("""{"isValid":true}"""));

        await Run($"range validate {typed}");

        _mycelium.Verify(client => client.ValidateCriteriaAsync(sent), Times.Once);
    }

    [Fact]
    public async Task Names_with_a_space_are_given_where_a_command_takes_more_than_one()
    {
        _mycelium.Setup(client => client.CreateRelationshipAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<Guid>())).ReturnsAsync(Parse("{}"));

        await Run("create relation \"Rain Tank\" \"part of\" \"Site Study\"");

        _mycelium.Verify(client => client.CreateRelationshipAsync(RainTankId, PartOfId, SiteStudyId), Times.Once);
    }

    [Theory]
    [InlineData("\"Holds the  winter rain\"", "Holds the  winter rain")]
    [InlineData("\"\"", "")]
    [InlineData("O'Brien", "O'Brien")]
    [InlineData("12\"", "12\"")]
    [InlineData("{\"depth\":1,\"unit\":\"metre\"}", "{\"depth\":1,\"unit\":\"metre\"}")]
    [InlineData("[\"north\",\"south\"]", "[\"north\",\"south\"]")]
    public async Task A_value_loses_the_marks_that_begin_it_and_keeps_every_other(string typed, string stored)
    {
        _mycelium.Setup(client => client.SetPropertyAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>()))
            .ReturnsAsync(Parse("{}"));

        await Run($"set \"Rain Tank\" note {typed}");

        _mycelium.Verify(client => client.SetPropertyAsync(RainTankId, "note", "string", stored), Times.Once);
    }

    [Fact]
    public async Task An_options_value_is_quoted_after_its_equals_sign()
    {
        _mycelium.Setup(client => client.GetThingsAsync(It.IsAny<ThingListNarrowing>())).ReturnsAsync(Parse("[]"));

        await Run("list things --type=\"Water Store\" --within=\"Site Study\" --limit=5");

        _mycelium.Verify(client => client.GetThingsAsync(new ThingListNarrowing(Type: "Water Store", Within: SiteStudyId, Limit: 5)), Times.Once);
    }

    [Theory]
    [InlineData("\"Rain Tank\" \"Winter Tank\"", "Winter Tank")]
    [InlineData("\"Rain Tank\" Winter Tank", "Winter Tank")]
    [InlineData("\"Rain Tank\" Tank \"B\"", "Tank \"B\"")]
    public async Task A_new_name_loses_the_marks_around_it_and_keeps_those_inside_it(string typed, string name)
    {
        _mycelium.Setup(client => client.RenameThingAsync(It.IsAny<Guid>(), It.IsAny<string>())).ReturnsAsync(true);

        await Run($"rename {typed}");

        _mycelium.Verify(client => client.RenameThingAsync(RainTankId, name), Times.Once);
    }

    [Theory]
    [InlineData("\"", "\"")]
    [InlineData("", "")]
    public async Task A_fragment_is_applied_from_a_path_with_a_space_with_marks_and_without(string before, string after)
    {
        var folder = Directory.CreateTempSubdirectory("site study ");
        try
        {
            var path = Path.Combine(folder.FullName, "rain tank.json");
            await File.WriteAllTextAsync(path, "{}");
            _mycelium.Setup(client => client.ApplyFragmentAsync("{}")).ReturnsAsync(Parse("{}"));

            (await Run($"apply {before}{path}{after}")).Should().Contain($"Fragment applied from {path}");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_model_is_saved_to_a_quoted_path_with_a_space()
    {
        var folder = Directory.CreateTempSubdirectory("site study ");
        try
        {
            var path = Path.Combine(folder.FullName, "rain tank.json");
            _mycelium.Setup(client => client.GetModelJsonAsync()).ReturnsAsync("{}");

            await Run($"serialize \"{path}\"");

            File.Exists(path).Should().BeTrue();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_json_body_is_sent_as_typed_to_a_service_with_a_space_in_its_name()
    {
        const string Body = """{"note": "two  spaces", "said": "\"yes\""}""";
        _mycelium.Setup(client => client.RequestServiceAsync(RainTankId, It.IsAny<string>())).ReturnsAsync("accepted");

        await Run($"call service \"Rain Tank\" {Body}");

        _mycelium.Verify(client => client.RequestServiceAsync(RainTankId, Body), Times.Once);
    }

    [Theory]
    [InlineData("{\"note\": \"two  spaces\"} --wait")]
    [InlineData("--wait {\"note\": \"two  spaces\"}")]
    public async Task A_pipelines_parameters_are_sent_as_typed_without_the_wait_option(string typed)
    {
        _mycelium.Setup(client => client.PostToEndpointAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync("{}");

        await Run($"pipeline run \"Rain Tank\" {typed}");

        _mycelium.Verify(client => client.PostToEndpointAsync(PipelineCommandHandler.OrchestratorSubdomain,
            $$$"""{"pipelineId":"{{{RainTankId}}}","parameters":{"note": "two  spaces"},"async":false}"""), Times.Once);
    }

    [Theory]
    [InlineData("the \"dry\" season is over")]
    [InlineData("\"dry\" season is over")]
    [InlineData("the tank holds \"nothing")]
    public async Task A_reason_is_kept_as_typed(string reason)
    {
        _mycelium.Setup(client => client.RetryCallAsync(RecordId, It.IsAny<string?>())).ReturnsAsync("accepted");

        await Run($"retry call {RecordId} {reason}");

        _mycelium.Verify(client => client.RetryCallAsync(RecordId, reason), Times.Once);
    }

    [Theory]
    [InlineData("apply \"my fragment.json")]
    [InlineData("call service \"Rain Tank {}")]
    [InlineData("clear \"model")]
    [InlineData("config \"mode")]
    [InlineData("create thing \"Rain Tank")]
    [InlineData("delete thing \"Rain Tank")]
    [InlineData("deserialize \"my model")]
    [InlineData("engines \"ranges")]
    [InlineData("events \"watch")]
    [InlineData("find thing \"Rain Tank")]
    [InlineData("get thing \"Rain Tank")]
    [InlineData("ingest \"my building.ifc --url=http://xylem")]
    [InlineData("list things --type=\"Water Store")]
    [InlineData("logs tail --service=\"Rain Tank")]
    [InlineData("model switch \"Willow Bend")]
    [InlineData("mycelium \"status")]
    [InlineData("pipeline history \"Rain Tank")]
    [InlineData("pipeline run \"Rain Tank {}")]
    [InlineData("plant \"my model.json")]
    [InlineData("query property name \"Rain Tank")]
    [InlineData("range create \"Rain Tank\" low \"level < 5")]
    [InlineData("range validate \"level < 5")]
    [InlineData("rename \"Rain Tank\" \"Winter Tank")]
    [InlineData("requests latest --connection=\"Rain Tank")]
    [InlineData("retry call \"record")]
    [InlineData("retype \"Rain Tank\" \"Water Store")]
    [InlineData("seeds load \"Willow Bend")]
    [InlineData("set \"Rain Tank\" note \"Holds rain")]
    [InlineData("start service \"Rain Tank")]
    [InlineData("state \"Rain Tank")]
    [InlineData("stop service \"Rain Tank")]
    [InlineData("submissions reject \"Rain Tank")]
    [InlineData("temporal at \"Rain Tank\" \"now")]
    [InlineData("user grant ana \"Willow Bend")]
    public async Task A_mark_that_is_never_closed_is_refused_and_nothing_is_sent(string line)
    {
        (await Run(line)).Should().Be("Error: A quotation mark is opened and never closed. Nothing was sent." + Environment.NewLine);

        _mycelium.Invocations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("thing \"a -g b\"", false, "thing \"a -g b\"")]
    [InlineData("thing \"a  b\" -g", true, "thing \"a  b\"")]
    [InlineData("call {\"a\": \"b\"} -g", true, "call {\"a\": \"b\"}")]
    public void The_identifiers_option_is_taken_out_and_the_rest_stays_as_typed(string typed, bool showsGuids, string rest)
    {
        var (options, remaining) = OutputOptions.ParseFromArgs(typed);

        options.ShowGuids.Should().Be(showsGuids);
        remaining.Should().Be(rest);
    }

    [Theory]
    [InlineData("set \"Rain Tank\" accessToken abc", "set \"Rain Tank\" accessToken ****")]
    [InlineData("create property \"Rain Tank\" relayPassword string \"abc def\"", "create property \"Rain Tank\" relayPassword string ****")]
    [InlineData("ingest --apiKey=\"abc def\" --new", "ingest --apiKey=**** --new")]
    [InlineData("find thing \"note token=abc end\"", "find thing \"note token=**** end\"")]
    [InlineData("list things --name=\"note token=abc end\"", "list things --name=\"note token=**** end\"")]
    [InlineData("set \"Rain Tank accessToken abc", "set ****")]
    [InlineData("set \"Rain Tank\" note \"Holds rain\"", "set \"Rain Tank\" note \"Holds rain\"")]
    public void A_secret_beside_quoted_text_is_masked_in_the_reported_line(string line, string reported)
    {
        ReportedCommandLine.For(line).Should().Be(reported);
    }
}
