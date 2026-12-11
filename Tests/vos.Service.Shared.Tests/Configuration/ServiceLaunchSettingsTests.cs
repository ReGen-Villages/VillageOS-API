using FluentAssertions;
using Microsoft.Extensions.Configuration;
using vos.Service.Shared.Configuration;
using Xunit;

namespace vos.Service.Shared.Tests.Configuration;

public class ServiceLaunchSettingsTests
{
    private const string SoftHyphen = "­";
    private const string ZeroWidthJoiner = "‍";

    private static IConfiguration ConfigurationFrom(params (string Key, string Value)[] pairs) =>
        new ConfigurationBuilder().AddInMemoryCollection(
            pairs.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

    [Fact]
    public void Parse_WithBothRequiredFlags_ReadsThem()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Port.Should().Be(7111);
        result.MyceliumUrl.Should().Be("https://localhost:7243");
    }

    [Fact]
    public void Bug8495_A_launch_line_carrying_logToFile_parses_as_one_without_it()
    {
        var with = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243", "--logDirectory=/srv/logs", "--logToFile=false"]);

        with.Should().NotBeNull("a service from before the setting existed must still start when the broker passes it");
        with!.Port.Should().Be(7111);
        with.MyceliumUrl.Should().Be("https://localhost:7243");
        with.LogDirectory.Should().Be("/srv/logs");
    }

    [Theory]
    [InlineData("--logToFile=false", false)]
    [InlineData("--logToFile=False", true)]
    [InlineData("--logToFile=0", true)]
    [InlineData("--logToFile=", true)]
    [InlineData("--logToFile=true", true)]
    [InlineData(null, true)]
    public void Bug8495_Only_exactly_false_turns_the_log_file_off(string? flag, bool writesAFile)
    {
        string[] line = flag is null
            ? ["--port=7111", "--myceliumUrl=https://localhost:7243"]
            : ["--port=7111", "--myceliumUrl=https://localhost:7243", flag];

        ServiceLaunchSettings.Parse(line)!.LogToFile.Should().Be(writesAFile);
    }

    [Fact]
    public void Bug8495_Configuration_saying_false_turns_the_log_file_off_as_the_flag_does()
    {
        ServiceLaunchSettings.Parse(
                ["--port=7111", "--myceliumUrl=https://localhost:7243"], ConfigurationFrom(("LogToFile", "false")))!
            .LogToFile.Should().BeFalse();
    }

