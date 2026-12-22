using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace vos.Service.Intake;

public static class AssistedSubmissionPage
{
    private const string Style =
        "body{font:16px/1.5 system-ui,sans-serif;max-width:36rem;margin:2rem auto;padding:0 1rem}"
        + "input,button{font:inherit;padding:.5rem;margin:.25rem 0}"
        + ".refused{border-left:4px solid #b00020;padding-left:.75rem}";

    private static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; "
        + "form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

    public static IResult AskForTheCode(string emailAddress, string? refusal = null) =>
        Page("Enter your code", $"""
            {Refused(refusal)}
            <p>An assistant asked to send a submission in your name. We sent a six-figure code to <strong>{Encoded(emailAddress)}</strong>.</p>
            <p><strong>Type the code only if you asked the assistant for this yourself.</strong> If you did not, close this page.</p>
            <form method="post">
              <label for="code">Code</label><br>
              <input id="code" name="code" inputmode="numeric" autocomplete="one-time-code" maxlength="6" required><br>
              <button type="submit">Confirm the code</button>
            </form>
            """, refusal is null ? StatusCodes.Status200OK : StatusCodes.Status403Forbidden);

    public static IResult AskForAFile(string link) =>
        Page("Your address is confirmed", $"""
            <p>You can close this page and return to the assistant.</p>
            <p>If you have a file with the boundary of the land, you can add it here first.</p>
            <form method="post" action="{Encoded(link)}/file" enctype="multipart/form-data">
              <label for="file">Boundary file</label><br>
              <input id="file" name="file" type="file" required><br>
              <button type="submit">Add the file</button>
            </form>
            """, StatusCodes.Status200OK);

    public static IResult NothingHere() =>
        Page("This page has ended", "<p>Return to the assistant and ask it to start again.</p>", StatusCodes.Status404NotFound);

    private static IResult Page(string title, string body, int status) =>
        new Answer(Results.Content($"""
            <!doctype html>
            <html lang="en">
            <head><meta charset="utf-8"><meta name="viewport" content="width=device-width"><title>{title}</title><style>{Style}</style></head>
            <body><h1>{title}</h1>
            {body}
            </body>
            </html>
            """, "text/html; charset=utf-8", statusCode: status));

    private static string Refused(string? refusal) => refusal is null ? "" : $"<p class=\"refused\" role=\"alert\">{Encoded(refusal)}</p>";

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
