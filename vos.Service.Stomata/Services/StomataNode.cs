using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using vos.Service.Shared;
using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;
using vos.Service.Shared.Subscriptions;

namespace vos.Service.Stomata.Services;

public sealed class StomataNode : DagNodeService, IAsyncDisposable
{
    public const string SubjectPort = "subject";
    public const string StampProperty = "climateWorkedOutAt";
    public const string WindRoseCellReading = "windRoseCell";
    public const string HumidityRatioReading = "humidityRatioGramsPerKilogram";
    public const string WindowsOpenOnHourlyAirReading = "windowsOpenOnHourlyAirHours";
    public const string WindowsOpenOnDailyAirReading = "windowsOpenOnDailyAirHours";
    public const string ElevationProperty = "climateDataElevationMetres";
    public const string UtcOffsetProperty = "utcOffsetSeconds";
    public const string LatitudeProperty = "latitude";
    public const string LongitudeProperty = "longitude";
    public const string PrecipitationSeries = "precipitationMillimetres";
    public const string RainSeries = "rainMillimetres";
    public const string SnowWaterReading = "snowfallWaterMillimetres";
    public const string PrevailingWindLeastSteadiness = "prevailingWindLeastSteadiness";
    public const string HourlyAirLimitParticulateMatterTen = "hourlyAirLimitParticulateMatterTenMicrogramsPerCubicMetre";
    public const string HourlyAirLimitParticulateMatterTwoAndAHalf = "hourlyAirLimitParticulateMatterTwoAndAHalfMicrogramsPerCubicMetre";
    public const string DailyAirLimitParticulateMatterTen = "whoDailyLimitParticulateMatterTenMicrogramsPerCubicMetre";
    public const string DailyAirLimitParticulateMatterTwoAndAHalf = "whoDailyLimitParticulateMatterTwoAndAHalfMicrogramsPerCubicMetre";
    public const string LeastHourlyReadingsForADailyMean = "leastHourlyReadingsForADailyMean";
    public const string TemperatureSeries = "temperatureCelsius";
    public const string RelativeHumiditySeries = "relativeHumidityPercent";
    public const string WindSpeedSeries = "windSpeedMetresPerSecond";
    public const string WindDirectionSeries = "windDirectionDegrees";
    public const string ParticulateMatterTenSeries = "particulateMatterTenMicrogramsPerCubicMetre";
    public const string ParticulateMatterTwoAndAHalfSeries = "particulateMatterTwoAndAHalfMicrogramsPerCubicMetre";
    public const string DesignStrategyGroupReading = "designStrategyGroup";
    public const string MetabolicRate = "metabolicRateMet";
    public const string SummerClothing = "summerClothingClo";
    public const string WinterClothing = "winterClothingClo";
    public const string StillAirSpeed = "stillAirMetresPerSecond";
    public const string AirMovementSpeed = "airMovementMetresPerSecond";
    public const string ComfortHumidityRatioLimit = "comfortHumidityRatioLimitGramsPerKilogram";
    public const string IndirectEvaporativeStageShare = "indirectEvaporativeStageShare";
    public const string ComfortInStillAirOutline = "comfortZoneInStillAirOutline";
    public const string ComfortWithAirMovementOutline = "comfortZoneWithAirMovementOutline";
    public const string DirectEvaporativeCoolingOutline = "directEvaporativeCoolingOutline";
    public const string TwoStageEvaporativeCoolingOutline = "twoStageEvaporativeCoolingOutline";
    public const string ComfortInSummerClothingOutline = "comfortZoneInSummerClothingOutline";
    public const string ComfortInWinterClothingOutline = "comfortZoneInWinterClothingOutline";
    public const string ComfortBandRelativeHumidity = "comfortBandRelativeHumidityPercent";
    public const string SummerComfortLower = "summerComfortLowerCelsius";
    public const string SummerComfortUpper = "summerComfortUpperCelsius";
    public const string WinterComfortLower = "winterComfortLowerCelsius";
    public const string WinterComfortUpper = "winterComfortUpperCelsius";
    public const string ComfortableInSummerClothingReading = "comfortableInSummerClothingHours";
    public const string ComfortableInWinterClothingReading = "comfortableInWinterClothingHours";