    [Fact]
    public void Parse_WithoutOptionalFlags_LeavesThemUnset()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Token.Should().BeNull();
        result.VerificationKey.Should().BeNull();
        result.ApiKey.Should().BeNull();
        result.Issuer.Should().BeNull();
        result.Audience.Should().BeNull();
        result.LogDirectory.Should().BeNull();
    }

    [Fact]
    public void Parse_WithEveryOptionalFlag_ReadsThemAll()
    {
        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243",
            "--issuer=VillageOS", "--audience=VillageOSClients", "--logDirectory=/var/log/villageos"
        ]);

        result.Should().NotBeNull();
        result!.Issuer.Should().Be("VillageOS");
        result.Audience.Should().Be("VillageOSClients");
        result.LogDirectory.Should().Be("/var/log/villageos");
    }

    [Fact]
    public void Parse_WhenACredentialIsGivenOnTheCommandLine_IgnoresIt()
    {
        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243",
            "--token=my.jwt.token", "--verificationKey=c29tZWtleQ==", "--apiKey=key-1"
        ]);

        result.Should().NotBeNull();
        result!.Token.Should().BeNull();
        result.VerificationKey.Should().BeNull();
        result.ApiKey.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenACredentialIsOnTheCommandLineAndInConfiguration_TakesTheConfiguredOne()
    {
        var configuration = ConfigurationFrom(("Token", "configured-token"), ("VerificationKey", "configured-key"));

        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243",
            "--token=flag-token", "--verificationKey=flag-key", "--apiKey=flag-api-key"
        ], configuration);

        result.Should().NotBeNull();
        result!.Token.Should().Be("configured-token");
        result.VerificationKey.Should().Be("configured-key");
        result.ApiKey.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenOnlyAnApiKeyIsConfigured_ReadsIt()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243"], ConfigurationFrom(("ApiKey", "configured-api-key")));

        result.Should().NotBeNull();
        result!.ApiKey.Should().Be("configured-api-key");
        result.Token.Should().BeNull();
    }

    [Fact]
    public void Parse_WhenBothATokenAndAnApiKeyAreConfigured_ReturnsNull() =>
        ServiceLaunchSettings.Parse(
                ["--port=7111", "--myceliumUrl=https://localhost:7243"],
                ConfigurationFrom(("Token", "configured-token"), ("ApiKey", "configured-api-key")))
            .Should().BeNull("a service runs on one credential");

    [Fact]
    public void The_usage_message_says_a_service_takes_a_token_or_an_api_key_but_not_both() =>
        ServiceLaunchSettings.UsageMessage.Should().Contain("Give Token or ApiKey, not both");

    [Fact]
    public void Parse_WithoutThePlatformsLimits_LeavesBothUnset()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.ServiceCallLimit.Should().BeNull();
        result.PassedOnRequestLimit.Should().BeNull();
    }

    [Fact]
    public void Parse_WithThePlatformsLimits_ReadsEachAsSeconds()
    {
        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243",
            "--serviceCallLimitSeconds=15", "--passedOnRequestLimitSeconds=30"
        ]);

        result.Should().NotBeNull();
        result!.ServiceCallLimit.Should().Be(TimeSpan.FromSeconds(15));
        result.PassedOnRequestLimit.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Parse_WhenThePlatformsLimitsComeFromConfiguration_ReadsThem()
    {
        var configuration = ConfigurationFrom(
            ("Port", "7111"), ("MyceliumUrl", "http://mycelium"),
            ("ServiceCallLimitSeconds", "15"), ("PassedOnRequestLimitSeconds", "30"));

        var result = ServiceLaunchSettings.Parse(Array.Empty<string>(), configuration);

        result.Should().NotBeNull();
        result!.ServiceCallLimit.Should().Be(TimeSpan.FromSeconds(15));
        result.PassedOnRequestLimit.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-30")]
    [InlineData("+30")]
    [InlineData("2.5")]
    [InlineData("thirty")]
    [InlineData("٣٠")]
    [InlineData("")]
    public void Parse_WithAnUnusableLimit_StartsWithNoLimit(string seconds)
    {
        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243",
            $"--serviceCallLimitSeconds={seconds}", $"--passedOnRequestLimitSeconds={seconds}"
        ]);

        result.Should().NotBeNull();
        result!.ServiceCallLimit.Should().BeNull();
        result.PassedOnRequestLimit.Should().BeNull();
    }

    [Theory]
    [InlineData(30, 35)]
    [InlineData(60, 65)]
    public void WaitForAPassedOnRequest_IsThePassedOnRequestLimitAndFiveSecondsMore(int limitSeconds, int waitSeconds)
    {
        var result = ServiceLaunchSettings.Parse([
            "--port=7111", "--myceliumUrl=https://localhost:7243", $"--passedOnRequestLimitSeconds={limitSeconds}"
        ]);

        result!.WaitForAPassedOnRequest.Should().Be(TimeSpan.FromSeconds(waitSeconds));
    }

    [Fact]
    public void WaitForAPassedOnRequest_WithNoPassedOnRequestLimitGiven_IsThirtyFiveSeconds()
    {
        var result = ServiceLaunchSettings.Parse(["--port=7111", "--myceliumUrl=https://localhost:7243"]);

        result!.WaitForAPassedOnRequest.Should().Be(TimeSpan.FromSeconds(35));
    }

    [Fact]
    public void UsageMessage_NamesThePlatformsLimits() =>
        ServiceLaunchSettings.UsageMessage.Should()
            .Contain("--serviceCallLimitSeconds").And.Contain("--passedOnRequestLimitSeconds");

    [Fact]
    public void Parse_WhenPortMissing_ReturnsNull() =>
        ServiceLaunchSettings.Parse(["--myceliumUrl=https://localhost:7243"]).Should().BeNull();

    [Fact]
    public void Parse_WhenMyceliumUrlMissing_ReturnsNull() =>
        ServiceLaunchSettings.Parse(["--port=7111"]).Should().BeNull();

    [Fact]
    public void Parse_WhenMyceliumUrlIsEmpty_ReturnsNull() =>
        ServiceLaunchSettings.Parse(["--port=7111", "--myceliumUrl="]).Should().BeNull();

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("65536")]
    [InlineData("not-a-number")]
    [InlineData("")]
    public void Parse_WithUnusablePort_ReturnsNull(string port) =>
        ServiceLaunchSettings.Parse([$"--port={port}", "--myceliumUrl=https://localhost:7243"])
            .Should().BeNull();

    [Theory]
    [InlineData(ServiceLaunchSettings.LowestPort)]
    [InlineData(ServiceLaunchSettings.HighestPort)]
    public void Parse_AtThePortBoundaries_Succeeds(int port)
    {
        var result = ServiceLaunchSettings.Parse(
            [$"--port={port}", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Port.Should().Be(port);
    }

    [Fact]
    public void Parse_WithNoArgumentsAndNoConfiguration_ReturnsNull() =>
        ServiceLaunchSettings.Parse(Array.Empty<string>()).Should().BeNull();

    [Fact]
    public void Parse_WithNullArguments_ReturnsNull() =>
        ServiceLaunchSettings.Parse(arguments: null).Should().BeNull();

    [Fact]
    public void Parse_TakesTheFirstOccurrenceOfARepeatedFlag()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--port=8222", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Port.Should().Be(7111);
    }

    [Fact]
    public void Parse_KeepsAValueContainingAnEqualsSign()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--port=7111", "--myceliumUrl=https://localhost:7243", "--audience=a=b=c"]);

        result.Should().NotBeNull();
        result!.Audience.Should().Be("a=b=c");
    }

    [Fact]
    public void Parse_IgnoresUnrelatedArguments()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--unrelated=value", "--port=7111", "positional", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Port.Should().Be(7111);
    }

    [Fact]
    public void Parse_DoesNotMatchAFlagThatMerelyStartsTheSameWay()
    {
        var result = ServiceLaunchSettings.Parse(
            ["--portOffset=99", "--port=7111", "--myceliumUrl=https://localhost:7243"]);

        result.Should().NotBeNull();
        result!.Port.Should().Be(7111);
    }

    [Fact]
    public void Parse_WhenEveryRequiredSettingComesFromConfiguration_Succeeds()
    {
        var configuration = ConfigurationFrom(
            ("Port", "7100"), ("MyceliumUrl", "http://from-configuration"));

        var result = ServiceLaunchSettings.Parse(Array.Empty<string>(), configuration);

        result.Should().NotBeNull();
        result!.Port.Should().Be(7100);
        result.MyceliumUrl.Should().Be("http://from-configuration");
    }

    [Fact]
    public void Parse_WhenOptionalSettingsComeFromConfiguration_ReadsThemAll()
    {
        var configuration = ConfigurationFrom(
            ("Port", "5100"), ("MyceliumUrl", "http://mycelium"),
            ("Token", "configured-token"), ("VerificationKey", "configured-key"),
            ("Issuer", "configured-issuer"), ("Audience", "configured-audience"));

        var result = ServiceLaunchSettings.Parse(Array.Empty<string>(), configuration);

        result.Should().NotBeNull();
        result!.Token.Should().Be("configured-token");
        result.VerificationKey.Should().Be("configured-key");
        result.Issuer.Should().Be("configured-issuer");
        result.Audience.Should().Be("configured-audience");
    }

    [Fact]
    public void Parse_WhenAFlagAndConfigurationDisagree_TheFlagWins()
    {
        var configuration = ConfigurationFrom(
            ("Port", "1111"), ("MyceliumUrl", "http://configured-mycelium"));

        var result = ServiceLaunchSettings.Parse(
            ["--port=2222", "--myceliumUrl=http://flag-mycelium"], configuration);

        result.Should().NotBeNull();
        result!.Port.Should().Be(2222);
        result.MyceliumUrl.Should().Be("http://flag-mycelium");
    }

    [Fact]
    public void Parse_MixesFlagsAndConfiguration()
    {
        var configuration = ConfigurationFrom(("MyceliumUrl", "http://configured-mycelium"));

        var result = ServiceLaunchSettings.Parse(["--port=2222"], configuration);

        result.Should().NotBeNull();
        result!.Port.Should().Be(2222);
        result.MyceliumUrl.Should().Be("http://configured-mycelium");
    }

    [Fact]
    public void Parse_WithNullConfiguration_ReadsFlagsOnly() =>
        ServiceLaunchSettings.Parse(Array.Empty<string>(), configuration: null).Should().BeNull();

    // A flag name carrying an invisible character is a different flag. Culture-sensitive matching
    // treats it as the same one and then cuts the value by position, leaking part of the flag into it.
    [Theory]
    [InlineData(SoftHyphen)]
    [InlineData(ZeroWidthJoiner)]
    public void Parse_WhenThePortFlagCarriesAnInvisibleCharacter_DoesNotTreatItAsThePortFlag(string invisible) =>
        ServiceLaunchSettings.Parse(
            [$"--po{invisible}rt=7111", "--myceliumUrl=https://localhost:7243"]).Should().BeNull();

    [Theory]
    [InlineData(SoftHyphen)]
    [InlineData(ZeroWidthJoiner)]
    public void Parse_WhenTheUrlFlagCarriesAnInvisibleCharacter_DoesNotYieldADamagedUrl(string invisible) =>
        ServiceLaunchSettings.Parse(
            ["--port=7111", $"--myceliumU{invisible}rl=https://localhost:7243"]).Should().BeNull();

    [Fact]
    public void UsageMessage_NamesEveryCommonFlag()
    {
        var usage = ServiceLaunchSettings.UsageMessage;

        usage.Should().Contain("--port")
            .And.Contain("--myceliumUrl")
            .And.Contain("--issuer")
            .And.Contain("--audience");
    }

    [Fact]
    public void UsageMessage_NamesTheCredentialsAsConfigurationSettings_NotFlags()
    {
        var usage = ServiceLaunchSettings.UsageMessage;

        usage.Should().NotContain("--token").And.NotContain("--verificationKey").And.NotContain("--apiKey");
        usage.Should().Contain("Token").And.Contain("VerificationKey").And.Contain("ApiKey");
    }

    [Fact]
    public void BuildUsageMessage_PlacesServiceFlagsAlongsideTheCommonOnes()
    {
        var usage = ServiceLaunchSettings.BuildUsageMessage(
            " --mode=<consumes|produces>",
            "\n  --mode         Whether the service consumes or produces");

        usage.Should().Contain("--port").And.Contain("--mode=<consumes|produces>");
        usage.Should().Contain("Whether the service consumes or produces");
    }
}
