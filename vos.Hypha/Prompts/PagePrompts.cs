using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Hypha.Tools;
using vos.Hypha.Tools.Pages;
using vos.Pages;
using vos.PlatformClient;

namespace vos.Hypha.Prompts;

public sealed class PagePrompts(PageReader reader, IServiceProvider services) : IPromptSource
{
    private const string NamePrefix = "page_";

    private static readonly string[] s_tools = ["read_page", "list_actions", "press"];

    public async Task<IReadOnlyList<Prompt>> ListAsync(Caller caller, CancellationToken cancellationToken) =>
        [.. (await PagesAsync(caller, cancellationToken)).Select(listed => new Prompt
        {
            Name = listed.PromptName,
            Title = listed.Model is { } model ? $"{listed.Page.Title} ({model.Name})" : listed.Page.Title,
            Description = Described(listed.Page),
            Arguments = [PromptText.Language],
        })];

    public async Task<GetPromptResult?> GetAsync(Caller caller, GetPromptRequestParams asked, CancellationToken cancellationToken)
    {
        if (!asked.Name.StartsWith(NamePrefix, StringComparison.Ordinal)) return null;
        if ((await PagesAsync(caller, cancellationToken)).FirstOrDefault(listed => listed.PromptName == asked.Name) is not { } found) return null;

        return PromptText.Asking(asked, found.Model?.Id.ToString(),
            $"Work through one page with me: the page {found.Page.Id}, titled {QuotedText.Of(found.Page.Title)}.",
            "Read it with read_page, then list what waits on it and what it offers with list_actions.",
            "Propose one thing to do and say what it would write.",
            "Use press only after I say so, for one choice or one form at a time, then say what was written and what still waits.");
    }

    private async Task<IReadOnlyList<ListedPage>> PagesAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (!await ToolListing.AreAvailableAsync(s_tools, caller, services)) return [];

        var listed = new List<ListedPage>();
        foreach (var model in caller.Models)
        {
            var reads = await MyceliumPageReads.WithholdingPersonalDetailsAsync(model.Client);
            foreach (var page in await reader.ListPagesTakingPressesAsync(reads, cancellationToken))
                listed.Add(new ListedPage(page, model.Named));
        }
        return listed;
    }

    private static string Described(PageTakingPresses page)
    {
        var said = new List<string> { "Works through this page and proposes each change before making it." };
        if (page.WaitingStates.Count > 0) said.Add($"Rows wait in: {string.Join(", ", page.WaitingStates)}.");
        if (page.Choices.Count > 0) said.Add($"It offers: {string.Join(", ", page.Choices)}.");
        return string.Join(' ', said);
    }

    // Models seeded from one template hold one page under one identifier, so a key that reaches several names the model too.
    private sealed record ListedPage(PageTakingPresses Page, ReachableModel? Model)
    {
        public string PromptName => Model is { } model ? $"{NamePrefix}{Page.Id}_{model.Id}" : $"{NamePrefix}{Page.Id}";
    }
}
