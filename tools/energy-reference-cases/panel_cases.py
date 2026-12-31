"""Radiation on a tilted panel, by the irradiance calculation of NREL's System Advisor Model."""
import itertools
import json
import math
import pathlib

import PySAM.Irradproc as irradproc

OUTPUT = pathlib.Path(__file__).resolve().parents[2] / "Tests/vos.Service.EnergyBalance.Tests/ReferenceCases/panels.json"

YEAR = 2025
DAYS = [(3, 20), (6, 21), (9, 22), (12, 21)]
LATITUDES = [25.0, 52.0, -35.0]
LONGITUDE = 55.0
TILTS = [15, 40]
DIRECT_NORMAL_WATTS = 700.0
DIFFUSE_WATTS = 120.0
GROUND_REFLECTANCE = 0.3
# Nearer the horizon the program takes the middle of the sunlit part of an hour instead of the middle of the hour.
HIGHEST_ZENITH_DEGREES = 78
ISOTROPIC_SKY = 0
BEAM_AND_DIFFUSE = 0
FIXED_PANEL = 0


def cases_of(latitude, tilt):
    times = [(month, day, hour) for (month, day), hour in itertools.product(DAYS, range(24))]
    module = irradproc.new()
    module.IrradianceProcessor.assign({
        "irrad_mode": BEAM_AND_DIFFUSE,
        "sky_model": ISOTROPIC_SKY,
        "track_mode": FIXED_PANEL,
        "beam": [DIRECT_NORMAL_WATTS] * len(times),
        "diff": [DIFFUSE_WATTS] * len(times),
        "year": [YEAR] * len(times),
        "month": [month for month, _, _ in times],
        "day": [day for _, day, _ in times],
        "hour": [hour for _, _, hour in times],
        "minute": [30] * len(times),
        "lat": latitude,
        "lon": LONGITUDE,
        "tz": 0,
        "elevation": 0,
        "pressure": 1013.25,
        "tamb": 15,
        "tilt": tilt,
        "azimuth": 180 if latitude >= 0 else 0,
        "albedo_const": GROUND_REFLECTANCE,
    })
    module.execute(0)
    calculated = module.Outputs
    for index, (month, day, hour) in enumerate(times):
        if calculated.sun_zen[index] > HIGHEST_ZENITH_DEGREES:
            continue
        direct = DIRECT_NORMAL_WATTS * math.cos(math.radians(calculated.sun_zen[index]))
        yield {
            "middleOfTheHour": f"{YEAR}-{month:02}-{day:02}T{hour:02}:30:00Z",
            "latitudeDegrees": latitude,
            "longitudeDegrees": LONGITUDE,
            "tiltDegrees": tilt,
            "globalWatts": round(direct + DIFFUSE_WATTS, 3),
            "directWatts": round(direct, 3),
            "panelWatts": round(
                calculated.poa_beam[index] + calculated.poa_skydiff[index] + calculated.poa_gnddiff[index], 3),
        }


def main():
    cases = [case for latitude, tilt in itertools.product(LATITUDES, TILTS) for case in cases_of(latitude, tilt)]
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print(f"{len(cases)} cases written to {OUTPUT}")


if __name__ == "__main__":
    main()
