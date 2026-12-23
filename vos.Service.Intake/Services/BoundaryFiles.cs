using vos.Service.Intake.Helpers;
using vos.Service.Intake.Models;
using vos.Service.Shared.Geometry;

namespace vos.Service.Intake.Services;

// Part is stated only where one shape of the file holds several areas.
public sealed record FileArea(int Shape, int? Part, IReadOnlyList<BoundaryPoint> Boundary, double Hectares);

public static class BoundaryFiles
{
    public static Refusal? WhyRefused(IFormFile? file) => file switch
    {
        null or { Length: 0 } => new Refusal(RefusalCode.NoFile, "The form carries no 'file', or an empty one."),
        { Length: > SharedDocumentService.MaximumFileBytes } => new Refusal(RefusalCode.FileTooLarge,
            $"A file may be at most {SharedDocumentService.MaximumFileMegabytes} MB.",
            Refusal.With(("megabytes", SharedDocumentService.MaximumFileMegabytes))),
        _ => null,
    };

    public static async Task<AreaMethod> AreaMethodAsync(HeldDeclarations declarations, CancellationToken cancellation) =>
        (await declarations.ReadAsync(
            DeclaredVocabularyReader.AreaMethodSelector(), DeclaredVocabularyReader.AreaMethod, cancellation)).Formula;

    public static IReadOnlyList<FileArea> LargestFirst(IReadOnlyList<FileShape> shapes, AreaMethod method) =>
        shapes
            .SelectMany((shape, index) => shape.Outlines.Select((outline, part) => new FileArea(
                index,
                shape.Outlines.Count > 1 ? part + 1 : null,
                outline,
                BorderArea.Hectares(BoundaryGeometry.Corners(outline), method))))
            .OrderByDescending(area => area.Hectares)
            .ToList();
}
