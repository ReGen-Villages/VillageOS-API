using System.Globalization;
using vos.Service.Intake.Models;

namespace vos.Service.Intake.Services;

// The areas are read from the kept file each time they are shown, so what is held in memory is only what a person chose.
public sealed class AssistedBoundaryFiles(
    AssistedSubmissions assisted, UnsentFiles files, HeldDeclarations declarations, ILogger<AssistedBoundaryFiles> logger)
{
    public async Task<IResult> AddAsync(HttpContext context, AssistedPageWords words, string link, IFormFile? file)
    {
        if (BoundaryFiles.WhyRefused(file) is { } refusal) return AskForAnother(context, words, link, refusal);
        try
        {
            IReadOnlyList<ChosenSite> areas;
            await using (var bytes = file!.OpenReadStream())
                areas = await AreasAsync(Path.GetFileName(file.FileName), bytes, context.RequestAborted);
            if (areas.Count == 0)
                return AskForAnother(context, words, link, new Refusal(RefusalCode.LayerFileUnreadable, "The file holds no area."));
            var hasAPlace = await HasAPlaceForTheFileAsync(context.RequestAborted);

            if (await files.KeepAsync(file, context.RequestAborted) is not { } kept)
            {
                logger.LogWarning("A file was refused because the unsent files hold as much as this service keeps");
                return TryAgainLater(words, link);
            }
            return assisted.Add(link, kept)
                ? AssistedSubmissionPage.AskWhichSites(words, link, areas, hasAPlace)
                : AssistedSubmissionPage.NothingHere(words);
        }
        catch (SubmissionError error)
        {
            return AskForAnother(context, words, link, error.AsRefusal());
        }
        catch (Exception error) when (IsTheModelNotAnswering(error, context))
        {
            return NotMeasured(words, link, error);
        }
    }

    public async Task<IResult> AskWhichSitesAsync(HttpContext context, AssistedPageWords words, AssistedSubmission held)
    {
        try
        {
            return AssistedSubmissionPage.AskWhichSites(
                words, held.Link, await AreasAsync(held.File!, context.RequestAborted),
                await HasAPlaceForTheFileAsync(context.RequestAborted));
        }
        catch (Exception error) when (IsTheModelNotAnswering(error, context))
        {
            return NotMeasured(words, held.Link, error);
        }
    }

    public async Task<IResult> ChooseAsync(
        HttpContext context, AssistedPageWords words, AssistedSubmission held, IReadOnlyList<string?> ticked)
    {
        try
        {
            var areas = await AreasAsync(held.File!, context.RequestAborted);
            var most = (await declarations.ReadAsync(
                FormOptionsReader.Selector(), FormOptionsReader.Read, context.RequestAborted)).MostSitesStudiedTogether;
            if (Chosen(ticked, areas.Count) is not { Count: > 0 } chosen || chosen.Count > most)
            {
                IntakeEndpoints.LogRefusal(context, "the ticked sites cannot be sent");
                return AssistedSubmissionPage.AskWhichSites(
                    words, held.Link, areas, await HasAPlaceForTheFileAsync(context.RequestAborted),
                    Stating(words, words.TickOneToMost, most), StatusCodes.Status400BadRequest);
            }

            return assisted.Choose(held.Link, held.File!, [.. chosen.Select(index => areas[index])])
                ? AssistedSubmissionPage.SitesChosen(words)
                : AssistedSubmissionPage.NothingHere(words);
        }
        catch (Exception error) when (IsTheModelNotAnswering(error, context))
        {
            return NotMeasured(words, held.Link, error);
        }
    }

    private async Task<bool> HasAPlaceForTheFileAsync(CancellationToken cancellation) =>
        await declarations.ReadAsync(
            SharedDocumentReader.DeclarationSelector(), SharedDocumentReader.ReadDeclarations, cancellation) is not null;

    private static SortedSet<int>? Chosen(IReadOnlyList<string?> ticked, int areas)
    {
        var chosen = new SortedSet<int>();
        foreach (var value in ticked)
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index >= areas) return null;
            chosen.Add(index);
        }
        return chosen;
    }

    private async Task<IReadOnlyList<ChosenSite>> AreasAsync(UnsentFile kept, CancellationToken cancellation)
    {
        await using var bytes = files.Open(kept);
        return await AreasAsync(kept.FileName, bytes, cancellation);
    }

    private async Task<IReadOnlyList<ChosenSite>> AreasAsync(string fileName, Stream bytes, CancellationToken cancellation)
    {
        var shapes = LayerFileReader.ReadEvery(fileName, bytes);
        var method = await BoundaryFiles.AreaMethodAsync(declarations, cancellation);
        return [.. BoundaryFiles.LargestFirst(shapes, method)
            .Select(area => new ChosenSite(shapes[area.Shape].Name, area.Part, area.Boundary, area.Hectares))];
    }

    private static IResult AskForAnother(HttpContext context, AssistedPageWords words, string link, Refusal refusal)
    {
        IntakeEndpoints.LogRefusal(context, refusal.Error);
        return refusal.Code switch
        {
            RefusalCode.FileTooLarge => AssistedSubmissionPage.AskForAFile(words, link,
                Stating(words, words.FileTooLarge, SharedDocumentService.MaximumFileMegabytes), StatusCodes.Status413PayloadTooLarge),
            RefusalCode.FieldTooMany => AssistedSubmissionPage.AskForAFile(words, link,
                Stating(words, words.TooManyCorners, SubmissionLimits.MostBoundaryCorners), StatusCodes.Status400BadRequest),
            _ => AssistedSubmissionPage.AskForAFile(words, link, words.NoBoundaryInTheFile, StatusCodes.Status400BadRequest),
        };
    }

    private IResult NotMeasured(AssistedPageWords words, string link, Exception error)
    {
        logger.LogError(error, "A file could not be measured: {Reason}", error.Message);
        return TryAgainLater(words, link);
    }

    private static IResult TryAgainLater(AssistedPageWords words, string link) =>
        AssistedSubmissionPage.AskForAFile(words, link, words.TryAgainLater, StatusCodes.Status503ServiceUnavailable);

    private static string Stating(AssistedPageWords words, string sentence, long figure) =>
        string.Format(sentence, figure.ToString("N0", CultureInfo.GetCultureInfo(words.Language)));

    private static bool IsTheModelNotAnswering(Exception error, HttpContext context) =>
        error is ModelNotSeededError or HttpRequestException
        || (error is TaskCanceledException && !context.RequestAborted.IsCancellationRequested);
}