    public static readonly IReadOnlyList<string> ComfortInputs =
    [
        MetabolicRate, SummerClothing, WinterClothing, StillAirSpeed, AirMovementSpeed, ComfortHumidityRatioLimit, IndirectEvaporativeStageShare,
    ];

    public static readonly IReadOnlyList<string> Outlines =
    [
        ComfortInStillAirOutline, ComfortWithAirMovementOutline, DirectEvaporativeCoolingOutline, TwoStageEvaporativeCoolingOutline,
        ComfortInSummerClothingOutline, ComfortInWinterClothingOutline,
    ];

    public static readonly IReadOnlyDictionary<string, int> HumidityCurveOutlines = new Dictionary<string, int>
    {
        ["relativeHumidityTenPercentOutline"] = 10,
        ["relativeHumidityTwentyPercentOutline"] = 20,
        ["relativeHumidityThirtyPercentOutline"] = 30,
        ["relativeHumidityFortyPercentOutline"] = 40,
        ["relativeHumidityFiftyPercentOutline"] = 50,
        ["relativeHumiditySixtyPercentOutline"] = 60,
        ["relativeHumiditySeventyPercentOutline"] = 70,
        ["relativeHumidityEightyPercentOutline"] = 80,
        ["relativeHumidityNinetyPercentOutline"] = 90,
        ["relativeHumidityOneHundredPercentOutline"] = 100,
    };

    public static readonly IReadOnlyList<string> ComfortLimits = [SummerComfortLower, SummerComfortUpper, WinterComfortLower, WinterComfortUpper];

    private const string ServiceName = "Stomata";

    private static readonly IReadOnlyList<Role> RolesReadWithTheirMembers =
        [.. StomataRoles.WindRose, StomataRoles.DesignStrategyGroup, .. StomataRoles.MonthlyFigures];

    // Every study and site has months of its own, so these kinds are found through their roles and their members are not read with them.
    private static readonly IReadOnlyList<Role> RolesReadWithoutTheirMembers = [StomataRoles.MonthlyPrevailingWind, StomataRoles.MonthlySun];

    private const string NoSubject =
        "Stomata works out the SiteStudy on its 'subject' input: its identifier, or an object naming it by \"id\".";

    private readonly SubscriptionClient _snapshots;
    private readonly IThermalComfort _comfort;
    private readonly ConcurrentDictionary<Guid, Task> _underWay = new();
    private readonly CancellationTokenSource _stopping = new();

    public StomataNode(
        IHttpClientFactory httpClientFactory, ILogger<StomataNode> logger, string myceliumUrl, IThermalComfort comfort,
        LaunchToken? launchToken = null, string? apiKey = null)
        : base(httpClientFactory, logger, myceliumUrl, launchToken, apiKey)
    {
        _snapshots = new SubscriptionClient(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey);
        _comfort = comfort;
    }

    public override IReadOnlyList<PortDescriptor> Ports { get; } =
    [
        PortDescriptor.Input(SubjectPort, "object", required: true),
        PortDescriptor.Output(SubjectPort, "object"),
    ];

    protected override async Task<NodeResult> ExecuteNodeAsync(NodeContext context, CancellationToken cancellationToken)
    {
        var subject = context.Input(SubjectPort);
        var studyId = StudyOf(subject) ?? throw new NodeFailedException(NoSubject);

        var modelNow = await ReadModelTimeAsync(cancellationToken)
            ?? throw new FailureCanBeTriedAgainException("The model's clock could not be read, so the climate is worked out later.");
        var snapshot = await ReadAsync(Selector(studyId), cancellationToken);
        var study = snapshot.Things.FirstOrDefault(thing => thing.Id == studyId)
            ?? throw new NodeFailedException($"The model holds no study {studyId}, so there is no climate to work out.");

        StartUnlessUnderWay(context, study, snapshot, modelNow);
        return NodeResult.Ok(new Dictionary<string, object?> { [SubjectPort] = subject });
    }

