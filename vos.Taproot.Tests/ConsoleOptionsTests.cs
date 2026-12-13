using Xunit;

namespace vos.Taproot.Tests;

[Collection(nameof(CliEnvVarCollection))]
public class ConsoleOptionsTests
{

    [Fact]
    public void Parse_WithNoArgs_ReturnsDefaultMyceliumUrl()
    {
        var options = ConsoleOptions.Parse(Array.Empty<string>());

        Assert.Equal("https://localhost:7243", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithMyceliumUrlArg_SetsMyceliumUrl()
    {
        var options = ConsoleOptions.Parse(new[] { "--mycelium-url=https://example.com:8080" });

        Assert.Equal("https://example.com:8080", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithMyceliumShortArg_SetsMyceliumUrl()
    {
        var options = ConsoleOptions.Parse(new[] { "--mycelium=https://example.com:9090" });

        Assert.Equal("https://example.com:9090", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithMyceliumUrlArg_CaseInsensitive()
    {
        var options = ConsoleOptions.Parse(new[] { "--MYCELIUM-URL=https://example.com" });

        Assert.Equal("https://example.com", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithMultipleArgs_UsesLastMyceliumUrl()
    {
        var options = ConsoleOptions.Parse(new[] {
            "--mycelium-url=https://first.com",
            "--mycelium=https://second.com"
        });

        Assert.Equal("https://second.com", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithUnrelatedArgs_IgnoresThem()
    {
        var options = ConsoleOptions.Parse(new[] {
            "--verbose",
            "--output=file.txt",
            "--mycelium-url=https://example.com"
        });

        Assert.Equal("https://example.com", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithEmptyMyceliumUrl_SetsEmptyString()
    {
        var options = ConsoleOptions.Parse(new[] { "--mycelium-url=" });

        Assert.Equal("", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithMalformedArg_IgnoresIt()
    {
        var options = ConsoleOptions.Parse(new[] { "--mycelium-url" });

        Assert.Equal("https://localhost:7243", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithPartialMatch_IgnoresIt()
    {
        var options = ConsoleOptions.Parse(new[] { "--mycelium-urls=https://example.com" });

        Assert.Equal("https://localhost:7243", options.MyceliumUrl);
    }

    [Fact]
    public void Parse_WithEnvVariable_UseEnvValue()
    {
        var originalValue = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", "https://env.example.com");

            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Equal("https://env.example.com", options.MyceliumUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", originalValue);
        }
    }

    [Fact]
    public void Parse_CommandLineOverridesEnvVariable()
    {
        var originalValue = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", "https://env.example.com");

            var options = ConsoleOptions.Parse(new[] { "--mycelium-url=https://cli.example.com" });

            Assert.Equal("https://cli.example.com", options.MyceliumUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", originalValue);
        }
    }

    [Fact]
    public void Parse_WithEmptyEnvVariable_UsesDefault()
    {
        var originalValue = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", "");

            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Equal("https://localhost:7243", options.MyceliumUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", originalValue);
        }
    }

    [Fact]
    public void Parse_WithWhitespaceEnvVariable_UsesDefault()
    {
        var originalValue = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", "   ");

            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Equal("https://localhost:7243", options.MyceliumUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", originalValue);
        }
    }

    [Fact]
    public void Parse_VosMyceliumUrlEnvVar_OverridesDefault()
    {
        var original = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", "https://custom-mycelium:9000");
            var options = ConsoleOptions.Parse(Array.Empty<string>());
            Assert.Equal("https://custom-mycelium:9000", options.MyceliumUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", original);
        }
    }

    [Fact]
    public void Parse_VosApiKeyFileEnvVar_ReadsTheKeyFromTheFileItNames()
    {
        WithKeyFile("vos_ak_from_the_file\n", () =>
        {
            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Equal("vos_ak_from_the_file", options.ApiKey);
        });
    }

    [Fact]
    public void Parse_VosApiKeyEnvVar_DoesNotSupplyTheKey()
    {
        WithKeyEnvironment(keyFile: null, key: "vos_ak_from_the_environment", () =>
        {
            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Null(options.ApiKey);
        });
    }

    [Fact]
    public void Parse_VosApiKeyFileNamingNoFile_IsRefusedNamingTheSetting()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"vos-key-{Guid.NewGuid():N}");
        WithKeyEnvironment(keyFile: missing, key: null, () =>
        {
            var refused = Assert.Throws<InvalidOperationException>(() => ConsoleOptions.Parse(Array.Empty<string>()));

            Assert.Contains("VOS_API_KEY_FILE", refused.Message);
            Assert.Contains(missing, refused.Message);
        });
    }

    [Fact]
    public void Parse_KeyFileHoldingOnlyWhitespace_GivesNoKey()
    {
        WithKeyFile(" \n", () =>
        {
            var options = ConsoleOptions.Parse(Array.Empty<string>());

            Assert.Null(options.ApiKey);
        });
    }

    [Fact]
    public void Parse_DefaultsApplyWhenNeitherEnvNorArgs()
    {
        var origUrl = Environment.GetEnvironmentVariable("VOS_MYCELIUM_URL");
        try
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", null);
            WithKeyEnvironment(keyFile: null, key: null, () =>
            {
                var options = ConsoleOptions.Parse(Array.Empty<string>());
                Assert.Equal("https://localhost:7243", options.MyceliumUrl);
                Assert.Null(options.ApiKey);
            });
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_MYCELIUM_URL", origUrl);
        }
    }

    [Theory]
    [InlineData("--api-key=from-command-line")]
    [InlineData("--apikey=from-command-line")]
    [InlineData("--API-KEY=from-command-line")]
    public void Parse_ApiKeyArgument_DoesNotSupplyTheKey(string argument)
    {
        WithKeyEnvironment(keyFile: null, key: null, () =>
        {
            var options = ConsoleOptions.Parse(new[] { argument });

            Assert.Null(options.ApiKey);
        });
    }

    [Fact]
    public void Parse_ApiKeyArgument_DoesNotReplaceTheKeyFromTheFile()
    {
        WithKeyFile("vos_ak_from_the_file", () =>
        {
            var options = ConsoleOptions.Parse(new[] { "--api-key=from-command-line" });

            Assert.Equal("vos_ak_from_the_file", options.ApiKey);
        });
    }

    private static void WithKeyFile(string contents, Action test)
    {
        var keyFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(keyFile, contents);
            WithKeyEnvironment(keyFile, key: null, test);
        }
        finally
        {
            File.Delete(keyFile);
        }
    }

    private static void WithKeyEnvironment(string? keyFile, string? key, Action test)
    {
        var originalKeyFile = Environment.GetEnvironmentVariable("VOS_API_KEY_FILE");
        var originalKey = Environment.GetEnvironmentVariable("VOS_API_KEY");
        try
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY_FILE", keyFile);
            Environment.SetEnvironmentVariable("VOS_API_KEY", key);
            test();
        }
        finally
        {
            Environment.SetEnvironmentVariable("VOS_API_KEY_FILE", originalKeyFile);
            Environment.SetEnvironmentVariable("VOS_API_KEY", originalKey);
        }
    }
}
