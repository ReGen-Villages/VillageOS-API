using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.ClearScript;
using Microsoft.ClearScript.V8;

[assembly: InternalsVisibleTo("vos.Pages.Tests")]
[assembly: InternalsVisibleTo("vos.Hypha.Tests")]

namespace vos.Pages;

// Lists and reads a model's pages with the binding reader the console uses, run in a JavaScript engine
// inside this process. One reader serves every person: it keeps nothing between two reads, and it lets
// one read in at a time, so reads by different people wait for each other.
public sealed class PageReader : IDisposable
{
    private const string BundleResource = "vos.Pages.reader.bundle.js";
    private const double BytesInAMebibyte = 1024 * 1024;
    private const int EngineMemoryCeilingMebibytes = 128;

    private static readonly JsonSerializerOptions s_listingOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly V8ScriptEngine _engine;
    private readonly SemaphoreSlim _oneReadAtATime = new(1, 1);
    private readonly Action<string>? _countsReportedTo;
    private long _calls;

    // Set by the test projects, so a run whose bundle counts the reader's lines can keep each reader's counts.
    internal static Action<string>? CountsReportedTo { get; set; }

    public PageReader(PageReaderOptions? options = null) : this(options, ReadBundle(), CountsReportedTo)
    {
    }

    internal PageReader(PageReaderOptions? options, string bundle, Action<string>? countsReportedTo)
    {
        options ??= new PageReaderOptions();
        _countsReportedTo = countsReportedTo;
        _engine = new V8ScriptEngine(
            new V8RuntimeConstraints { MaxOldSpaceSize = EngineMemoryCeilingMebibytes },
            V8ScriptEngineFlags.EnableTaskPromiseConversion);
        _engine.Execute(bundle);
        if (options.Warned is { } warned) _engine.Script.pageReader.tellWarningsTo(warned);
    }

