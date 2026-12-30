# Stomata

**Works out a study's climate, as a pipeline step, from its site's hourly history.**

A pipeline hands Stomata a SiteStudy on its `subject` input. Stomata finds the study's site along the predicate the
`StudiedSite` role binds, and reads the site's hourly history of these series: `temperatureCelsius`,
`relativeHumidityPercent`, `windSpeedMetresPerSecond`, `windDirectionDegrees`, `precipitationMillimetres`,
`rainMillimetres`, `particulateMatterTenMicrogramsPerCubicMetre` and `particulateMatterTwoAndAHalfMicrogramsPerCubicMetre`. Where one
instant holds more than one reading, the last one received is used.

For each hour it writes these readings onto the site:

| Reading | What it holds | Left out for an hour |
| --- | --- | --- |
| `windRoseCell` | the WindRoseCell whose sector holds the wind's direction and whose speed class holds its speed. The sectors, classes and cells are read from the model through the `WindDirectionSector`, `WindSpeedClass` and `WindRoseCell` roles, so their bounds are the model's | with no direction or no speed, and with still air: the provider gives still air a direction that is no measurement, so the rose's shares are taken over the hours that have a cell |
| `humidityRatioGramsPerKilogram` | grams of water a kilogram of dry air, by ASHRAE Handbook, Fundamentals (2017), chapter 1: the Hyland-Wexler saturation pressure, and the standard atmosphere's pressure at the site's `climateDataElevationMetres` | with no temperature or no humidity, and for every hour while the elevation is unknown |
| `windowsOpenOnHourlyAirHours` | 1 when the hour's PM10 and PM2.5 are within the study's `hourlyAirLimitParticulateMatterTenMicrogramsPerCubicMetre` and `hourlyAirLimitParticulateMatterTwoAndAHalfMicrogramsPerCubicMetre`, else 0 | with either particulate reading missing |
| `windowsOpenOnDailyAirHours` | 1 when the means of PM10 and of PM2.5 over the 24 hours of time up to and including the hour are within the study's `whoDailyLimitParticulateMatterTenMicrogramsPerCubicMetre` and `whoDailyLimitParticulateMatterTwoAndAHalfMicrogramsPerCubicMetre`, else 0. Readings at uneven instants count by when they fell | while either pollutant has fewer readings in the day than the study's `leastHourlyReadingsForADailyMean`, which starts at 18, the 75 % the European Union's air quality directive (2008/50/EC) asks of a daily mean. So the first 17 hours of a history have none |
| `designStrategyGroup` | the first design-strategy group whose tests the hour passes, as the API Field Guide's Climate table sets out. The groups are read from the model through the `DesignStrategyGroup` role, a group beneath a kind of group included, and tried by their `order`, then by identifier where two share one; each holds the tests it asks, as booleans such as `insideStillAirZone` or `reachedByDirectEvaporation`, and a test it leaves out is not asked. A group with no `order` is never tried. Either model mistake is logged once a run, naming the groups. The comfort zones use the study's `metabolicRateMet`, `summerClothingClo`, `winterClothingClo`, `stillAirMetresPerSecond` and `airMovementMetresPerSecond`; the humidity limit is `comfortHumidityRatioLimitGramsPerKilogram`, and the indirect stage's share `indirectEvaporativeStageShare` | with no temperature or no humidity; for every hour while the elevation or any of those inputs is unknown; and where no group the model holds takes the hour |
| `comfortableInSummerClothingHours` | 1 when the hour's comfort score at its own temperature and relative humidity, in still air and at the study's `summerClothingClo`, is within -0.5 to +0.5 and its humidity ratio is within the study's `comfortHumidityRatioLimitGramsPerKilogram`, else 0 | with no temperature or no humidity, and for every hour while the elevation or a comfort input is unknown |
| `comfortableInWinterClothingHours` | the same at the study's `winterClothingClo` | as above |
| `snowfallWaterMillimetres` | the hour's snow as millimetres of water: its precipitation less its rain, and 0 where the source's rounding states more rain than precipitation | with either reading missing |

While the study states no value for a particulate limit, the reading that uses it is left out for every hour. So is
`windowsOpenOnDailyAirHours` while `leastHourlyReadingsForADailyMean` is unknown.

With the stamp it writes the study's outlines, `comfortZoneInStillAirOutline`,
`comfortZoneWithAirMovementOutline`, `directEvaporativeCoolingOutline` and `twoStageEvaporativeCoolingOutline`,
as the Field Guide describes them. An evaporative outline no recorded air reaches is written as the empty
Polygon, never left out, so a study never keeps an outline from inputs it no longer holds. While the elevation or
a comfort input is unknown, none of these is written.

