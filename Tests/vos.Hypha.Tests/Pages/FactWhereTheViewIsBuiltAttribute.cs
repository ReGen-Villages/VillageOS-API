using vos.Hypha.Tools.Pages;
using Xunit;

namespace vos.Hypha.Tests.Pages;

internal static class TheView
{
    public static string? WhyNotRun => PageView.IsBuilt
        ? null
        : "This build holds no page view, so this case did not run. Build it with node vos.Pages/bundle/buildPageView.mjs, then build again.";
}

public sealed class FactWhereTheViewIsBuiltAttribute : FactAttribute
{
    public FactWhereTheViewIsBuiltAttribute() => Skip = TheView.WhyNotRun;
}

public sealed class TheoryWhereTheViewIsBuiltAttribute : TheoryAttribute
{
    public TheoryWhereTheViewIsBuiltAttribute() => Skip = TheView.WhyNotRun;
}