    // The broker gives up on a passed-on call long before ten years of hourly readings are worked out, so the work outlives the request.
    private void StartUnlessUnderWay(NodeContext context, SnapshotThing study, SnapshotDocument snapshot, ModelTimeReading modelNow)
    {
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_underWay.TryAdd(study.Id, ended.Task)) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await WorkOutAndStampAsync(study, snapshot, modelNow, _stopping.Token);
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
            }
            catch (Exception failure)
            {
                Logger.LogError(failure, "Stomata could not work out the climate of study {Study} in run {Run}, step {Step}: {Failure}",
                    study.Id, context.RunId, context.NodeId, failure.Message);
            }
            finally
            {
                _underWay.TryRemove(study.Id, out _);
                ended.SetResult();
            }
        });
    }

    internal Task WorkFor(Guid studyId) => _underWay.TryGetValue(studyId, out var work) ? work : Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await Task.WhenAll(_underWay.Values);
    }

    private async Task WorkOutAndStampAsync(
        SnapshotThing study, SnapshotDocument snapshot, ModelTimeReading modelNow, CancellationToken cancellationToken)
    {
        var studyId = study.Id;
        var figures = StudyFigures.None;
        if (SiteOf(snapshot, studyId) is { } siteId)
        {
            var groups = DesignStrategyGroups.From(snapshot);
            ReportGroupsNotTriedInTheirOwnPlace(groups);
            var siteInputs = new StudyInputs(await GetAsync(MyceliumRoutes.ThingProperties(siteId), cancellationToken) ?? Empty, ServiceName);
            (var readings, figures, var sectorByMonth) =
                await WorkOutAsync(studyId, siteId, siteInputs, WindRose.From(snapshot), groups, cancellationToken);
            if (readings.Count > 0)
            {
                Accept(await DepositReadingsAsync(siteId, readings, cancellationToken), "the hourly readings");
                Accept(await ReportHistoryChangedAsync(siteId, cancellationToken), "the change to the site's history");
            }
            if (sectorByMonth is not null) await WriteMonthsAsync(study, snapshot, sectorByMonth, cancellationToken);
            if (siteInputs.WaitingFor([LatitudeProperty, LongitudeProperty]).Count == 0)
                await WriteSunAsync(siteId, siteInputs, snapshot, modelNow.Now.Year, cancellationToken);
        }

        await StampAsync(study, modelNow, figures, cancellationToken);
    }

    private async Task WriteMonthsAsync(
        SnapshotThing study, SnapshotDocument snapshot, IReadOnlyDictionary<int, Guid> sectorByMonth, CancellationToken cancellationToken)
    {
        if (MonthlyPrevailingWinds.From(snapshot, study.Id, out var lacking) is not { } months)
        {
            Logger.LogWarning("Stomata writes no month's prevailing wind, because the model lacks {Lacking}.", lacking);
            return;
        }
        if (months.Write(study.Name ?? study.Id.ToString(), sectorByMonth) is { } write)
            await ApplyAsync(write, "the months' prevailing wind", cancellationToken);
    }

    private async Task WriteSunAsync(
        Guid siteId, StudyInputs siteInputs, SnapshotDocument snapshot, int year, CancellationToken cancellationToken)
    {
        if (MonthlySuns.From(snapshot, siteId, out var lacking) is not { } suns)
        {
            Logger.LogWarning("Stomata writes no month's sun, because the model lacks {Lacking}.", lacking);
            return;
        }

        TimeSpan? utcOffset = siteInputs.WaitingFor([UtcOffsetProperty]).Count == 0
            ? TimeSpan.FromSeconds(siteInputs.Number(UtcOffsetProperty)) : null;
        var held = await ReadAsync(suns.WhichTheSiteHolds, cancellationToken);
        var (write, noLongerKnown) = suns.ChangesTo(
            await ReadAsync(suns.WhatTheyState(held), cancellationToken), year,
            siteInputs.Number(LatitudeProperty), siteInputs.Number(LongitudeProperty), utcOffset);
        foreach (var (row, property) in noLongerKnown) await RetractAsync(row, property, cancellationToken);
        if (write is not null) await ApplyAsync(write, "the months' sun", cancellationToken);
    }

    private async Task RetractAsync(Guid thing, string property, CancellationToken cancellationToken)
    {
        var client = await CreateAuthenticatedClientAsync(BrokerPatience);
        using var response = await client.DeleteAsync(
            $"{MyceliumUrl}/api/things/{thing}/properties/{Uri.EscapeDataString(property)}", cancellationToken);
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound) return;
        throw (int)response.StatusCode >= 500
            ? new FailureCanBeTriedAgainException($"The model could not take {property} off {thing}: {(int)response.StatusCode}")
            : new NodeFailedException($"The model refused to take {property} off {thing}: {(int)response.StatusCode}");
    }

    private async Task ApplyAsync(object fragment, string what, CancellationToken cancellationToken)
    {
        var answer = await AskToApplyFragmentAsync(
            new StringContent(JsonSerializer.Serialize(fragment), Encoding.UTF8, "application/json"), BrokerPatience, cancellationToken);
        if (!answer.IsDone)
            throw (int)answer.Status >= 500
                ? new FailureCanBeTriedAgainException($"The model could not take {what}: {answer.Body}")
                : new NodeFailedException($"The model refused {what}: {answer.Body}");
    }

    private async Task<(List<ObservationSample> Readings, StudyFigures Figures, IReadOnlyDictionary<int, Guid>? SectorByMonth)> WorkOutAsync(
        Guid studyId, Guid siteId, StudyInputs siteInputs, WindRose rose, DesignStrategyGroups groups, CancellationToken cancellationToken)
    {
        var studyInputs = new StudyInputs(await GetAsync(MyceliumRoutes.ThingProperties(studyId), cancellationToken) ?? Empty, ServiceName);

        var hours = HourlyClimate.Join(
            await SeriesAsync(siteId, TemperatureSeries, cancellationToken),
            await SeriesAsync(siteId, RelativeHumiditySeries, cancellationToken),
            await SeriesAsync(siteId, WindSpeedSeries, cancellationToken),
            await SeriesAsync(siteId, WindDirectionSeries, cancellationToken),
            await SeriesAsync(siteId, ParticulateMatterTenSeries, cancellationToken),
            await SeriesAsync(siteId, ParticulateMatterTwoAndAHalfSeries, cancellationToken));

        double? elevation = siteInputs.WaitingFor([ElevationProperty]).Count == 0 ? siteInputs.Number(ElevationProperty) : null;
        var onHourlyAir = LimitsOf(studyInputs, HourlyAirLimitParticulateMatterTen, HourlyAirLimitParticulateMatterTwoAndAHalf) is { } hourlyLimits
            ? WindowsOpen.OnHourlyAir(hours, hourlyLimits)
            : Unknown(hours);
        var onDailyAir = LimitsOf(studyInputs, DailyAirLimitParticulateMatterTen, DailyAirLimitParticulateMatterTwoAndAHalf) is { } dailyLimits
                         && studyInputs.WaitingFor([LeastHourlyReadingsForADailyMean]).Count == 0
            ? WindowsOpen.OnDailyAir(hours, dailyLimits, (int)Math.Ceiling(studyInputs.Number(LeastHourlyReadingsForADailyMean)))
            : Unknown(hours);
        var strategies = elevation is { } studied && studyInputs.WaitingFor(ComfortInputs).Count == 0
            ? new DesignStrategies(_comfort, AssumptionsOf(studyInputs, studied))
            : null;

        var readings = SnowWater.InEachHour(
                await SeriesAsync(siteId, PrecipitationSeries, cancellationToken), await SeriesAsync(siteId, RainSeries, cancellationToken))
            .Select(hour => new ObservationSample(SnowWaterReading, hour.Value, hour.At))
            .ToList();
        var observed = new List<(double Celsius, double HumidityRatioGramsPerKilogram)>();
        for (var at = 0; at < hours.Count; at++)
        {
            var hour = hours[at];
            if (rose.CellOf(hour.WindDirectionDegrees, hour.WindSpeedMetresPerSecond) is { } cell)
                readings.Add(new ObservationSample(WindRoseCellReading, cell, hour.At));
            if (hour is { TemperatureCelsius: { } celsius, RelativeHumidityPercent: { } humidity } && elevation is { } metres)
            {
                var humidityRatio = Psychrometrics.HumidityRatioGramsPerKilogram(celsius, humidity, metres);
                readings.Add(new ObservationSample(HumidityRatioReading, humidityRatio, hour.At));
                observed.Add((celsius, humidityRatio));
                if (strategies is not null)
                {
                    if (groups.Of(new HourTests(strategies, celsius, humidity)) is { } group)
                        readings.Add(new ObservationSample(DesignStrategyGroupReading, group.Id, hour.At));
                    readings.Add(new ObservationSample(ComfortableInSummerClothingReading,
                        Mark(strategies.IsComfortableIn(strategies.Assumptions.SummerClothingClo, celsius, humidity, humidityRatio)), hour.At));
                    readings.Add(new ObservationSample(ComfortableInWinterClothingReading,
                        Mark(strategies.IsComfortableIn(strategies.Assumptions.WinterClothingClo, celsius, humidity, humidityRatio)), hour.At));
                }
            }
            if (onHourlyAir[at] is { } hourly)
                readings.Add(new ObservationSample(WindowsOpenOnHourlyAirReading, hourly, hour.At));
            if (onDailyAir[at] is { } daily)
                readings.Add(new ObservationSample(WindowsOpenOnDailyAirReading, daily, hour.At));
        }
        var figures = new StudyFigures(
            elevation is { } height ? CurvesOf(new HumidityCurves(Psychrometrics.PressureAtElevationKilopascals(height), observed)) : [],
            strategies is null ? [] : OutlinesOf(new ZoneOutlines(strategies, observed)),
            strategies is null ? [] : ComfortLimitsOf(strategies, studyInputs));
        return (readings, figures, SectorByMonth(hours, rose, studyInputs, siteInputs));
    }

    private static IReadOnlyDictionary<int, Guid>? SectorByMonth(
        IReadOnlyList<ClimateHour> hours, WindRose rose, StudyInputs studyInputs, StudyInputs siteInputs)
    {
        if (studyInputs.WaitingFor([PrevailingWindLeastSteadiness]).Count > 0 || siteInputs.WaitingFor([UtcOffsetProperty]).Count > 0)
            return null;
        var sectors = new Dictionary<int, Guid>();
        foreach (var (month, bearing) in PrevailingWind.ByMonth(
                     hours, TimeSpan.FromSeconds(siteInputs.Number(UtcOffsetProperty)), studyInputs.Number(PrevailingWindLeastSteadiness)))
            if (rose.SectorOf(bearing) is { } sector)
                sectors[month] = sector;
        return sectors;
    }

    private void ReportGroupsNotTriedInTheirOwnPlace(DesignStrategyGroups groups)
    {
        foreach (var group in groups.Unordered)
            Logger.LogWarning("Design-strategy group {Group} has no order, so Stomata tries no hour against it.", group.Label);
        foreach (var sharing in groups.SharingAnOrder)
            Logger.LogWarning("Design-strategy groups {Groups} share one order, so Stomata tries them by identifier.",
                string.Join(", ", sharing.Select(group => group.Label)));
    }

    private static ComfortAssumptions AssumptionsOf(StudyInputs inputs, double elevationMetres) => new(
        MetabolicRateMet: inputs.Number(MetabolicRate),
        SummerClothingClo: inputs.Number(SummerClothing),
        WinterClothingClo: inputs.Number(WinterClothing),
        StillAirMetresPerSecond: inputs.Number(StillAirSpeed),
        AirMovementMetresPerSecond: inputs.Number(AirMovementSpeed),
        HumidityRatioLimitGramsPerKilogram: inputs.Number(ComfortHumidityRatioLimit),
        IndirectEvaporativeStageShare: inputs.Number(IndirectEvaporativeStageShare),
        PressureKilopascals: Psychrometrics.PressureAtElevationKilopascals(elevationMetres));

    private static Dictionary<string, string> CurvesOf(HumidityCurves curves) =>
        HumidityCurveOutlines.ToDictionary(curve => curve.Key, curve => curves.At(curve.Value));

    private static Dictionary<string, string> OutlinesOf(ZoneOutlines zones) => new()
    {
        [ComfortInStillAirOutline] = zones.ComfortInStillAir(),
        [ComfortWithAirMovementOutline] = zones.ComfortWithAirMovement(),
        [DirectEvaporativeCoolingOutline] = zones.DirectEvaporativeCooling(),
        [TwoStageEvaporativeCoolingOutline] = zones.TwoStageEvaporativeCooling(),
        [ComfortInSummerClothingOutline] = zones.ComfortInSummerClothing(),
        [ComfortInWinterClothingOutline] = zones.ComfortInWinterClothing(),
    };

    private static Dictionary<string, double> ComfortLimitsOf(DesignStrategies strategies, StudyInputs inputs)
    {
        if (inputs.WaitingFor([ComfortBandRelativeHumidity]).Count > 0) return [];

        var declaredHumidity = inputs.Number(ComfortBandRelativeHumidity);
        var summer = strategies.ClothingZoneAt(strategies.Assumptions.SummerClothingClo, declaredHumidity);
        var winter = strategies.ClothingZoneAt(strategies.Assumptions.WinterClothingClo, declaredHumidity);
        return new()
        {
            [SummerComfortLower] = summer.CoolCelsius,
            [SummerComfortUpper] = summer.WarmCelsius,
            [WinterComfortLower] = winter.CoolCelsius,
            [WinterComfortUpper] = winter.WarmCelsius,
        };
    }

    private static double Mark(bool holds) => holds ? 1.0 : 0.0;

    private sealed record StudyFigures(
        Dictionary<string, string> HumidityCurves, Dictionary<string, string> Zones, Dictionary<string, double> ComfortLimits)
    {
        public static readonly StudyFigures None = new([], [], []);
    }

    private static ParticulateLimits? LimitsOf(StudyInputs inputs, string ten, string twoAndAHalf) =>
        inputs.WaitingFor([ten, twoAndAHalf]).Count == 0 ? new ParticulateLimits(inputs.Number(ten), inputs.Number(twoAndAHalf)) : null;

    private static IReadOnlyList<double?> Unknown(IReadOnlyList<ClimateHour> hours) => [.. hours.Select(_ => (double?)null)];

    private static readonly JsonElement Empty = JsonDocument.Parse("{}").RootElement.Clone();

    private async Task<IReadOnlyList<Reading>> SeriesAsync(Guid siteId, string series, CancellationToken cancellationToken)
    {
        var answer = await GetAsync($"/api/things/{siteId}/properties/{Uri.EscapeDataString(series)}/observations", cancellationToken);
        if (answer is not { } observations || !observations.TryGetProperty("samples", out var samples)) return [];
        return
        [
            .. samples.EnumerateArray()
                .Where(sample => sample.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number)
                .Select(sample => new Reading(sample.GetProperty("observedAt").GetDateTime().ToUniversalTime(), sample.GetProperty("value").GetDouble())),
        ];
    }

    // Null where the model holds no such Thing or property, which leaves a series or an input unknown rather than failing the run.
    private async Task<JsonElement?> GetAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var client = await CreateAuthenticatedClientAsync(BrokerPatience);
            using var response = await client.GetAsync($"{MyceliumUrl}{path}", cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if ((int)response.StatusCode >= 500)
                throw new FailureCanBeTriedAgainException($"The model could not answer {path}: {(int)response.StatusCode}");
            if (!response.IsSuccessStatusCode)
                throw new NodeFailedException($"The model refused {path}: {(int)response.StatusCode}");
            return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).Clone();
        }
        catch (HttpRequestException unreachable)
        {
            throw new FailureCanBeTriedAgainException($"The model could not be reached for {path}: {unreachable.Message}");
        }
    }

    public static SubscriptionSelector Selector(Guid studyId) => new()
    {
        Ids =
        [
            studyId, LandIntakeRoles.StudiedSite.Id, .. RoleBindings.Identifiers(RolesReadWithTheirMembers),
            .. RoleBindings.Identifiers(RolesReadWithoutTheirMembers),
        ],
        Names = [RoleBindings.BindsPredicateName, PlatformPredicates.Is],
        BoundTypes = RoleBindings.Identifiers(RolesReadWithTheirMembers),
        Traverse = [RoleBindings.FollowBindings, new TraverseRule { PredicateRole = PlatformRoles.Holding.Id }],
        IncludeRelationships = true,
    };

    private async Task<SnapshotDocument> ReadAsync(SubscriptionSelector selector, CancellationToken cancellationToken)
    {
        try
        {
            return (await _snapshots.ReadSnapshotAsync(selector, cancellationToken)).Snapshot;
        }
        catch (HttpRequestException unreachable) when (unreachable.StatusCode is null or >= HttpStatusCode.InternalServerError)
        {
            throw new FailureCanBeTriedAgainException($"The model could not be read: {unreachable.Message}");
        }
        catch (HttpRequestException refused)
        {
            throw new NodeFailedException($"The model refused the read: {refused.Message}");
        }
    }

    private static Guid? SiteOf(SnapshotDocument snapshot, Guid studyId)
    {
        if (snapshot.Bound(LandIntakeRoles.StudiedSite) is not [var studies]) return null;
        return snapshot.Relationships
            .Where(edge => edge.SubjectId == studyId && edge.PredicateId == studies.Id)
            .Select(edge => (Guid?)edge.TargetId)
            .FirstOrDefault();
    }

    private static void Accept(BrokerAnswer answer, string what)
    {
        if (answer.Accepted) return;
        if (answer.CanBeTriedAgain)
            throw new FailureCanBeTriedAgainException($"The model could not take {what} now: {answer.Refusal}", answer.Wait);
        throw new NodeFailedException($"The model refused {what}: {answer.Refusal}");
    }

    private async Task StampAsync(
        SnapshotThing study, ModelTimeReading modelNow, StudyFigures figures, CancellationToken cancellationToken)
    {
        var properties = new Dictionary<string, object>
        {
            [StampProperty] = new { typeInfo = "vos.DateTime", value = modelNow.Now.UtcDateTime },
        };
        foreach (var (name, outline) in figures.HumidityCurves.Concat(figures.Zones)) properties[name] = new { typeInfo = "vos.ChartShape", value = outline };
        foreach (var (name, limit) in figures.ComfortLimits) properties[name] = new { typeInfo = "vos.Double", value = limit };
        var fragment = new
        {
            Name = $"{study.Name} climate worked out",
            Things = new[]
            {
                new
                {
                    study.Id,
                    Name = study.Name ?? study.Id.ToString(),
                    Properties = properties,
                },
            },
        };
        var answer = await AskToApplyFragmentAsync(
            new StringContent(JsonSerializer.Serialize(fragment), Encoding.UTF8, "application/json"), BrokerPatience, cancellationToken);
        if (!answer.IsDone)
            throw (int)answer.Status >= 500
                ? new FailureCanBeTriedAgainException($"The model could not take the stamp: {answer.Body}")
                : new NodeFailedException($"The model refused the stamp: {answer.Body}");
    }

    private static Guid? StudyOf(JsonElement? subject)
    {
        var named = subject is { ValueKind: JsonValueKind.Object } thing && thing.TryGetProperty("id", out var id) ? id : subject;
        return named is { ValueKind: JsonValueKind.String } text && Guid.TryParse(text.GetString(), out var parsed) ? parsed : null;
    }
}
