using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using vos.Hypha;
using vos.Hypha.Https;
using vos.Hypha.Tools.Intake;
using vos.PlatformClient;

var options = ConsoleOptions.Parse(args);
var settings = HyphaSettings.Parse(args, Environment.GetEnvironmentVariable);

if (settings.Transport == HyphaTransport.Https)
{
    var web = WebApplication.CreateBuilder(args);
    web.Services.AddIntakeService(settings.IntakeUrl, settings.PublicFormUrl);
    web.AddHttpsServer(new HttpsSettings(
        settings.HyphaUrl!, options.MyceliumUrl, settings.SignInServerUrl!, options.ApiKey, settings.HeldCallers, settings.PublicFormUrl));
    var app = web.Build();
    app.MapHttpsServer();
    await app.RunAsync();
    return;
}

var builder = Host.CreateApplicationBuilder(args);

// Standard output carries the protocol, so every log line goes to standard error.
builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddIntakeService(settings.IntakeUrl, settings.PublicFormUrl)
    .AddPlatformServer(ServerProgram.ClientFor(options.MyceliumUrl, options.ApiKey))
    .WithStdioServerTransport();

await builder.Build().RunAsync();
