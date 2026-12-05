using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using vos.Tests.Shared;
using Xunit;

namespace vos.BrokerContract.Tests.AgainstTheEngine;

public class APageIsPublishedOnTheTestSeedTests : IClassFixture<TheEngine>
{
    private const string Name = "Spring watch";
    private const string Title = "Springs at a glance";

    private static readonly object Description = new
    {
        title = Title,
        icon = "waves",
        sections = new object[] { new { title = "Watch", widgets = Array.Empty<object>() } },
    };

    private readonly TheEngine _engine;

    public APageIsPublishedOnTheTestSeedTests(TheEngine engine) => _engine = engine;

    [FactAgainstTheEngine]
    public async Task A_published_page_is_listed_once_and_read()
    {
        var model = await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20]);
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");

        var published = await PublishedAsync(server, model);
        var listed = await server.CallAsync("list_pages", new() { ["model"] = model.ToString() });
        var read = await server.CallAsync("read_page", new() { ["page"] = Name, ["model"] = model.ToString() });

        Answered(published).GetProperty("written").GetBoolean().Should().BeTrue();
        var pageId = Answered(published).GetProperty("page").GetProperty("id").GetString();
        listed.IsError.Should().BeFalse(listed.Text);
        var listedOnce = Answered(listed).GetProperty("pages").EnumerateArray().Where(page => page.GetProperty("name").GetString() == Name)
            .Should().ContainSingle().Subject;
        listedOnce.GetProperty("id").GetString().Should().Be(pageId);
        listedOnce.GetProperty("readable").GetBoolean().Should().BeTrue();
        read.IsError.Should().BeFalse(read.Text);
        Answered(read).GetProperty("readings").ValueKind.Should().Be(JsonValueKind.Array);
    }

    [FactAgainstTheEngine]
    public async Task A_page_removed_as_the_designer_removes_it_and_published_again_under_its_name_is_listed_once()
    {
        var model = await _engine.CreateModelFromAsync(TestSeeds.Catchments, $"Catchments {Guid.NewGuid():N}"[..20]);
        await using var server = await HyphaAgainstTheEngine.StartAsync(_engine, "editor");
        var first = await PublishedAsync(server, model);
        var pageId = Answered(first).GetProperty("page").GetProperty("id").GetGuid();

        await RemovedAsTheDesignerRemovesItAsync(model, pageId);
        var afterRemoval = await server.CallAsync("list_pages", new() { ["model"] = model.ToString() });
        var again = await PublishedAsync(server, model);
        var listed = await server.CallAsync("list_pages", new() { ["model"] = model.ToString() });

        afterRemoval.IsError.Should().BeFalse(afterRemoval.Text);
        NamesListed(afterRemoval).Should().NotContain(Name);
        Answered(again).GetProperty("written").GetBoolean().Should().BeTrue();
        listed.IsError.Should().BeFalse(listed.Text);
        NamesListed(listed).Where(name => name == Name).Should().ContainSingle();
    }

    private static async Task<ToolAnswer> PublishedAsync(HyphaAgainstTheEngine server, Guid model)
    {
        Dictionary<string, object?> Publishing(string? digest) => new()
        {
            ["description"] = Description, ["name"] = Name, ["model"] = model.ToString(),
            ["reason"] = "The board asked for one page of springs", ["preview"] = digest is null, ["confirm_digest"] = digest,
        };
        var previewed = await server.CallAsync("publish_page", Publishing(digest: null));
        previewed.IsError.Should().BeFalse(previewed.Text);
        Answered(previewed).GetProperty("refusals").GetArrayLength().Should().Be(0, previewed.Text);

        var published = await server.CallAsync("publish_page", Publishing(Answered(previewed).GetProperty("digest").GetString()));
        published.IsError.Should().BeFalse(published.Text);
        return published;
    }

    private async Task RemovedAsTheDesignerRemovesItAsync(Guid model, Guid pageId)
    {
        using var editor = await _engine.EditorOfAsync(model);
        var relationships = await editor.GetFromJsonAsync<JsonElement>("/api/relationships");
        var page = pageId.ToString();
        var onThePage = relationships.EnumerateArray()
            .Where(relationship => relationship.GetProperty("SubjectId").GetString() == page || relationship.GetProperty("TargetId").GetString() == page)
            .Select(relationship => relationship.GetProperty("Id").GetString())
            .ToList();
        onThePage.Should().NotBeEmpty();
        foreach (var relationship in onThePage)
            (await editor.DeleteAsync($"/api/relationships/{relationship}")).EnsureSuccessStatusCode();
        (await editor.DeleteAsync($"/api/things/{pageId}")).EnsureSuccessStatusCode();
    }

    private static IEnumerable<string?> NamesListed(ToolAnswer listed) =>
        Answered(listed).GetProperty("pages").EnumerateArray().Select(page => page.GetProperty("name").GetString());

    private static JsonElement Answered(ToolAnswer answer) => JsonDocument.Parse(answer.Text).RootElement;
}
