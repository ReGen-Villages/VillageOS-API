using Microsoft.AspNetCore.Mvc;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Serilog;
using vos.Service.Intake;
using vos.Service.Intake.Configuration;
using vos.Service.Intake.Models;
using vos.Service.Intake.Services;
using vos.Service.Shared;
using vos.Service.Shared.Geometry;
using vos.Service.Shared.Hosting;

namespace vos.Service.Intake;

internal static class IntakeEndpoints
{
    // The service does not register with Mycelium and is not reachable through the endpoint-forward route.
    // That route resolves where to forward from data in the model, so anything the model happens to name
    // would be within reach of whoever can call it. Submission stays a program of its own, holding its own
    // credential, so the anonymous route below is one service open rather than every endpoint in the model.
    //
    // No route but the change of a site's study, which takes a sign-in to the platform, checks an inbound
    // credential, and that is the decision rather than an omission: a submission comes from someone who holds
    // none. A verification key wired up but demanded nowhere would read as protection and be none. What stands
    // in its place is in AddressVerification, SubmissionTicket, SubmissionRate and SubmissionLimits.
    public static void MapIntakeEndpoints(this WebApplication app)
    {
        MapForm(app);
        MapFormDescription(app);
        MapParcelAtPosition(app);
        MapPlaceSearch(app);
        MapPlotsInView(app);
        MapBorderElevation(app);
        MapVerification(app);
        MapTicket(app);
        MapAssistedSubmission(app);
        MapSubmission(app);
        MapFindings(app);
        MapStudySteps(app);
        MapFindingsReduction(app);
        MapStudyChanges(app);
        MapEntrances(app);
        MapZones(app);
        MapLayoutRequests(app);
        MapBasemapTiles(app);
        MapDocumentUpload(app);
        MapDocumentList(app);
        MapDocumentRemoval(app);
        MapFileRead(app);
    }

