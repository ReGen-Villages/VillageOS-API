using System.Globalization;

namespace vos.Tests.Shared;

// Runs a body under a chosen regional format, so a test's result does not depend on the machine's
// settings. Without forcing the culture such a test passes on an en-US build agent and only fails on a
// machine set to another region.
//
//   CommaDecimal — prove that reading or writing a number does not depend on the regional format. Under
//   nl-NL "30.5" parses as 305 unless the invariant culture is used, because the dot reads as a thousands
//   separator and no error is raised.
//
//   DottedTime — prove the same of writing a time. Under fi-FI the ":" in a format such as HH:mm is
//   written as ".".
public static class TestCulture
{
    public static readonly CultureInfo CommaDecimal = new("nl-NL");

    public static readonly CultureInfo DottedTime = new("fi-FI");

    public static T In<T>(CultureInfo culture, Func<T> body)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    public static async Task InAsync(CultureInfo culture, Func<Task> body)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    public static async Task<T> InAsync<T>(CultureInfo culture, Func<Task<T>> body)
    {
        var original = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            return await body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
