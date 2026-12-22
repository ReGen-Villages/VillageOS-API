using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace vos.Service.Intake;

public static class AssistedSubmissionPage
{
    private const string Style =
        "body{font:16px/1.5 system-ui,sans-serif;max-width:36rem;margin:2rem auto;padding:0 1rem}"
        + "input,button{font:inherit;padding:.5rem;margin:.25rem 0}"
        + ".refused{border-inline-start:4px solid #b00020;padding-inline-start:.75rem}";

    private static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; "
        + "form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    public static IResult AskForTheCode(AssistedPageWords words, string emailAddress) =>
        CodeForm(words, emailAddress, "", StatusCodes.Status200OK);

    public static IResult AskForTheCodeAgain(AssistedPageWords words, string emailAddress) =>
        CodeForm(words, emailAddress, $"<p class=\"refused\" role=\"alert\">{Encoded(words.CodeNotAccepted)}</p>", StatusCodes.Status403Forbidden);

    public static IResult AskForAFile(AssistedPageWords words, string link) =>
        Page(words, words.AddressConfirmed, $"""
            <p>{Encoded(words.ReturnToTheAssistant)}</p>
            <p>{Encoded(words.AddAFileFirst)}</p>
            <form method="post" action="{Encoded(link)}/file" enctype="multipart/form-data">
              <label for="file">{Encoded(words.BoundaryFile)}</label><br>
              <input id="file" name="file" type="file" required><br>
              <button type="submit">{Encoded(words.AddTheFile)}</button>
            </form>
            """, StatusCodes.Status200OK);

    public static IResult NothingHere(AssistedPageWords words) =>
        Page(words, words.PageHasEnded, $"<p>{Encoded(words.StartAgain)}</p>", StatusCodes.Status404NotFound);

    private static IResult CodeForm(AssistedPageWords words, string emailAddress, string refusal, int status) =>
        Page(words, words.EnterYourCode, $"""
            {refusal}
            <p>{string.Format(Encoded(words.CodeSentTo), $"<strong dir=\"ltr\">{Encoded(emailAddress)}</strong>")}</p>
            <p><strong>{Encoded(words.OnlyIfYouAsked)}</strong></p>
            <form method="post">
              <label for="code">{Encoded(words.SixFigureCode)}</label><br>
              <input id="code" name="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" dir="ltr" required><br>
              <button type="submit">{Encoded(words.ConfirmTheCode)}</button>
            </form>
            """, status);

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