    private static void MapForm(WebApplication app)
    {
        // What a form draws itself with. The page asking holds no credential and so cannot read the model for
        // itself, and publishing that read would hand a stranger every Thing in it — so the service reads it
        // under its own credential and answers with the categories a submission may name and the imagery a map
        // may draw on, and nothing else.
        app.MapGet("/submissions/form", async (
            HttpContext context, HeldDeclarations declarations, ILogger<SubmissionIntakeService> logger) =>
        {
            try
            {
                return Results.Ok(await declarations.ReadAsync(
                    FormOptionsReader.Selector(), FormOptionsReader.Read, context.RequestAborted));
            }
            // A model nobody seeded is a fault in the deployment rather than in the request, answered the way
            // a submission into one is: the caller is a stranger's browser and is told neither what is wrong
            // nor anything about the model it asked about.
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A form could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    private static void MapFormDescription(WebApplication app) =>
        app.MapGet("/submissions/form-description", () => Results.Ok(new { fields = SubmissionLimits.Fields }))
            .RequireRateLimiting(SubmissionRate.PolicyName);

    private static void MapParcelAtPosition(WebApplication app)
    {
        // The legal parcel at a position somebody clicked, before any site exists — which is why the route,
        // like the form, demands no credential: the click is the first act. What bounds it is the same rate
        // limit as everything here, plus the register's own declared bounds, refused before any outbound call.
        app.MapPost("/submissions/parcel-at-position", async (
            HttpContext context, PositionLookupService lookups, ILogger<SubmissionIntakeService> logger) =>
        {
            var asked = await ReadAsync<ParcelAsked>(context);
            if (asked?.Latitude is not { } latitude || asked.Longitude is not { } longitude
                || latitude is < -90 or > 90 || longitude is < -180 or > 180)
                return Refused(context, "the position was missing or not one",
                    Results.BadRequest(new Refusal(RefusalCode.PositionMissing, "'latitude' and 'longitude' are both needed, in degrees.")));

            try
            {
                var answered = await lookups.ParcelAtAsync(latitude, longitude, context.RequestAborted);
                return answered.Outcome switch
                {
                    LookupOutcome.Found => Results.Ok(new
                    {
                        boundary = answered.Parcel!.Boundary,
                        attribution = answered.Parcel.Attribution,
                    }),
                    LookupOutcome.NothingAvailable => Results.Json(
                        new Refusal(RefusalCode.NoParcel, PositionLookupService.NoParcelAvailable),
                        statusCode: StatusCodes.Status404NotFound),
                    _ => Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment."),
                };
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A parcel lookup could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static void MapPlaceSearch(WebApplication app)
    {
        // Place names for what somebody typed while looking for their land, so a page can put the pin where
        // they mean without asking for coordinates.
        app.MapPost("/submissions/place-search", async (
            HttpContext context, PositionLookupService lookups, ILogger<SubmissionIntakeService> logger) =>
        {
            var asked = await ReadAsync<PlacesAsked>(context);
            var query = asked?.Query?.Trim();
            if (string.IsNullOrEmpty(query) || query.Length > SubmissionLimits.LongestText)
                return Refused(context, "the search had no query a place could be found for",
                    Results.BadRequest(new Refusal(RefusalCode.QueryMissing, "'query' is missing: there is nothing to search for.")));

            try
            {
                var answered = await lookups.PlacesAsync(query, context.RequestAborted);
                return answered.Outcome switch
                {
                    LookupOutcome.Found => Results.Ok(new
                    {
                        places = answered.Places!.Places,
                        attribution = answered.Places.Attribution,
                    }),
                    LookupOutcome.NothingAvailable => Results.Json(
                        new Refusal(RefusalCode.NoSearch, PositionLookupService.NoSearchAvailable),
                        statusCode: StatusCodes.Status404NotFound),
                    _ => Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment."),
                };
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A place search could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static void MapPlotsInView(WebApplication app)
    {
        // A register's plots inside the map in view, for a page to offer as borders before any site exists.
        app.MapPost("/submissions/plots-in-view", async (
            HttpContext context, PositionLookupService lookups, ILogger<SubmissionIntakeService> logger) =>
        {
            var asked = await ReadAsync<PlotsAsked>(context);
            if (asked is not { SouthLatitude: { } south, WestLongitude: { } west, NorthLatitude: { } north, EastLongitude: { } east }
                || south is < -90 or > 90 || north is < -90 or > 90 || west is < -180 or > 180 || east is < -180 or > 180
                || south >= north || west >= east)
                return Refused(context, "the view was missing or not a box",
                    Results.BadRequest(new Refusal(RefusalCode.PositionMissing,
                        "'southLatitude', 'westLongitude', 'northLatitude' and 'eastLongitude' are all needed, in degrees, south below north and west of east.")));

            try
            {
                var answered = await lookups.PlotsInViewAsync(
                    new DeclaredBounds(south, north, west, east), asked.Zoom ?? 0, context.RequestAborted);
                return answered.Outcome switch
                {
                    LookupOutcome.Found => Results.Ok(new
                    {
                        plots = answered.Plots!.Plots,
                        attributions = answered.Plots.Attributions,
                    }),
                    LookupOutcome.NothingAvailable => Results.Json(
                        new Refusal(RefusalCode.NoPlots, PositionLookupService.NoPlotsAvailable),
                        statusCode: StatusCodes.Status404NotFound),
                    _ => Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment."),
                };
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "The plots in view could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static void MapBorderElevation(WebApplication app)
    {
        // How high the land inside a finished border sits, before any site exists, so the Location page can
        // show the same figures the site will keep when it is submitted.
        app.MapPost("/submissions/border-elevation", async (
            HttpContext context, PositionLookupService lookups, ILogger<SubmissionIntakeService> logger) =>
        {
            if (context.Request.ContentLength > SubmissionLimits.MaximumBodyBytes)
                return Refused(context, "the body is beyond the cap",
                    Results.Json(
                        new Refusal(RefusalCode.SubmissionTooLarge, "The border is larger than this service takes."),
                        statusCode: StatusCodes.Status413PayloadTooLarge));

            var border = (await ReadJsonAsync<ElevationAsked>(context))?.Boundary;
            if (border is null || border.Count < SubmissionLimits.FewestBoundaryCorners)
                return Refused(context, "the border had fewer than three corners",
                    Results.BadRequest(new Refusal(RefusalCode.BoundaryTooFewCorners,
                        "A border needs at least three corners.", Refusal.With(("corners", border?.Count ?? 0)))));
            try
            {
                SubmissionLimits.Boundary(border, "boundary");
            }
            catch (SubmissionError error)
            {
                return Refused(context, error.Message, Results.BadRequest(error.AsRefusal()));
            }

            try
            {
                var answered = await lookups.ElevationAsync(border, context.RequestAborted);
                if (answered.Outcome == LookupOutcome.NothingAvailable)
                    logger.LogWarning(
                        "A border was answered that no elevation is available: the model declares {Declared} elevation lookups and {Answered} answered without a height",
                        answered.LookupsDeclared, answered.LookupsAnswered);
                return answered.Outcome switch
                {
                    LookupOutcome.Found => Results.Ok(new
                    {
                        elevationMetres = answered.Elevation!.ElevationMetres,
                        elevationMinimumMetres = answered.Elevation.ElevationMinimumMetres,
                        elevationMaximumMetres = answered.Elevation.ElevationMaximumMetres,
                        attribution = answered.Elevation.Attribution,
                    }),
                    LookupOutcome.NothingAvailable => Results.Json(
                        new Refusal(RefusalCode.NoElevation, PositionLookupService.NoElevationAvailable),
                        statusCode: StatusCodes.Status404NotFound),
                    _ => Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment."),
                };
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A border elevation could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    private static void MapVerification(WebApplication app)
    {
        // Sending a code is the one thing this service does to somebody who did not ask for it, because the
        // address is a stranger's word for whose mailbox it is. Two things bound that: the rate limit on the
        // caller, and the budget one address has for codes.
        app.MapPost("/submissions/verification", async (
            HttpContext context,
            AddressVerification verification,
            IVerificationMailer mailer,
            ILogger<SubmissionIntakeService> logger) =>
        {
            var emailAddress = (await ReadAsync<VerificationAsked>(context))?.EmailAddress;
            return await WhyNoCodeWasSentAsync(context, emailAddress, verification, mailer, logger) ?? Results.Accepted();
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static async Task<IResult?> WhyNoCodeWasSentAsync(
        HttpContext context, string? emailAddress, AddressVerification verification, IVerificationMailer mailer,
        ILogger<SubmissionIntakeService> logger)
    {
        if (emailAddress is null)
            return Refused(context, "no address was given to verify",
                Results.BadRequest(new Refusal(RefusalCode.EmailAddressMissing, "'emailAddress' is missing: there is nowhere to send a code.")));

        try
        {
            SubmissionLimits.EmailAddress(emailAddress, "emailAddress");
        }
        catch (SubmissionError error)
        {
            return Refused(context, error.Message, Results.BadRequest(error.AsRefusal()));
        }

        if (verification.CodeFor(emailAddress) is not { } code)
            return Refused(context, "the address has been sent as many codes as the window allows",
                Results.Json(
                    new Refusal(RefusalCode.CodesExhausted, "That address has been sent as many codes as it can be for now."),
                    statusCode: StatusCodes.Status429TooManyRequests));

        try
        {
            await mailer.SendAsync(emailAddress, code, context.RequestAborted);
        }
        catch (Exception error) when (!context.RequestAborted.IsCancellationRequested)
        {
            // The address is a stranger's, so a server refusing it says nothing about this deployment
            // being unwell — but neither this service nor the submitter can tell the two apart, and what
            // went wrong belongs where whoever runs the deployment reads it rather than in the answer.
            // The budget goes back, or three failures nobody saw would lock the address out for the hour.
            verification.NothingWasSent(emailAddress);
            logger.LogError(error, "A verification code could not be sent: {Reason}", error.Message);
            return Unavailable(RefusalCode.CodeSendingUnavailable, "This service cannot send a code at the moment.");
        }

        return null;
    }

    private static void MapAssistedSubmission(WebApplication app)
    {
        app.MapPost("/submissions/assisted", async (
            HttpContext context, AddressVerification verification, IVerificationMailer mailer,
            AssistedSubmissions assisted, ILogger<SubmissionIntakeService> logger) =>
        {
            var emailAddress = (await ReadAsync<VerificationAsked>(context))?.EmailAddress;
            if (await WhyNoCodeWasSentAsync(context, emailAddress, verification, mailer, logger) is { } refused)
                return refused;

            var opened = assisted.Open(emailAddress!);
            return Results.Ok(new
            {
                handle = opened.Handle,
                page = $"/submissions/assisted/{opened.Link}",
                validForSeconds = (int)AssistedSubmissions.ValidFor.TotalSeconds,
            });
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapPost("/submissions/assisted/state", (HttpContext context, AssistedSubmissions assisted) =>
            assisted.WithHandle(context.Request.Headers[AssistedSubmissions.HandleHeaderName]) is { } held
                ? Results.Ok(new
                {
                    state = JsonNamingPolicy.CamelCase.ConvertName(held.State.ToString()),
                    sites = held.Submissions.Where(submission => submission.Site is not null).Select(AsTheAssistantReadsIt),
                })
                : NoSuchHandle(context))
            .RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapGet("/submissions/assisted/{link}", async (
            string link, HttpContext context, AssistedSubmissions assisted, AssistedBoundaryFiles boundaryFiles) =>
        {
            var words = AssistedPageWords.AskedForBy(context.Request);
            return assisted.OpenAt(link) switch
            {
                null => AssistedSubmissionPage.NothingHere(words),
                { File: not null } held => await boundaryFiles.AskWhichSitesAsync(context, words, held),
                { State: AssistedState.Verified } => AssistedSubmissionPage.AskForAFile(words, link),
                var held => AssistedSubmissionPage.AskForTheCode(words, held),
            };
        }).RequireRateLimiting(SubmissionRate.PolicyName);

        app.MapPost("/submissions/assisted/{link}", async (
            string link, HttpContext context, AddressVerification verification, AssistedSubmissions assisted) =>
        {
            var words = AssistedPageWords.AskedForBy(context.Request);
            if (assisted.OpenAt(link) is not { } held) return AssistedSubmissionPage.NothingHere(words);
            if (held.State == AssistedState.Verified) return AssistedSubmissionPage.AskForAFile(words, link);

            var typed = context.Request.HasFormContentType
                ? (await context.Request.ReadFormAsync(context.RequestAborted))["code"].ToString()
                : null;
            if (verification.WhyRefused(held.EmailAddress, typed) is not null)
                return Refused(context, "the code was not accepted",
                    AssistedSubmissionPage.AskForTheCode(words, held, words.CodeNotAccepted, StatusCodes.Status403Forbidden));

            assisted.Verified(held.Handle);
            return AssistedSubmissionPage.AskForAFile(words, link);
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapPost("/submissions/assisted/{link}/file", async (
            string link, HttpContext context, AssistedSubmissions assisted, AssistedBoundaryFiles boundaryFiles) =>
        {
            var words = AssistedPageWords.AskedForBy(context.Request);
            if (WhyNoFileIsTaken(context, words, assisted.OpenAt(link)) is { } refused) return refused;

            var file = context.Request.HasFormContentType
                ? (await context.Request.ReadFormAsync(context.RequestAborted)).Files.GetFile("file")
                : null;
            return await boundaryFiles.AddAsync(context, words, link, file);
        }).RequireRateLimiting(SubmissionRate.PolicyName)
          .WithMetadata(new RequestSizeLimitAttribute(SharedDocumentService.MaximumRequestBytes));

        app.MapPost("/submissions/assisted/{link}/sites", async (
            string link, HttpContext context, AssistedSubmissions assisted, AssistedBoundaryFiles boundaryFiles) =>
        {
            var words = AssistedPageWords.AskedForBy(context.Request);
            var held = assisted.OpenAt(link);
            if (WhyNoFileIsTaken(context, words, held) is { } refused) return refused;
            if (held!.File is null) return AssistedSubmissionPage.AskForAFile(words, link);

            var ticked = context.Request.HasFormContentType
                ? (await context.Request.ReadFormAsync(context.RequestAborted))["site"].ToArray()
                : [];
            return await boundaryFiles.ChooseAsync(context, words, held, ticked);
        }).RequireRateLimiting(SubmissionRate.PolicyName)
          .WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumBodyBytes));
    }

    private static IResult? WhyNoFileIsTaken(HttpContext context, AssistedPageWords words, AssistedSubmission? held) => held switch
    {
        null => AssistedSubmissionPage.NothingHere(words),
        { State: AssistedState.Waiting } => Refused(context, "a file was sent before the code",
            AssistedSubmissionPage.AskForTheCode(words, held, status: StatusCodes.Status403Forbidden)),
        _ => null,
    };

    private static object AsTheAssistantReadsIt(PendingSubmission submission) => new
    {
        reference = submission.Reference,
        name = submission.Site?.Name,
        part = submission.Site?.Part,
        hectares = submission.Site?.Hectares,
        corners = submission.Site?.Boundary.Count,
        sent = submission.Sent,
        fileNotKept = submission.HasNoPlaceForItsFile ? "The file was not kept: the model declares no place for one." : null,
    };

    private static IResult NoSuchHandle(HttpContext context) =>
        Refused(context, "the handle was not accepted",
            Results.Json(new Refusal(RefusalCode.TicketMissing, "This service holds no submission under that handle. Ask for a new code."),
                statusCode: StatusCodes.Status403Forbidden));

    private static async Task<IResult> SendForAnAssistantAsync(
        HttpContext context, AssistedSending sending, string handle, Submission form, ILogger<SubmissionIntakeService> logger)
    {
        if (await sending.SendAsync(handle, form, context.RequestAborted) is not { } outcome)
            return Refused(context, "the submission was being sent already, or its sites were not chosen",
                Results.Json(new Refusal(RefusalCode.SubmissionsUnavailable,
                        "Nothing was sent: an earlier sending is under way, or the person has added a file and not yet chosen its sites on the page."),
                    statusCode: StatusCodes.Status409Conflict));

        if (outcome.Failure is not (null or SubmissionError))
            logger.LogError(outcome.Failure, "A submission could not be accepted: {Reason}", outcome.Failure.Message);

        return outcome switch
        {
            { Wait: { } wait } => Stopped(TooManySubmissions(context, wait), StatusCodes.Status429TooManyRequests),
            { AFileIsNotAttached: true } => Stopped(
                new Refusal(RefusalCode.FilesUnavailable, "The person's file could not be attached. Send again to attach it."),
                StatusCodes.Status503ServiceUnavailable),
            { Failure: SubmissionError error } => Stopped(error.AsRefusal(), StatusCodes.Status400BadRequest),
            { Failure: not null } => Stopped(
                new Refusal(RefusalCode.SubmissionsUnavailable, NotAccepting), StatusCodes.Status503ServiceUnavailable),
            _ => Results.Ok(new { submissions = outcome.Submissions.Select(AsTheAssistantReadsIt) }),
        };

        IResult Stopped(Refusal refusal, int status) => Refused(context, refusal.Error, Results.Json(
            new { refusal.Code, refusal.Error, refusal.Values, submissions = outcome.Submissions.Select(AsTheAssistantReadsIt) },
            statusCode: status));
    }

    private const string NotAccepting = "This service cannot accept submissions at the moment.";

    private static Refusal TooManySubmissions(HttpContext context, TimeSpan wait)
    {
        var comeBackIn = (int)Math.Ceiling(wait.TotalSeconds);
        context.Response.Headers.RetryAfter = comeBackIn.ToString();
        return new Refusal(RefusalCode.TooManyRequests, $"Too many submissions. Try again in {comeBackIn} seconds.",
            Refusal.With(("seconds", comeBackIn)));
    }

    private static void MapTicket(WebApplication app)
    {
        app.MapPost("/submissions/ticket", async (
            HttpContext context, AddressVerification verification, SubmissionTicket tickets) =>
        {
            var answered = await ReadAsync<VerificationAnswered>(context);
            if (answered?.EmailAddress is not { } emailAddress)
                return Refused(context, "no address was given with the code",
                    Results.BadRequest(new Refusal(RefusalCode.EmailAddressMissing, "'emailAddress' is missing: a ticket is issued against one.")));

            if (verification.WhyRefused(emailAddress, answered.Code) is { } wrongCode)
                return Refused(context, "the code was not accepted",
                    Results.Json(new Refusal(RefusalCode.CodeNotAccepted, wrongCode), statusCode: StatusCodes.Status403Forbidden));

            return Results.Ok(new
            {
                ticket = tickets.Issue(emailAddress),
                validForSeconds = (int)SubmissionTicket.ValidFor.TotalSeconds,
            });
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static void MapSubmission(WebApplication app)
    {
        app.MapPost("/submissions", async (
            HttpContext context,
            SubmissionIntakeService intake,
            SubmissionTicket tickets,
            SubmissionsPerAddress submissions,
            AssistedSubmissions assisted,
            AssistedSending sending,
            ILogger<SubmissionIntakeService> logger) =>
        {
            if (context.Request.ContentLength > SubmissionLimits.MaximumBodyBytes)
                return Refused(context, "the body is beyond the cap",
                    Results.Json(
                        new Refusal(RefusalCode.SubmissionTooLarge, "The submission is larger than this service takes."),
                        statusCode: StatusCodes.Status413PayloadTooLarge));

            if (TicketOrHandleRefusal(context, tickets, assisted, out var presented, out var handle) is { } refused)
                return refused;

            using var reader = new StreamReader(context.Request.Body);
            var document = await reader.ReadToEndAsync(context.RequestAborted);

            try
            {
                var submission = SubmissionReader.Read(document);

                // A submission naming no address falls through to the composer, which refuses it by name. A
                // ticket check first would answer a missing field with a rule about a ticket.
                if (submission.Contact?.EmailAddress?.Trim() is { Length: > 0 } claimed
                    && !tickets.WasIssuedFor(presented, claimed))
                    return Refused(context, "the ticket was issued against a different address",
                        Results.Json(
                            new Refusal(RefusalCode.AddressNotVerified, "This submission names an address that was not the one verified."),
                            statusCode: StatusCodes.Status403Forbidden));

                if (handle is not null)
                    return await SendForAnAssistantAsync(context, sending, handle, submission, logger);

                if (tickets.AddressMarkOf(presented) is { } mark && submissions.WaitBeforeAnother(mark) is { } wait)
                    return Refused(context, "the address has made as many submissions as the window allows",
                        Results.Json(TooManySubmissions(context, wait), statusCode: StatusCodes.Status429TooManyRequests));

                var accepted = await intake.SubmitAsync(submission, context.RequestAborted);
                logger.LogInformation("Submission {Reference} was written into the model", accepted.Reference);

                // Every request made with a live ticket is answered with a fresh one, so a person adjusting
                // their submission stays in the exchange they already completed, while an abandoned ticket
                // still expires at its usual age. The address is the one the presented ticket was checked
                // against above.
                context.Response.Headers[SubmissionTicket.HeaderName] =
                    tickets.Issue(submission.Contact!.EmailAddress!.Trim());
                return Results.Ok(new { reference = accepted.Reference });
            }
            // Something whoever filled the form in can correct, and the message names the field rather than
            // quoting what was in it.
            catch (SubmissionError error)
            {
                return Refused(context, error.Message, Results.BadRequest(error.AsRefusal()));
            }
            // The submission was well formed and the deployment was not ready for it. Answering 400 would tell
            // whoever filled the form in to correct something they cannot reach, and this route takes anonymous
            // submissions, so what is wrong goes to the log rather than into the response.
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A submission could not be accepted: {Reason}", error.Message);
                return Unavailable(RefusalCode.SubmissionsUnavailable, NotAccepting);
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    private static void MapFindings(WebApplication app)
    {
        // The one thing the platform gives back. A submission ends at a reference, and everything the
        // analysis made of the land is visible only to somebody signed in — so this answers the person who
        // submitted it, and nobody else.
        //
        // What stands in place of an account is the pair: the reference names one submission, and the ticket
        // says somebody answered a code sent to one mailbox. Neither alone establishes anything — a reference
        // is guessable and a ticket says nothing about which submission — so the service reads the address
        // that submission names and refuses unless the two agree.
        app.MapPost("/submissions/findings", async (
            HttpContext context,
            SubmissionFindingsService findings,
            SubmissionTicket tickets,
            AssistedSubmissions assisted,
            ILogger<SubmissionFindingsService> logger) =>
        {
            if (TicketOrHandleRefusal(context, tickets, assisted, out var presented, out var handle) is { } refused)
                return refused;

            var asked = await ReadAsync<FindingsAsked>(context);
            if (asked?.EmailAddress is not { } emailAddress || asked.SubmissionId is not { } submissionId)
                return Refused(context, "the reference or the address was missing",
                    Results.BadRequest(new Refusal(RefusalCode.ReferenceAndAddressNeeded,
                        "'submissionId' and 'emailAddress' are both needed: one names the submission, "
                        + "the other is what the ticket was issued against.")));

            if (FindingsReader.OfferedPage(asked.Page) is not { } page)
                return Refused(context, "the request named no page this service draws",
                    Results.BadRequest(new Refusal(RefusalCode.PageNotOffered,
                        "'page' names the role of the page to draw: the Lite or the Pro Data page.")));

            if (!tickets.WasIssuedFor(presented, emailAddress))
                return Refused(context, "the ticket was issued against a different address",
                    Results.Json(
                        new Refusal(RefusalCode.AddressNotVerified, "This request names an address that was not the one verified."),
                        statusCode: StatusCodes.Status403Forbidden));

            try
            {
                var read = await findings.ReadAsync(submissionId, emailAddress, page, asked.NamesHeld, context.RequestAborted);
                if (read is null)
                    return Refused(context, "the reference and the address name no submission",
                        Results.Json(
                            new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission),
                            statusCode: StatusCodes.Status404NotFound));

                // As on a submission: a fresh ticket on every act performed with a live one, so a page a
                // person keeps adjusting and re-reading does not send them back to their mailbox mid-way.
                if (handle is null) context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return Results.Ok(read);
            }
            // As a submission into an unseeded model is answered: the caller is a stranger's browser and is
            // told neither what is wrong nor anything about the model it asked about.
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "Findings could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    // Under a ticket like the findings read, because the steps say how far the submitter's own study has got.
    private static void MapStudySteps(WebApplication app)
    {
        app.MapPost("/submissions/study-steps", async (
            HttpContext context,
            StudyStepsService studySteps,
            SubmissionTicket tickets,
            ILogger<StudyStepsService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = await ReadAsync<StudyStepsAsked>(context);
            if (asked?.EmailAddress is not { } emailAddress)
                return Refused(context, "the address was missing",
                    Results.BadRequest(new Refusal(RefusalCode.EmailAddressMissing,
                        "'emailAddress' is needed: it is what the ticket was issued against.")));

            if (StudyStepsReader.OfferedEdition(asked.Edition) is not { } edition)
                return Refused(context, "the request named no study edition",
                    Results.BadRequest(new Refusal(RefusalCode.EditionNotOffered,
                        "'edition' names the role of a study edition: the Lite or the Pro study.")));

            if (!tickets.WasIssuedFor(presented, emailAddress))
                return Refused(context, "the ticket was issued against a different address",
                    Results.Json(
                        new Refusal(RefusalCode.AddressNotVerified, "This request names an address that was not the one verified."),
                        statusCode: StatusCodes.Status403Forbidden));

            try
            {
                if (await studySteps.ReadAsync(edition, emailAddress, asked.SubmissionId, context.RequestAborted) is not { } read)
                    return NamesNoSubmission(context);

                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return Results.Ok(read);
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "Study steps could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static void MapStudyChanges(WebApplication app)
    {
        app.MapPost("/submissions/changes", async (
            HttpContext context,
            StudyChangeService studies,
            SubmissionTicket tickets,
            ILogger<StudyChangeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = context.Request.ContentLength > SubmissionLimits.MaximumChangesBytes
                ? null
                : await ReadJsonAsync<StudyChangesAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            return await AnswerChangesAsync(context, logger, asked?.Changes, async changes =>
            {
                var verdict = await studies.ChangeAsync(submissionId, emailAddress, new InputsEdit(changes), context.RequestAborted);
                if (verdict is not null) context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return verdict;
            }, () => NamesNoSubmission(context));
        }).RequireRateLimiting(SubmissionRate.PolicyName)
            .WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumChangesBytes));

        app.MapPost("/sites/{site:guid}/changes", async (
            Guid site,
            HttpContext context,
            StudyChangeService studies,
            SignedInEditors editors,
            ILogger<StudyChangeService> logger) =>
        {
            var token = MyceliumModelTokenExtensions.Bearer(context.Request.Headers.Authorization.ToString());
            if (await SignInRefusalAsync(context, editors, token) is { } refused)
                return refused;

            var asked = context.Request.ContentLength > SubmissionLimits.MaximumChangesBytes
                ? null
                : await ReadJsonAsync<SiteChangesAsked>(context);
            return await AnswerChangesAsync(context, logger, asked?.Changes,
                changes => studies.ChangeInReviewAsync(site, token!, new InputsEdit(changes), context.RequestAborted),
                () => NoSubmissionProposesTheSite(context));
        }).RequireRateLimiting(SubmissionRate.SignedInPolicyName)
            .WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumChangesBytes));

        app.MapPost("/submissions/changes/history", async (
            HttpContext context,
            StudyChangeService studies,
            SubmissionTicket tickets,
            ILogger<StudyChangeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = await ReadAsync<StudyHistoryAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            try
            {
                if (await studies.HistoryAsync(submissionId, emailAddress, context.RequestAborted) is not { } history)
                    return NamesNoSubmission(context);

                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return Results.Ok(history);
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "The changes of a study could not be read: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapPost("/submissions/sources", async (
            HttpContext context,
            StudyChangeService studies,
            SubmissionTicket tickets,
            ILogger<StudyChangeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = await ReadAsync<StudySourcesAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            try
            {
                if (await studies.SourcesAsync(submissionId, emailAddress, asked?.Language ?? string.Empty, context.RequestAborted) is not { } sources)
                    return NamesNoSubmission(context);

                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return Results.Ok(sources);
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "The sources of a study could not be read: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();
    }

    private static async Task<IResult> AnswerChangesAsync(
        HttpContext context, ILogger<StudyChangeService> logger, IReadOnlyList<StudyChange?>? asked,
        Func<IReadOnlyList<StudyChange?>, Task<StudyChangeVerdict?>> change, Func<IResult> whereNoStudyIsFound)
    {
        if (asked is not { Count: > 0 } changes)
            return Refused(context, "the request named no change",
                Results.BadRequest(new Refusal(RefusalCode.FieldMissing, "'changes' is missing.", Refusal.With(("field", "changes")))));
        if (changes.Count > SubmissionLimits.MostChanges)
            return Refused(context, "the request named too many changes",
                Results.BadRequest(new Refusal(RefusalCode.FieldTooMany, $"'changes' holds at most {SubmissionLimits.MostChanges}.",
                    Refusal.With(("field", "changes"), ("most", SubmissionLimits.MostChanges)))));

        return await AnswerAWriteAsync(context, logger, async () =>
        {
            if (await change(changes) is not { } verdict) return whereNoStudyIsFound();

            return verdict.Refused.Count > 0
                ? Refused(context, "a change was not one the model takes",
                    Results.BadRequest(new Refusal(RefusalCode.ChangesRefused, "Nothing was saved, because a change was refused.",
                        Refusal.With(("changes", verdict.Refused)))))
                : Results.Ok(new { returnedToReview = verdict.ReturnedToReview });
        });
    }

    private static void MapEntrances(WebApplication app)
    {
        app.MapPost("/submissions/entrances", async (
            HttpContext context,
            StudyChangeService studies,
            SubmissionTicket tickets,
            ILogger<StudyChangeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = await ReadAsync<EntranceAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            return await AnswerEntranceAsync(context, logger, asked?.Entrance, async edit =>
            {
                var verdict = await studies.ChangeAsync(submissionId, emailAddress, edit, context.RequestAborted);
                if (verdict is not null) context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return verdict;
            }, () => NamesNoSubmission(context));
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapPost("/sites/{site:guid}/entrances", async (
            Guid site,
            HttpContext context,
            StudyChangeService studies,
            SignedInEditors editors,
            ILogger<StudyChangeService> logger) =>
        {
            var token = MyceliumModelTokenExtensions.Bearer(context.Request.Headers.Authorization.ToString());
            if (await SignInRefusalAsync(context, editors, token) is { } refused)
                return refused;

            return await AnswerEntranceAsync(context, logger, (await ReadAsync<SiteEntranceAsked>(context))?.Entrance,
                edit => studies.ChangeInReviewAsync(site, token!, edit, context.RequestAborted),
                () => NoSubmissionProposesTheSite(context));
        }).RequireRateLimiting(SubmissionRate.SignedInPolicyName).HeldToASmallBody();
    }

    private static async Task<IResult> AnswerEntranceAsync(
        HttpContext context, ILogger<StudyChangeService> logger, EntranceChange? asked,
        Func<EntranceEdit, Task<StudyChangeVerdict?>> change, Func<IResult> whereNoStudyIsFound)
    {
        if (asked is null)
            return Refused(context, "the request named no entrance",
                Results.BadRequest(new Refusal(RefusalCode.FieldMissing, "'entrance' is missing.", Refusal.With(("field", "entrance")))));

        return await AnswerAWriteAsync(context, logger, async () =>
            await change(new EntranceEdit(asked)) is { } verdict
                ? Results.Ok(new { returnedToReview = verdict.ReturnedToReview, entrance = verdict.Entrance })
                : whereNoStudyIsFound());
    }

    private static void MapZones(WebApplication app)
    {
        app.MapPost("/submissions/zones", async (
            HttpContext context,
            StudyChangeService studies,
            SubmissionTicket tickets,
            ILogger<StudyChangeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = context.Request.ContentLength > SubmissionLimits.MaximumChangesBytes ? null : await ReadJsonAsync<ZoneAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            return await AnswerZoneAsync(context, logger, asked?.Zone, async edit =>
            {
                var verdict = await studies.ChangeAsync(submissionId, emailAddress, edit, context.RequestAborted);
                if (verdict is not null) context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return verdict;
            }, () => NamesNoSubmission(context));
        }).RequireRateLimiting(SubmissionRate.PolicyName)
            .WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumChangesBytes));

        app.MapPost("/sites/{site:guid}/zones", async (
            Guid site,
            HttpContext context,
            StudyChangeService studies,
            SignedInEditors editors,
            ILogger<StudyChangeService> logger) =>
        {
            var token = MyceliumModelTokenExtensions.Bearer(context.Request.Headers.Authorization.ToString());
            if (await SignInRefusalAsync(context, editors, token) is { } refused)
                return refused;

            var asked = context.Request.ContentLength > SubmissionLimits.MaximumChangesBytes ? null : await ReadJsonAsync<SiteZoneAsked>(context);
            return await AnswerZoneAsync(context, logger, asked?.Zone,
                edit => studies.ChangeInReviewAsync(site, token!, edit, context.RequestAborted),
                () => NoSubmissionProposesTheSite(context));
        }).RequireRateLimiting(SubmissionRate.SignedInPolicyName)
            .WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumChangesBytes));
    }

    private static async Task<IResult> AnswerZoneAsync(
        HttpContext context, ILogger<StudyChangeService> logger, ZoneChange? asked,
        Func<ZoneEdit, Task<StudyChangeVerdict?>> change, Func<IResult> whereNoStudyIsFound)
    {
        if (asked is null)
            return Refused(context, "the request named no zone",
                Results.BadRequest(new Refusal(RefusalCode.FieldMissing, "'zone' is missing.", Refusal.With(("field", "zone")))));

        var services = context.RequestServices;
        return await AnswerAWriteAsync(context, logger, async () =>
        {
            var declared = await services.GetRequiredService<HeldDeclarations>()
                .ReadAsync(ZoneReader.Selector(), ZoneReader.Read, context.RequestAborted);
            return await change(new ZoneEdit(asked, declared, services.GetRequiredService<ModelClock>().GetUtcNow())) is { } verdict
                ? Results.Ok(new { returnedToReview = verdict.ReturnedToReview, zone = verdict.Zone })
                : whereNoStudyIsFound();
        });
    }

    private static void MapLayoutRequests(WebApplication app)
    {
        app.MapPost("/submissions/layout-request", async (
            HttpContext context,
            LayoutRequestService layouts,
            SubmissionTicket tickets,
            ILogger<LayoutRequestService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            var asked = await ReadAsync<LayoutAsked>(context);
            var (submissionId, emailAddress) = (asked?.SubmissionId, asked?.EmailAddress);
            if (IsRefusedAsNotTheirs(context, tickets, presented, submissionId, emailAddress, out var notTheirs))
                return notTheirs;

            return await AnswerAWriteAsync(context, logger, async () =>
            {
                if (!await layouts.AskAsync(submissionId, emailAddress, context.RequestAborted)) return NamesNoSubmission(context);

                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
                return Results.NoContent();
            });
        }).RequireRateLimiting(SubmissionRate.PolicyName).HeldToASmallBody();

        app.MapPost("/sites/{site:guid}/layout-request", async (
            Guid site,
            HttpContext context,
            LayoutRequestService layouts,
            SignedInEditors editors,
            ILogger<LayoutRequestService> logger) =>
        {
            var token = MyceliumModelTokenExtensions.Bearer(context.Request.Headers.Authorization.ToString());
            if (await SignInRefusalAsync(context, editors, token) is { } refused)
                return refused;

            return await AnswerAWriteAsync(context, logger, async () =>
                await layouts.AskInReviewAsync(site, token!, context.RequestAborted)
                    ? Results.NoContent()
                    : NoSubmissionProposesTheSite(context));
        }).RequireRateLimiting(SubmissionRate.SignedInPolicyName).HeldToASmallBody();
    }

    private static async Task<IResult?> SignInRefusalAsync(HttpContext context, SignedInEditors editors, string? token) =>
        await editors.CheckAsync(token, context.RequestAborted) switch
        {
            SignInVerdict.MayChange => null,
            SignInVerdict.Unreachable => Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment."),
            SignInVerdict.NotSignedIn => Refused(context, "the sign-in was not accepted",
                Results.Json(new Refusal(RefusalCode.SignInRequired, "Sign in to change this study."),
                    statusCode: StatusCodes.Status401Unauthorized)),
            _ => Refused(context, "the sign-in may not change this model",
                Results.Json(new Refusal(RefusalCode.MayNotChange, "This sign-in may not change this study."),
                    statusCode: StatusCodes.Status403Forbidden)),
        };

    private static IResult NoSubmissionProposesTheSite(HttpContext context) =>
        Refused(context, "no submission proposes the site",
            Results.Json(new Refusal(RefusalCode.SiteNotSubmitted, "No submission was found for this site."),
                statusCode: StatusCodes.Status404NotFound));

    private static async Task<IResult> AnswerAWriteAsync(HttpContext context, Microsoft.Extensions.Logging.ILogger logger, Func<Task<IResult>> write)
    {
        try
        {
            return await write();
        }
        catch (SubmissionError error)
        {
            return Refused(context, "the model refused the change", Results.BadRequest(error.AsRefusal()));
        }
        catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                      || (error is TaskCanceledException
                                          && !context.RequestAborted.IsCancellationRequested))
        {
            logger.LogError(error, "A study could not be written: {Reason}", error.Message);
            return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
        }
    }

    private static bool IsRefusedAsNotTheirs(
        HttpContext context, SubmissionTicket tickets, string presented,
        [NotNullWhen(false)] string? submissionId, [NotNullWhen(false)] string? emailAddress, [NotNullWhen(true)] out IResult? refusal)
    {
        if (submissionId is null || emailAddress is null)
        {
            refusal = Refused(context, "the reference or the address was missing",
                Results.BadRequest(new Refusal(RefusalCode.ReferenceAndAddressNeeded,
                    "'submissionId' and 'emailAddress' are both needed: one names the submission, "
                    + "the other is what the ticket was issued against.")));
            return true;
        }
        if (!tickets.WasIssuedFor(presented, emailAddress))
        {
            refusal = Refused(context, "the ticket was issued against a different address",
                Results.Json(
                    new Refusal(RefusalCode.AddressNotVerified, "This request names an address that was not the one verified."),
                    statusCode: StatusCodes.Status403Forbidden));
            return true;
        }
        refusal = null;
        return false;
    }

    private static IResult NamesNoSubmission(HttpContext context) =>
        Refused(context, "the reference and the address name no submission",
            Results.Json(
                new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission),
                statusCode: StatusCodes.Status404NotFound));

    private static void MapFindingsReduction(WebApplication app)
    {
        // Two more reads the public page makes, proxied because the page holds no credential
        // and reaches this service alone. The reduction is under the ticket and about the submission's own
        // site, which the service supplies; the tiles are anonymous like the position lookups, since the
        // opening map is drawn before anything has been verified.
        app.MapPost("/findings/{submissionId}/reduce", async (
            string submissionId,
            HttpContext context,
            SubmissionFindingsService findings,
            SubmissionTicket tickets,
            ILogger<SubmissionFindingsService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;

            JsonElement question;
            try
            {
                question = await context.Request.ReadFromJsonAsync<JsonElement>(context.RequestAborted);
            }
            catch (JsonException)
            {
                question = default;
            }
            if (question.ValueKind != JsonValueKind.Object)
                return Refused(context, "the question was not a JSON object",
                    Results.BadRequest(new Refusal(RefusalCode.ReductionMalformed, "The body is the history reduction's request: 'property', 'windowSeconds' or 'calendarYears', and 'steps'.")));

            try
            {
                var answered = await findings.ReduceAsync(
                    submissionId, address => tickets.WasIssuedFor(presented, address), question, context.RequestAborted);
                if (answered is not { } answer)
                    return Refused(context, "the reference and the ticket name no submission",
                        Results.Json(new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission), statusCode: StatusCodes.Status404NotFound));
                if (answer.Status >= 500)
                    return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");

                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(answer.Address);
                return Results.Content(answer.Body, "application/json", statusCode: answer.Status);
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A reduction could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    private static void MapBasemapTiles(WebApplication app)
    {
        app.MapGet("/basemaps/{basemap}/{z:int}/{x:int}/{y:int}", async (
            string basemap, int z, int x, int y, HttpContext context, BasemapTileService tiles, ILogger<BasemapTileService> logger) =>
        {
            try
            {
                var served = await tiles.TileAsync(basemap, z, x, y, context.RequestAborted);
                switch (served.Outcome)
                {
                    case TileOutcome.Served:
                        if (served.CacheLife is { } life)
                            context.Response.Headers.CacheControl = $"public, max-age={(long)life.TotalSeconds}";
                        return Results.Bytes(served.Bytes!, served.ContentType);
                    case TileOutcome.NoSuchBasemap:
                        return Refused(context, "no basemap of that name is served",
                            Results.Json(new Refusal(RefusalCode.NoBasemap, "No basemap of that name is served here."), statusCode: StatusCodes.Status404NotFound));
                    default:
                        return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
                }
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A tile could not be answered: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(TileRate.PolicyName);
    }

    private static void MapDocumentUpload(WebApplication app)
    {
        // The files a submitter shares after the report. The bytes go to the store beside this service and the
        // model gets the Thing it declares for one; both under the ticket, since a file is about one
        // submitter's land. The review page lists a submission's files from the model itself.
        app.MapPost("/submissions/{submissionId}/documents", async (
            string submissionId, HttpContext context, SharedDocumentService documents, SubmissionTicket tickets,
            ILogger<SharedDocumentService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;
            if (!context.Request.HasFormContentType)
                return Refused(context, "the body was not a form",
                    Results.BadRequest(new Refusal(RefusalCode.FileNotAForm, "A file is sent as a form: 'file' and, beside it, 'description'.")));

            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            var file = form.Files.GetFile("file");
            if (FileRefusal(context, file) is { } fileRefused)
                return fileRefused;
            var description = form["description"].ToString();
            if (description.Length > SubmissionLimits.LongestProse)
                return Refused(context, "the description was too long",
                    Results.BadRequest(new Refusal(RefusalCode.DescriptionTooLong,
                        $"A description is at most {SubmissionLimits.LongestProse} characters.",
                        Refusal.With(("characters", SubmissionLimits.LongestProse)))));

            IReadOnlyDictionary<string, string>? chosenKinds = null;
            try
            {
                if (form.TryGetValue(LayerFeatureChoice.FormField, out var features))
                    chosenKinds = LayerFeatureChoice.Read(features.ToString());
            }
            catch (SubmissionError error)
            {
                return Refused(context, error.Message, Results.BadRequest(error.AsRefusal()));
            }

            try
            {
                var shared = await documents.ShareAsync(
                    submissionId, address => tickets.WasIssuedFor(presented, address),
                    Path.GetFileName(file!.FileName), file.ContentType, description, file.OpenReadStream, chosenKinds,
                    context.RequestAborted);
                switch (shared.Outcome)
                {
                    case ShareOutcome.Shared:
                        context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(shared.Address!);
                        return Results.Json(shared.Document, statusCode: StatusCodes.Status201Created);
                    case ShareOutcome.Refused:
                        return Refused(context, shared.Refusal!.Error, Results.BadRequest(shared.Refusal));
                    case ShareOutcome.NotTakenHere:
                        return Refused(context, "this model takes no shared file",
                            Results.Json(new Refusal(RefusalCode.FilesNotTaken, "Files are not taken here: the model declares no place for one."),
                                statusCode: StatusCodes.Status404NotFound));
                    default:
                        return Refused(context, "the reference and the ticket name no submission",
                            Results.Json(new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission), statusCode: StatusCodes.Status404NotFound));
                }
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException or SubmissionError
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A shared file could not be taken: {Reason}", error.Message);
                return Unavailable(RefusalCode.FilesUnavailable, "This service cannot take a file at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName)
          // The service-wide body limit is a form's; a file is allowed what a file is allowed, and the
          // route refuses what is over that itself, with the reason.
          .WithMetadata(new RequestSizeLimitAttribute(SharedDocumentService.MaximumRequestBytes));
    }

    private static void MapDocumentList(WebApplication app)
    {
        app.MapGet("/submissions/{submissionId}/documents", async (
            string submissionId, HttpContext context, SharedDocumentService documents, SubmissionTicket tickets,
            ILogger<SharedDocumentService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;
            try
            {
                var listed = await documents.ListAsync(
                    submissionId, address => tickets.WasIssuedFor(presented, address), context.RequestAborted);
                if (listed is not { } answer)
                    return Refused(context, "the reference and the ticket name no submission",
                        Results.Json(new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission), statusCode: StatusCodes.Status404NotFound));
                context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(answer.Address);
                return Results.Ok(new { documents = answer.Documents });
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "Shared files could not be listed: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    private static void MapDocumentRemoval(WebApplication app)
    {
        app.MapDelete("/submissions/{submissionId}/documents/{documentId:guid}", async (
            string submissionId, Guid documentId, HttpContext context, SharedDocumentService documents,
            SubmissionTicket tickets, ILogger<SharedDocumentService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;
            try
            {
                var removed = await documents.RemoveAsync(
                    submissionId, address => tickets.WasIssuedFor(presented, address), documentId, context.RequestAborted);
                switch (removed.Outcome)
                {
                    case RemovalOutcome.Removed:
                        context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(removed.Address!);
                        return Results.NoContent();
                    case RemovalOutcome.NotShared:
                        return Refused(context, "the submission shares no such file",
                            Results.Json(new Refusal(RefusalCode.DocumentNotShared, "This file is not one this submission shares."),
                                statusCode: StatusCodes.Status404NotFound));
                    default:
                        return Refused(context, "the reference and the ticket name no submission",
                            Results.Json(new Refusal(RefusalCode.NotYourSubmission, SubmissionFindingsService.NotYourSubmission), statusCode: StatusCodes.Status404NotFound));
                }
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A shared file could not be removed: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }
        }).RequireRateLimiting(SubmissionRate.PolicyName);
    }

    // Not the requester's to correct, so nothing is logged as a refusal: whatever went wrong was logged where
    // it was caught.
    private static void MapFileRead(WebApplication app)
    {
        // The address comes with the file because a ticket holds none, and a fresh ticket is issued against one.
        app.MapPost("/submissions/read-file", async (
            HttpContext context, SubmissionTicket tickets, HeldDeclarations declarations, ILogger<SubmissionIntakeService> logger) =>
        {
            if (TicketRefusal(context, tickets, out var presented) is { } refused)
                return refused;
            if (!context.Request.HasFormContentType)
                return Refused(context, "the body was not a form",
                    Results.BadRequest(new Refusal(RefusalCode.FileNotAForm, "A file is read from a form: 'file' and, beside it, 'emailAddress'.")));

            var form = await context.Request.ReadFormAsync(context.RequestAborted);
            if (form["emailAddress"].ToString().Trim() is not { Length: > 0 } emailAddress)
                return Refused(context, "no address was given with the file",
                    Results.BadRequest(new Refusal(RefusalCode.EmailAddressMissing, "'emailAddress' is missing: it is what the ticket was issued against.")));
            if (!tickets.WasIssuedFor(presented, emailAddress))
                return Refused(context, "the ticket was issued against a different address",
                    Results.Json(
                        new Refusal(RefusalCode.AddressNotVerified, "This request names an address that was not the one verified."),
                        statusCode: StatusCodes.Status403Forbidden));

            var file = form.Files.GetFile("file");
            if (FileRefusal(context, file) is { } fileRefused)
                return fileRefused;

            IReadOnlyList<FileShape> shapes;
            try
            {
                await using var bytes = file!.OpenReadStream();
                shapes = LayerFileReader.ReadEvery(Path.GetFileName(file.FileName), bytes);
            }
            catch (SubmissionError error)
            {
                return Refused(context, error.Message, Results.BadRequest(error.AsRefusal()));
            }

            AreaMethod method;
            try
            {
                method = await BoundaryFiles.AreaMethodAsync(declarations, context.RequestAborted);
            }
            catch (Exception error) when (error is ModelNotSeededError or HttpRequestException
                                          || (error is TaskCanceledException
                                              && !context.RequestAborted.IsCancellationRequested))
            {
                logger.LogError(error, "A file could not be measured: {Reason}", error.Message);
                return Unavailable(RefusalCode.ServiceUnavailable, "This service cannot answer at the moment.");
            }

            context.Response.Headers[SubmissionTicket.HeaderName] = tickets.Issue(emailAddress);
            return Results.Ok(new
            {
                shapes = shapes.Select(shape => new
                {
                    name = shape.Name,
                    folder = shape.Folder,
                    description = shape.Description,
                    geometry = JsonSerializer.Deserialize<JsonElement>(shape.Geometry),
                }),
                areas = BoundaryFiles.LargestFirst(shapes, method),
            });
        }).RequireRateLimiting(SubmissionRate.PolicyName)
          .WithMetadata(new RequestSizeLimitAttribute(SharedDocumentService.MaximumRequestBytes));
    }

    private static IResult? FileRefusal(HttpContext context, IFormFile? file) =>
        BoundaryFiles.WhyRefused(file) is { } refusal
            ? Refused(context, refusal.Error, Results.Json(refusal, statusCode: refusal.Code == RefusalCode.FileTooLarge
                ? StatusCodes.Status413PayloadTooLarge
                : StatusCodes.Status400BadRequest))
            : null;

    // A stated length is checked before the body is read, but a body sent in chunks states none, so the server must stop reading it.
    private static RouteHandlerBuilder HeldToASmallBody(this RouteHandlerBuilder route) =>
        route.WithMetadata(new RequestSizeLimitAttribute(SubmissionLimits.MaximumVerificationBytes));

    // Longer than the service waits before asking the broker for a token again after a refused exchange.
    private const string AskAgainAfterSeconds = "10";

    private static IResult Unavailable(string code, string error) =>
        new AskedAgainShortly(Results.Json(new Refusal(code, error), statusCode: StatusCodes.Status503ServiceUnavailable));

    private sealed class AskedAgainShortly(IResult answer) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            context.Response.Headers.RetryAfter = AskAgainAfterSeconds;
            return answer.ExecuteAsync(context);
        }
    }

    private static IResult Refused(HttpContext context, string reason, IResult answer)
    {
        LogRefusal(context, reason);
        return answer;
    }

    private static IResult? TicketRefusal(HttpContext context, SubmissionTicket tickets, out string presented)
    {
        presented = context.Request.Headers[SubmissionTicket.HeaderName].ToString();
        return tickets.WhyRefused(presented) is { } notFromAForm
            ? Refused(context, "the ticket was not accepted", Results.Json(notFromAForm, statusCode: StatusCodes.Status403Forbidden))
            : null;
    }

    // A handle whose code was typed stands for its address, so it is read as a ticket issued for that address. That
    // ticket is never answered, or the assistant could go on after its handle ends.
    private static IResult? TicketOrHandleRefusal(
        HttpContext context, SubmissionTicket tickets, AssistedSubmissions assisted, out string presented, out string? handle)
    {
        handle = context.Request.Headers[AssistedSubmissions.HandleHeaderName];
        if (handle is null) return TicketRefusal(context, tickets, out presented);

        presented = string.Empty;
        switch (assisted.WithHandle(handle))
        {
            case null:
                return NoSuchHandle(context);
            case { State: AssistedState.Ended }:
                return Refused(context, "the handle has ended", Results.Json(
                    new Refusal(RefusalCode.TicketExpired, "This submission was open too long. Ask for a new code."),
                    statusCode: StatusCodes.Status403Forbidden));
            case { State: AssistedState.Waiting }:
                return Refused(context, "the code was not typed yet", Results.Json(
                    new Refusal(RefusalCode.AddressNotVerified, "The person has not typed the code on the page yet."),
                    statusCode: StatusCodes.Status403Forbidden));
            case var held:
                presented = tickets.Issue(held.EmailAddress);
                return null;
        }
    }

    // The two verification bodies are an address and a code. Anything that does not read as one is nothing
    // rather than an exception, and the route says which field is missing.
    private static async Task<T?> ReadAsync<T>(HttpContext context) where T : class =>
        context.Request.ContentLength > SubmissionLimits.MaximumVerificationBytes ? null : await ReadJsonAsync<T>(context);

    private static async Task<T?> ReadJsonAsync<T>(HttpContext context) where T : class
    {
        try { return await context.Request.ReadFromJsonAsync<T>(context.RequestAborted); }
        catch (JsonException) { return null; }
        catch (BadHttpRequestException) { return null; }
    }

    // A refusal is logged by why it was refused and by where it came from, and never by what was submitted.
    // Contact details arrive on this route by design, and a log line is the one place they would leave the
    // model behind — see "Handling personal data" in docs/LAND_INTAKE.md.
    internal static void LogRefusal(HttpContext context, string reason) =>
        context.RequestServices.GetRequiredService<ILogger<SubmissionIntakeService>>()
            .LogWarning("A submission was refused: {Reason}, source {Source}",
                reason, context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
}
