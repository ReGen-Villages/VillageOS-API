using vos.Tests.Shared;
using Xunit;

namespace vos.ContinuousIntegration.Tests;

public class AStalledDownloadIsGivenUpTests
{
    [Theory]
    [InlineData("GIT_HTTP_LOW_SPEED_LIMIT", 10_000)]
    [InlineData("GIT_HTTP_LOW_SPEED_TIME", 60)]
    public void Bug10777_git_gives_up_a_stalled_download_within_about_a_minute(string variable, int value)
    {
        var pipeline = File.ReadAllText(Path.Combine(RepositoryRoot.Find(), "azure-pipelines.yml"));

        Assert.Matches($@"- name: {variable}\r?\n\s+value: '{value}'", pipeline);
    }
}
