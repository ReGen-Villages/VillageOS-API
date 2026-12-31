"""Voltage drop from a transformer's supply to the last home on its feeders, by OpenDSS."""
import itertools
import json
import pathlib

import opendssdirect as dss

OUTPUT = pathlib.Path(__file__).resolve().parents[2] / "Tests/vos.Service.EnergyBalance.Tests/ReferenceCases/network.json"

HOMES_PER_TRANSFORMER = [20, 40, 80]
HOME_PEAK_KILOWATTS = [2.0, 4.0]
FEEDER_METRES = [150, 300]
POWER_FACTORS = [0.92, 1.0]

CABLE_RESISTANCE_OHMS_PER_KILOMETRE = 0.125
CABLE_REACTANCE_OHMS_PER_KILOMETRE = 0.07
TRANSFORMER_KILOVOLT_AMPERES = 1000
TRANSFORMER_LOAD_LOSS_PERCENT = 1
TRANSFORMER_SHORT_CIRCUIT_VOLTAGE_PERCENT = 5
FEEDERS = 2


def run(command):
    dss.Text.Command(command)
    if dss.Error.Number():
        raise RuntimeError(f"{command}: {dss.Error.Description()}")


def voltage_drop_percent(homes, home_kilowatts, feeder_metres, power_factor):
    homes_per_feeder = homes // FEEDERS
    section_kilometres = feeder_metres / 1000 / homes_per_feeder
    run("clear")
    run("new circuit.network basekv=11 pu=1.0 phases=3 bus1=supply MVAsc3=1000000 MVAsc1=1000000")
    run(
        "new transformer.local phases=3 windings=2 buses=(supply, station) conns=(delta, wye) kvs=(11, 0.4)"
        f" kvas=({TRANSFORMER_KILOVOLT_AMPERES}, {TRANSFORMER_KILOVOLT_AMPERES})"
        f" xhl={TRANSFORMER_SHORT_CIRCUIT_VOLTAGE_PERCENT} %loadloss={TRANSFORMER_LOAD_LOSS_PERCENT}"
    )
    for feeder in range(FEEDERS):
        before = "station"
        for home in range(1, homes_per_feeder + 1):
            here = f"f{feeder}h{home}"
            run(
                f"new line.{here} phases=3 bus1={before} bus2={here} length={section_kilometres} units=km"
                f" r1={CABLE_RESISTANCE_OHMS_PER_KILOMETRE} x1={CABLE_REACTANCE_OHMS_PER_KILOMETRE}"
                f" r0={CABLE_RESISTANCE_OHMS_PER_KILOMETRE} x0={CABLE_REACTANCE_OHMS_PER_KILOMETRE} c1=0 c0=0"
            )
            run(f"new load.{here} phases=3 bus1={here} kv=0.4 kw={home_kilowatts} pf={power_factor} model=1 vminpu=0.7")
            before = here
    run("set voltagebases=[11, 0.4]")
    run("calcvoltagebases")
    run("solve")
    if not dss.Solution.Converged():
        raise RuntimeError("the load flow did not converge")
    dss.Circuit.SetActiveBus(f"f0h{homes_per_feeder}")
    return (1 - min(dss.Bus.puVmagAngle()[::2])) * 100


def main():
    cases = [
        {
            "homesPerTransformer": homes,
            "homePeakKilowatts": kilowatts,
            "feederMetres": metres,
            "powerFactor": power_factor,
            "voltageDropPercent": round(voltage_drop_percent(homes, kilowatts, metres, power_factor), 4),
        }
        for homes, kilowatts, metres, power_factor in itertools.product(
            HOMES_PER_TRANSFORMER, HOME_PEAK_KILOWATTS, FEEDER_METRES, POWER_FACTORS
        )
    ]
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(json.dumps(cases, indent=2) + "\n", encoding="utf-8")
    print(f"{len(cases)} cases written to {OUTPUT}")


if __name__ == "__main__":
    main()
