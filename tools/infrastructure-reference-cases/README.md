# Reference cases for the checks of a drawn village

The tests of `vos.Service.Ecotone` and of the storm water basin in `vos.Service.Watershed` compare the services' calculations with two
published programs.

| Script | Program | What it calculates |
| --- | --- | --- |
| `route_cases.py` | [NetworkX](https://networkx.org), a library for networks | routes from the entrances, the longest drive from the fire station, homes that one blocked street or entrance cuts off, dead ends |
| `sewer_cases.py` | [EPA SWMM](https://www.epa.gov/water-research/storm-water-management-model-swmm), through the `swmm-toolkit` package | the flow in a pipe filled to three quarters, and the fall at which it flows at the greatest velocity |
| `basin_cases.py` | EPA SWMM | the most water a basin holds in storms of each length |

The cases are kept in the `ReferenceCases` folder of each test project, so a test run needs neither program. Run a script again only when
its cases or the calculation's design change. `swmm-toolkit` stays at 0.16.0, which has no package for Python 3.14: macOS refuses to load
0.16.1, 0.16.2 and 0.17.0, because two of their libraries have an invalid signature.

```bash
python3.13 -m venv /tmp/infrastructure-reference-cases
/tmp/infrastructure-reference-cases/bin/pip install -r tools/infrastructure-reference-cases/requirements.txt
/tmp/infrastructure-reference-cases/bin/python tools/infrastructure-reference-cases/route_cases.py
/tmp/infrastructure-reference-cases/bin/python tools/infrastructure-reference-cases/sewer_cases.py
/tmp/infrastructure-reference-cases/bin/python tools/infrastructure-reference-cases/basin_cases.py
```
