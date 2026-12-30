# Reference cases for the energy balance

`network_cases.py` calculates the voltage at the end of a low-voltage feeder with [OpenDSS](https://www.epri.com/pages/sa/opendss), a published
load-flow program. The tests of `vos.Service.EnergyBalance` compare the service's short calculation with these cases.

The cases are kept in `Tests/vos.Service.EnergyBalance.Tests/ReferenceCases/network.json`, so a test run does not need OpenDSS. Run the script again
only when a case or the network's design changes:

```bash
python3 -m venv /tmp/energy-reference-cases
/tmp/energy-reference-cases/bin/pip install -r tools/energy-reference-cases/requirements.txt
/tmp/energy-reference-cases/bin/python tools/energy-reference-cases/network_cases.py
```
