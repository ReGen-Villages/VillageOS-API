using System.Runtime.CompilerServices;
using vos.Pages;
using vos.Tests.Shared;

namespace vos.Hypha.Tests;

internal static class EachReadersCountsAreKept
{
    [ModuleInitializer]
    internal static void Set() => PageReader.CountsReportedTo = ReaderCounts.WrittenWhereTheRunSays();
}
