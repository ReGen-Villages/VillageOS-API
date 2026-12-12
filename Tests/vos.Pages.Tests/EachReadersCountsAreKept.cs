using System.Runtime.CompilerServices;
using vos.Tests.Shared;

namespace vos.Pages.Tests;

internal static class EachReadersCountsAreKept
{
    [ModuleInitializer]
    internal static void Set() => PageReader.CountsReportedTo = ReaderCounts.WrittenWhereTheRunSays();
}
