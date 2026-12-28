using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace vos.Service.Intake;

public static class AssistedSubmissionPage
{
    private const string Style =
        "body{font:16px/1.5 system-ui,sans-serif;max-width:36rem;margin:2rem auto;padding:0 1rem}"
        + "input,button{font:inherit;padding:.5rem;margin:.25rem 0}"
        + "ul{list-style:none;padding:0}"
        + ".refused{border-inline-start:4px solid #b00020;padding-inline-start:.75rem}";

    private static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; "
        + "form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    public static string AddressOf(string link) => $"/submissions/assisted/{link}";

    public static IResult AskForTheCode(
        AssistedPageWords words, AssistedSubmission held, string? refusal = null, int status = StatusCodes.Status200OK) =>
        Page(words, words.EnterYourCode, $"""
            {Refused(refusal)}
            <p>{string.Format(Encoded(words.CodeSentTo), $"<strong dir=\"ltr\">{Encoded(held.EmailAddress)}</strong>")}</p>
            <p><strong>{Encoded(words.OnlyIfYouAsked)}</strong></p>
            <form method="post" action="{Encoded(AddressOf(held.Link))}">
              <label for="code">{Encoded(words.SixFigureCode)}</label><br>
              <input id="code" name="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" dir="ltr" required><br>
              <button type="submit">{Encoded(words.ConfirmTheCode)}</button>
            </form>
            """, status);

    public static IResult AskForAFile(
        AssistedPageWords words, string link, string? refusal = null, int status = StatusCodes.Status200OK) =>
        Page(words, words.AddressConfirmed, $"""
            {Refused(refusal)}
            <p>{Encoded(words.ReturnToTheAssistant)}</p>
            <p>{Encoded(words.AddAFileFirst)}</p>
            {FileForm(words, link)}
            """, status);

    public static IResult AskWhichSites(
        AssistedPageWords words, string link, IReadOnlyList<ChosenSite> areas, bool hasAPlaceForTheFile,
        string? refusal = null, int status = StatusCodes.Status200OK) =>
        Page(words, words.ChooseTheSites, $"""
            {Refused(refusal)}
            {(hasAPlaceForTheFile ? "" : $"<p><strong>{Encoded(words.FileIsNotKept)}</strong></p>")}
            <form method="post" action="{Encoded(AddressOf(link))}/sites">
              <ul>
            {string.Join('\n', areas.Select((area, index) => TickBox(words, area, index)))}
              </ul>
              <button type="submit">{Encoded(words.UseTheseSites)}</button>
            </form>
            <p>{Encoded(words.OrAnotherFile)}</p>
            {FileForm(words, link)}
            """, status);

    public static IResult SitesChosen(AssistedPageWords words) =>
        Page(words, words.SitesAreReady, $"<p>{Encoded(words.ReturnToTheAssistant)}</p>", StatusCodes.Status200OK);

    public static IResult NothingHere(AssistedPageWords words) =>
        Page(words, words.PageHasEnded, $"<p>{Encoded(words.StartAgain)}</p>", StatusCodes.Status404NotFound);

    private static string FileForm(AssistedPageWords words, string link) => $"""
            <form method="post" action="{Encoded(AddressOf(link))}/file" enctype="multipart/form-data">
              <label for="file">{Encoded(words.BoundaryFile)}</label><br>
              <input id="file" name="file" type="file" accept=".kml,.kmz,.geojson,.json,.gpx" required><br>
              <button type="submit">{Encoded(words.AddTheFile)}</button>
            </form>
            """;

    private static string TickBox(AssistedPageWords words, ChosenSite area, int index)
    {
        var name = $"{area.Name ?? words.UnnamedArea} {area.Part}".TrimEnd();
        var hectares = $"{area.Hectares.ToString("N1", CultureInfo.GetCultureInfo(words.Language))} {words.Hectares}";
        return $"""
                <li><label><input type="checkbox" name="site" value="{index}"{(index == 0 ? " checked" : "")}> <bdi>{Encoded(name)}</bdi> · <bdi>{Encoded(hectares)}</bdi></label></li>
            """;
    }

    private static string Refused(string? refusal) =>
        refusal is null ? "" : $"<p class=\"refused\" role=\"alert\">{Encoded(refusal)}</p>";

    private static IResult Page(AssistedPageWords words, string title, string body, int status) =>
        new Answer(Results.Content($"""
            <!doctype html>
            <html lang="{words.Language}" dir="{(words.RightToLeft ? "rtl" : "ltr")}">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{Encoded(title)}</title><style>{Style}</style></head>
            <body><h1>{Encoded(title)}</h1>
            {body}
            </body>
            </html>
            """, "text/html; charset=utf-8", statusCode: status));

    private static string Encoded(string value) => WebUtility.HtmlEncode(value);

    private sealed class Answer(IResult page) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            return page.ExecuteAsync(context);
        }
    }
}
