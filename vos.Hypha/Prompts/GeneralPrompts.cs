using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using vos.Hypha.Registry;
using vos.Hypha.Tools;

namespace vos.Hypha.Prompts;

public sealed class GeneralPrompts(IServiceProvider services) : IPromptSource
{
    private const string Figure = "figure";

    private static readonly PromptArgument s_thing = new()
    {
        Name = "thing", Description = "The Thing, by its identifier or its name.", Required = true,
    };

    private static readonly PromptArgument s_model = new()
    {
        Name = ModelClients.Parameter, Description = "The model to ask, by its identifier or its name. Needed when the key reaches more than one.",
    };

    private static readonly GeneralPrompt[] s_prompts =
    [
        new(
            "follow_service_calls", "Follow the service calls on a Thing",
            "Shows which services the platform called on a Thing, how each call ended and what still waits.",
            ["show_calls"], s_thing, [],
            (thing, _) =>
            [
                $"Show me the service calls on the Thing {QuotedText.Of(thing)} with show_calls.",
                "Say which are finished, which still wait and for what, and which failed, with the reason each gives.",
            ]),
        new(
            "tune_figures", "Tune the figures a Thing derives",
            "Shows what a Thing's derived figures rest on, and proposes a change to an input before making it.",
            ["list_inputs", "explain", "set_input"],
            s_thing,
            [new() { Name = Figure, Description = "One derived figure, by the name of its property. Left out, every figure the Thing derives." }],
            (thing, asked) =>
            [
                $"Help me tune the figures the Thing {QuotedText.Of(thing)} derives"
                + (PromptText.Given(asked, Figure) is { } figure ? $", for the figure {QuotedText.Of(figure)}." : "."),
                "List what they rest on with list_inputs, and use explain for how a figure is worked out.",
                "Propose one input to change, with its value now, the new value and what it should do to the figures.",
                "Use set_input only after I say so, one input at a time, then show me the figures again.",
            ]),
        new(
            "compare_things", "Compare Things",
            "Sets Things side by side and says where they differ.",
            ["compare"],
            new() { Name = "things", Description = "Two to ten Things, each by its identifier or its name.", Required = true }, [],
            (things, _) =>
            [
                $"Compare these Things with compare: {QuotedText.Of(things)}.",
                "Say where they differ most, and which values one of them lacks.",
            ]),
    ];

    public async Task<IReadOnlyList<Prompt>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        var listed = new List<Prompt>();
        foreach (var prompt in s_prompts)
            if (await ToolListing.AreAvailableAsync(prompt.Tools, caller, services))
                listed.Add(new Prompt
                {
                    Name = prompt.Name, Title = prompt.Title, Description = prompt.Description,
                    Arguments = [prompt.Subject, .. prompt.Narrowing, s_model, PromptText.Language],
                });
        return listed;
    }

    public async Task<GetPromptResult?> GetAsync(Caller caller, GetPromptRequestParams asked, CancellationToken cancellationToken)
    {
        if (s_prompts.FirstOrDefault(prompt => prompt.Name == asked.Name) is not { } found
            || !await ToolListing.AreAvailableAsync(found.Tools, caller, services))
            return null;

        var named = PromptText.Given(asked, found.Subject.Name)
            ?? throw new McpException($"The prompt '{found.Name}' needs `{found.Subject.Name}`.");
        return PromptText.Asking(asked, PromptText.Given(asked, ModelClients.Parameter), found.Lines(named, asked));
    }

    private sealed record GeneralPrompt(
        string Name, string Title, string Description, string[] Tools, PromptArgument Subject, PromptArgument[] Narrowing,
        Func<string, GetPromptRequestParams, string[]> Lines);
}