    public Task<IReadOnlyList<PageListing>> ListPagesAsync(string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(() => ListedAsync<PageListing>(
            navigation => (string)_engine.Script.pageReader.listPages(navigation, language), reads, cancellation));

    public Task<IReadOnlyList<PageTakingPresses>> ListPagesTakingPressesAsync(IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(() => ListedAsync<PageTakingPresses>(
            navigation => (string)_engine.Script.pageReader.listPagesTakingPresses(navigation), reads, cancellation));

    private async Task<IReadOnlyList<Listed>> ListedAsync<Listed>(Func<string, string> listing, IPageReads reads, CancellationToken cancellation)
    {
        var navigation = await HoldAsync(NavigationSelector(), reads, cancellation);
        try
        {
            return JsonSerializer.Deserialize<List<Listed>>(listing(navigation), s_listingOptions)!;
        }
        finally
        {
            Release(navigation);
        }
    }

    // The Things a page compares, each of which it can be read for, in the language's name order.
    public Task<IReadOnlyList<PageScope>> ScopesOfAsync(string pageId, string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(() => ComparedAsync(pageId, language, reads, cancellation));

    private async Task<IReadOnlyList<PageScope>> ComparedAsync(string pageId, string language, IPageReads reads, CancellationToken cancellation)
    {
        var page = await HoldAsync(await PageSelectorAsync(pageId, [], reads, cancellation), reads, cancellation);
        try
        {
            var scopes = (string)_engine.Script.pageReader.scopesOf(page, pageId, language);
            return JsonSerializer.Deserialize<List<PageScope>>(scopes, s_listingOptions)!;
        }
        finally
        {
            Release(page);
        }
    }

    // A null scope reads the page across every Thing it compares, and the page's Things are fetched once for all the scopes.
    public Task<IReadOnlyList<string>> ReadPageAsync(
        string pageId, IReadOnlyList<string?> scopeIds, string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(() => ReadAsync(
            pageId, scopeIds, language, reads, cancellation, (_, _, _, readings) => Task.FromResult<IReadOnlyList<string>>(readings)));

    public Task<PageToDraw> ReadPageToDrawAsync(
        string pageId, IReadOnlyList<string?> scopeIds, string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(() => ReadAsync(pageId, scopeIds, language, reads, cancellation, async (page, selected, host, readings) =>
        {
            var from = (Task<object>)_engine.Script.pageReader.drawnFrom(
                page, pageId, JsonSerializer.Serialize(scopeIds), language, selected.ThingsJson, selected.RelationshipsJson, host);
            return new PageToDraw(readings, JsonSerializer.Deserialize<DrawnFrom>((string)await from, s_listingOptions)!);
        }));

    private async Task<T> ReadAsync<T>(
        string pageId, IReadOnlyList<string?> scopeIds, string language, IPageReads reads, CancellationToken cancellation,
        Func<string, SelectedThings, ReadsForTheEngine, List<string>, Task<T>> answer)
    {
        var selected = await reads.SelectAsync(await PageSelectorAsync(pageId, scopeIds, reads, cancellation), cancellation);
        var page = Hold(selected);
        try
        {
            var host = new ReadsForTheEngine(reads, cancellation);
            var answers = new List<string>(scopeIds.Count);
            foreach (var scopeId in scopeIds)
            {
                cancellation.ThrowIfCancellationRequested();
                var reading = (Task<object>)_engine.Script.pageReader.readPage(page, pageId, scopeId, language, host);
                answers.Add((string)await reading);
            }
            return await answer(page, selected, host, answers);
        }
        finally
        {
            Release(page);
        }
    }

    // Each input says where its value is held, which way the figure moves with it, and the way out of each state that judges the figure; the inputs left out come with the reason.
    public Task<string> InputsOfAsync(string thingId, string? figure, string language, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, async held =>
        {
            var host = new ReadsForTheEngine(reads, cancellation);
            return (string)await (Task<object>)_engine.Script.pageReader.inputsOfThing(held, thingId, figure, language, host);
        });

    public Task<string> ListInputsAsync(string thingId, string? figure, string language, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, async held =>
        {
            var host = new ReadsForTheEngine(reads, cancellation);
            return (string)await (Task<object>)_engine.Script.pageReader.listInputs(held, thingId, figure, language, host);
        });

    public Task<string> InputOfAsync(string thingId, string property, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, held =>
            Task.FromResult((string)_engine.Script.pageReader.inputOfThing(held, thingId, property)));

    public Task<string> FiguresOfAsync(string thingId, string language, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, async held =>
        {
            var host = new ReadsForTheEngine(reads, cancellation);
            return (string)await (Task<object>)_engine.Script.pageReader.figuresOfThing(held, thingId, language, host);
        });

    // The page's Things are fetched once for all the Things compared.
    public Task<string> ComparePageAsync(
        string pageId, IReadOnlyList<string> scopeIds, string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(async () =>
        {
            var held = await HoldAsync(await PageSelectorAsync(pageId, scopeIds, reads, cancellation), reads, cancellation);
            try
            {
                var host = new ReadsForTheEngine(reads, cancellation);
                return (string)await (Task<object>)_engine.Script.pageReader.comparePage(held, pageId, JsonSerializer.Serialize(scopeIds), language, host);
            }
            finally
            {
                Release(held);
            }
        });

    public Task<string> OriginOfAsync(string thingId, string property, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, held =>
            Task.FromResult((string)_engine.Script.pageReader.originOf(held, thingId, property)));

    // The figure is explained from the model alone; the model's own sentence for it is read from a page.
    public Task<string> ExplainAsync(string thingId, string figure, string language, IPageReads reads, CancellationToken cancellation) =>
        WithTheThingHeldAsync(thingId, reads, cancellation, async held =>
        {
            var host = new ReadsForTheEngine(reads, cancellation);
            return (string)await (Task<object>)_engine.Script.pageReader.explain(held, thingId, figure, language, host);
        });

    // A listed choice is keyed by its place in the page description, so its key holds only while the description is unchanged.
    public Task<string> ListActionsAsync(
        string pageId, string? widget, string? scopeId, string? row, int mostRows, string language, IPageReads reads, CancellationToken cancellation) =>
        WithThePageHeldAsync(pageId, scopeId, reads, cancellation, async (held, host) =>
            (string)await (Task<object>)_engine.Script.pageReader.listActions(held, pageId, widget, scopeId, row, mostRows, language, host));

    // Nothing is sent, and a choice or a form that asks a secret is refused before its answers are read.
    public Task<string> ComposePressAsync(
        string pageId, string widget, string? scopeId, string? row, string? choice, string answersJson, string language,
        IPageReads reads, CancellationToken cancellation) =>
        WithThePageHeldAsync(pageId, scopeId, reads, cancellation, async (held, host) =>
            (string)await (Task<object>)_engine.Script.pageReader.composePress(held, pageId, widget, scopeId, row, choice, answersJson, language, host));

    public Task<string> CheckFormAsync(
        string pageId, string widget, string? scopeId, string answersJson, string language, IPageReads reads, CancellationToken cancellation) =>
        WithThePageHeldAsync(pageId, scopeId, reads, cancellation, async (held, host) =>
            (string)await (Task<object>)_engine.Script.pageReader.checkForm(held, pageId, widget, scopeId, answersJson, language, host));

    // Stops at the first write refused.
    public Task<string> SendPressAsync(string writesJson, IPageWrites writes) =>
        InTheReadersWordsAsync(async () =>
            (string)await (Task<object>)_engine.Script.pageReader.sendPress(writesJson, new WritesForTheEngine(writes)));

    public Task<string> CheckDescriptionAsync(
        string? name, string descriptionJson, string? replaces, string language, IPageReads reads, CancellationToken cancellation) =>
        InTheReadersWordsAsync(async () =>
        {
            var held = await HoldAsync((string)_engine.Script.pageReader.selectorForDescription(name, descriptionJson), reads, cancellation);
            try
            {
                return (string)await (Task<object>)_engine.Script.pageReader.checkDescription(
                    held, name, descriptionJson, replaces, language, new ReadsForTheEngine(reads, cancellation));
            }
            finally
            {
                Release(held);
            }
        });

    public void Dispose()
    {
        if (_countsReportedTo is { } report
            && _engine.Evaluate("globalThis.__coverage__ === undefined ? null : JSON.stringify(globalThis.__coverage__)") is string counts)
            report(counts);
        _engine.Dispose();
        _oneReadAtATime.Dispose();
    }

    internal string PageRoleTheReaderUses() => (string)_engine.Script.pageReader.pageRole();

    private Task<string> WithThePageHeldAsync(
        string pageId, string? scopeId, IPageReads reads, CancellationToken cancellation, Func<string, ReadsForTheEngine, Task<string>> read) =>
        InTheReadersWordsAsync(async () =>
        {
            var held = await HoldAsync(await PageSelectorAsync(pageId, [scopeId], reads, cancellation), reads, cancellation);
            try
            {
                return await read(held, new ReadsForTheEngine(reads, cancellation));
            }
            finally
            {
                Release(held);
            }
        });

    internal double EngineMemoryInUseMebibytes()
    {
        _engine.CollectGarbage(exhaustive: true);
        return _engine.GetRuntimeHeapInfo().UsedHeapSize / BytesInAMebibyte;
    }

    private async Task<string> PageSelectorAsync(
        string pageId, IReadOnlyList<string?> scopeIds, IPageReads reads, CancellationToken cancellation)
    {
        var navigation = await HoldAsync(NavigationSelector(), reads, cancellation);
        try
        {
            return (string)_engine.Script.pageReader.selectorFor(navigation, pageId, JsonSerializer.Serialize(scopeIds));
        }
        finally
        {
            Release(navigation);
        }
    }

    private Task<string> WithTheThingHeldAsync(
        string thingId, IPageReads reads, CancellationToken cancellation, Func<string, Task<string>> read) =>
        InTheReadersWordsAsync(() => HeldAndReadAsync(thingId, reads, cancellation, read));

    private async Task<string> HeldAndReadAsync(
        string thingId, IPageReads reads, CancellationToken cancellation, Func<string, Task<string>> read)
    {
        var held = await HoldAsync((string)_engine.Script.pageReader.selectorForThing(thingId, "[]"), reads, cancellation);
        try
        {
            // An input a total reads is named from the kind of its members, so where a figure of the Thing has one that kind is loaded as well.
            var memberKinds = (string)_engine.Script.pageReader.memberKindsOf(held, thingId);
            if (memberKinds != "[]")
            {
                Release(held);
                held = await HoldAsync((string)_engine.Script.pageReader.selectorForThing(thingId, memberKinds), reads, cancellation);
            }
            return await read(held);
        }
        finally
        {
            Release(held);
        }
    }

    // The reader refuses by throwing inside the engine, and its words are what a caller is given.
    private async Task<T> InTheReadersWordsAsync<T>(Func<Task<T>> read)
    {
        await _oneReadAtATime.WaitAsync();
        try
        {
            return await read();
        }
        catch (ScriptEngineException refused)
        {
            const string errorPrefix = "Error: ";
            var words = refused.Message.StartsWith(errorPrefix, StringComparison.Ordinal) ? refused.Message[errorPrefix.Length..] : refused.Message;
            throw new PageNotReadException(words);
        }
        finally
        {
            _oneReadAtATime.Release();
        }
    }

    private string NavigationSelector() => (string)_engine.Script.pageReader.navigationSelector();

    private async Task<string> HoldAsync(string selectorJson, IPageReads reads, CancellationToken cancellation) =>
        Hold(await reads.SelectAsync(selectorJson, cancellation));

    private string Hold(SelectedThings selected)
    {
        var heldAs = Interlocked.Increment(ref _calls).ToString();
        _engine.Script.pageReader.hold(heldAs, selected.ThingsJson, selected.RelationshipsJson);
        return heldAs;
    }

    private void Release(string heldAs) => _engine.Script.pageReader.release(heldAs);

    private static string ReadBundle()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(BundleResource)
            ?? throw new InvalidOperationException($"The reader bundle is not embedded as {BundleResource}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
