# Reference cases for the energy balance

The tests of `vos.Service.EnergyBalance` compare the service's short calculations with two published programs.

| Script | Program | What it calculates |
| --- | --- | --- |
| `network_cases.py` | [OpenDSS](https://www.epri.com/pages/sa/opendss), a load-flow program | the voltage at the end of a low-voltage feeder |
| `panel_cases.py` | [System Advisor Model](https://sam.nrel.gov), through its Python package | the sun's radiation on a tilted panel |

The cases are kept in `Tests/vos.Service.EnergyBalance.Tests/ReferenceCases`, so a test run needs neither program. Run a script again
only when its cases or the calculation's design change:

```bash
python3 -m venv /tmp/energy-reference-cases
/tmp/energy-reference-cases/bin/pip install -r tools/energy-reference-cases/requirements.txt
/tmp/energy-reference-cases/bin/python tools/energy-reference-cases/network_cases.py
/tmp/energy-reference-cases/bin/python tools/energy-reference-cases/panel_cases.py
```
