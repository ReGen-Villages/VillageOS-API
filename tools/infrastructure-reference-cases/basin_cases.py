"""The most water a basin with a limited outflow holds, over storms of each length in a rain table, by EPA SWMM."""
import json
import pathlib
import tempfile

from pyswmm import Nodes, Simulation

OUTPUT = pathlib.Path(__file__).resolve().parents[2] / "Tests/vos.Service.Watershed.Tests/ReferenceCases/basins.json"

# The two storms of Tests/vos.Service.Watershed.Tests/GuidelineRain.cs, in millimetres an hour.
DURATIONS_MINUTES = [1440, 720, 360, 300, 240, 180, 120, 90, 60, 45, 30, 20, 15, 10]
STORMS = {
    "OneInFive": [1.93, 3.68, 6.22, 7.21, 8.62, 10.81, 15.11, 18.66, 25.35, 31.78, 41.68, 53.54, 63.34, 76.98],
    "OneInHundred": [6.1, 11.44, 18.12, 20.66, 24.61, 31.06, 44.32, 53.52, 72.81, 90.83, 111.63, 134.49, 155.29, 188.11],
}
LANDS = [(14, 0.6, 0.25), (14, 0.6, 0.1), (50, 0.4, 0.6), (3, 0.8, 0.05)]
ROOF_AND_PAVING_COEFFICIENT = 0.85
PLANTED_GROUND_COEFFICIENT = 0.15
RAIN_STEP_MINUTES = 5
BASIN_SQUARE_METRES = 1000

MODEL = """[OPTIONS]
FLOW_UNITS CMS
INFILTRATION HORTON
FLOW_ROUTING KINWAVE
START_DATE 01/01/2026
START_TIME 00:00:00
END_DATE 01/{end_day:02}/2026
END_TIME {end_time}
REPORT_STEP 00:05:00
WET_STEP 00:00:10
DRY_STEP 00:00:10
ROUTING_STEP 10

[RAINGAGES]
gauge INTENSITY 0:05 1.0 TIMESERIES storm

[SUBCATCHMENTS]
paved gauge basin {paved} {paved_runs_off} {width} 1 0
planted gauge basin {planted} {planted_runs_off} {width} 1 0

[SUBAREAS]
paved 0.01 0.1 0 0 100 OUTLET
planted 0.01 0.1 0 0 100 OUTLET

[INFILTRATION]
paved 5000 5000 4 7 0
planted 5000 5000 4 7 0

[STORAGE]
basin 0 1000 0 FUNCTIONAL 0 0 {basin} 0 0

[OUTFALLS]
away -1 FREE NO

[OUTLETS]
limit basin away 0 TABULAR/DEPTH allowed NO

[CURVES]
allowed RATING 0 0
allowed 0.001 {outflow}
allowed 1000 {outflow}

[TIMESERIES]
{rain}
"""


def clock(minutes):
    return f"{minutes // 60}:{minutes % 60:02}"


def most_water(folder, hectares, paved_share, outflow, minutes, millimetres_per_hour):
    end = minutes + 60
    rain = [f"storm {clock(at)} {millimetres_per_hour if at < minutes else 0}" for at in range(0, minutes + 1, RAIN_STEP_MINUTES)]
    path = folder / "basin.inp"
    path.write_text(MODEL.format(
        end_day=1 + end // 1440, end_time=f"{end % 1440 // 60:02}:{end % 60:02}:00",
        paved=hectares * paved_share, planted=hectares * (1 - paved_share), width=hectares * 10_000,
        paved_runs_off=ROOF_AND_PAVING_COEFFICIENT * 100, planted_runs_off=PLANTED_GROUND_COEFFICIENT * 100,
        basin=BASIN_SQUARE_METRES, outflow=outflow, rain="\n".join(rain)))
    with Simulation(str(path)) as simulation:
        basin = Nodes(simulation)["basin"]
        return max(basin.volume for _ in simulation)


def main():
    cases = []
    with tempfile.TemporaryDirectory() as name:
        for storm, intensities in STORMS.items():
            for hectares, paved_share, outflow in LANDS:
                held = [
                    (most_water(pathlib.Path(name), hectares, paved_share, outflow, minutes, rain), minutes)
                    for minutes, rain in zip(DURATIONS_MINUTES, intensities)
                ]
                storage, minutes = max(held)
                cases.append({
                    "storm": storm, "hectares": hectares, "roofAndPavingShare": paved_share, "largestOutflowCubicMetresPerSecond": outflow,
                    "storageCubicMetres": round(storage, 2), "decidingStormMinutes": minutes,
                })
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print(f"{len(cases)} cases written to {OUTPUT}")


if __name__ == "__main__":
    main()