It also writes a curve of constant relative humidity at each 10 %, `relativeHumidityTenPercentOutline` to
`relativeHumidityOneHundredPercentOutline`, as the Field Guide describes them. They need only the elevation and the
hours, so they are written while a comfort input is unknown.

Two more outlines, `comfortZoneInSummerClothingOutline` and `comfortZoneInWinterClothingOutline`, are drawn
against relative humidity: air temperature across, relative humidity in percent up, one row at each 5 % where the
comfort score in that clothing is -0.5 and +0.5 in still air. Each row is cut off where its air holds the study's
humidity ratio limit at the site's air pressure, and the outline has a corner where its warm edge meets that limit
and one where its cool edge does, which is the top of the zone.

It also writes comfort limits as numbers, `summerComfortLowerCelsius`, `summerComfortUpperCelsius`,
`winterComfortLowerCelsius` and `winterComfortUpperCelsius`: the temperatures where the comfort score in that
clothing is -0.5 and +0.5 in still air at the study's `comfortBandRelativeHumidityPercent`. The humidity ratio
limit does not cut these comfort limits. A study that declares no such humidity gets no limit and everything else. A study
that loses an input keeps the limits and outlines it was last given.

After the readings, it relates each month of the study to the WindDirectionSector its wind prevails from:

- **The rule.** For each month in the site's own time (`utcOffsetSeconds`), every hour with a direction and a speed
  the site holds adds its speed times the unit vector of its direction. The bearing is the direction of the sum, and
  goes to its sector by `centreDegrees`, by the rule the rose cells use. This is the rule of the yearly
  `prevailingWindFromDegrees`.
- **The limit.** A month whose steadiness (the sum's length over the total speed) is under the study's
  `prevailingWindLeastSteadiness` has no prevailing wind.
- **The write.** Along the predicate the `Holding` role binds, the study holds one Thing of the kind the
  `MonthlyPrevailingWind` role binds for each month the `MonthOfTheYear` role's kind holds. Each relates to its month along the `forMonth` predicate and to its sector
  along the `prevailsFrom` predicate. A run finds the Thing of a month by these relationships, so it also finds the
  ones a promotion copied, whose identifiers are new. One it has to make takes its identifier from the study and the
  month. One write makes what is missing, relates each changed sector, and retracts the sector it replaces. A run that changes nothing writes nothing. A read of the model at an instant between two runs holds the
  earlier sector only when it asks for retracted items.
- **When it is left out.** With the limit or the site's offset unknown, nothing is written. With the vocabulary
  missing, or with the months not each stating a different `order` from 1 to 12, nothing is written
  and a warning names what is missing. The rest of the run goes on.

It then writes the sun of each month onto the site, for the month's fifteenth day in the year of the model's clock:

- **The figures.** `noonHeightDegrees`, the bearings the sun rises and sets at (`sunriseBearingDegrees`,
  `sunsetBearingDegrees`), clockwise from north, and the hours it does (`sunriseHour`, `sunsetHour`) in the site's own
  time. The method is the solar calculator's of the United States National Oceanic and Atmospheric Administration.
- **The write.** Along the predicate the `Holding` role binds, the site holds one Thing of the kind the `MonthlySun`
  role binds for each month, related to its month along the `forMonth` predicate. They are found and made as the
  prevailing winds are, with an identifier from the site and the month. A run that changes nothing writes nothing.
- **When a figure is left out.** A month in which the sun does not rise or set holds only the noon height, and bearings
  or hours an earlier run left there are taken off. With the site's offset unknown, the hours are left out. With its
  latitude or longitude unknown, no month is written. A site with no history still gets its sun.

The readings go through the bulk route, which sets off no recompute for each reading. Stomata then asks the
platform once to judge the site's history again, and last writes `climateWorkedOutAt` onto the study: the
model's time as the platform told it before Stomata read the study's inputs, never this machine's, so a correction
made during a run is later than the stamp. A clock it cannot read fails the call before anything is read, as one the
orchestrator may try again. It writes
that stamp on every run that reaches the end, a study with no site or no history included, so the study leaves the
range that started it.

Stomata answers the call once it has read the model's clock and found the study, and works the study out after
the answer, one piece of work for each study: a call for a study already being worked out starts nothing. A
subject naming no study or a study the model does not hold fails the call; a model it cannot reach before the
answer is a failure the orchestrator may try again. After the answer, a model it cannot reach, one that cannot
take the readings now, or readings the model refuses are logged as an error naming the study, the run and the
step. None of these writes the stamp, so the study stays in the range, and the run sees the failure only when its
wait for the stamp passes its limit. Stopping Stomata stops the work under way and writes no stamp.

Mycelium launches it on the port its service Thing names, the first time a pipeline calls the connection that
reaches it. The deploy's build of the services checkout builds it with the rest of the solution.
