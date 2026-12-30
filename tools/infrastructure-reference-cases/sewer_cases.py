"""What a round pipe carries when it is filled to three quarters, and the fall that is too fast for it, by EPA SWMM."""
import json
import math
import pathlib
import tempfile

from pyswmm import Links, Simulation

OUTPUT = pathlib.Path(__file__).resolve().parents[2] / "Tests/vos.Service.Ecotone.Tests/ReferenceCases/pipes.json"

DIAMETERS_MILLIMETRES = [200, 250, 315, 400, 600]
GRADIENTS_PERCENT = [0.2, 0.5, 2.0]
ROUGHNESS = 0.013
FILLING_SHARE = 0.75
GREATEST_VELOCITY_METRES_PER_SECOND = 2.5
LENGTH_METRES = 100
HALVINGS = 18

MODEL = """[OPTIONS]
FLOW_UNITS LPS
FLOW_ROUTING KINWAVE
START_DATE 01/01/2026
START_TIME 00:00:00
END_DATE 01/01/2026
END_TIME 01:00:00
REPORT_STEP 00:05:00
WET_STEP 00:05:00
DRY_STEP 00:05:00
ROUTING_STEP 5

[JUNCTIONS]
start {start_level} 10 0 0 0

[OUTFALLS]
end 0 FREE NO

[CONDUITS]
pipe start end {length} {roughness} 0 0 0 0

[XSECTIONS]
pipe CIRCULAR {diameter} 0 0 0 1

[INFLOWS]
start FLOW "" FLOW 1.0 1.0 {flow}
"""


def filling_share(folder, diameter_metres, gradient, flow):
    path = folder / "pipe.inp"
    path.write_text(MODEL.format(
        start_level=gradient * LENGTH_METRES, length=LENGTH_METRES, roughness=ROUGHNESS, diameter=diameter_metres, flow=flow))
    with Simulation(str(path)) as simulation:
        pipe = Links(simulation)["pipe"]
        for _ in simulation:
            depth = pipe.depth
    return depth / diameter_metres


def halve(low, high, is_too_much):
    for _ in range(HALVINGS):
        middle = (low + high) / 2
        low, high = (low, middle) if is_too_much(middle) else (middle, high)
    return (low + high) / 2


def flow_at_the_filling(folder, diameter_metres, gradient):
    fastest = 10 * math.pi * diameter_metres**2 / 4 * 1000
    return halve(0, fastest, lambda flow: filling_share(folder, diameter_metres, gradient, flow) > FILLING_SHARE)


def velocity(diameter_metres, litres_per_second):
    angle = 2 * math.acos(1 - 2 * FILLING_SHARE)
    return litres_per_second / 1000 / (diameter_metres**2 / 8 * (angle - math.sin(angle)))


def main():
    with tempfile.TemporaryDirectory() as name:
        folder = pathlib.Path(name)
        cases = [
            {
                "diameterMillimetres": diameter,
                "greatestGradientPercent": round(100 * halve(0.001, 0.2, lambda gradient: velocity(
                    diameter / 1000, flow_at_the_filling(folder, diameter / 1000, gradient)) > GREATEST_VELOCITY_METRES_PER_SECOND), 4),
                "flows": [
                    {"gradientPercent": gradient, "litresPerSecond": round(flow_at_the_filling(folder, diameter / 1000, gradient / 100), 4)}
                    for gradient in GRADIENTS_PERCENT
                ],
            }
            for diameter in DIAMETERS_MILLIMETRES
        ]
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print(f"{len(cases)} pipes written to {OUTPUT}")


if __name__ == "__main__":
    main()
