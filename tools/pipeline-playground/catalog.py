"""The playground content: the service catalog and the example pipelines.

This is data only: `generate.py` turns it into Things and relationships. Add a service to `SERVICES` or
a pipeline to `PIPELINES` and it appears on the Trellis Pipeline page (services in the palette,
pipelines in the Load list) the next time the generator runs.

A port's `type` says which wires it accepts: an empty type or "any" accepts every wire. A port with
`collection` true makes the Pipeline page run its node once for each item of a list wired into it.
"""

# Each service becomes a palette entry: a PlatformServiceConnection (carrying the Subdomain a run calls
# to) bound to a Service that declares the ports. `subdomain` values match real services where one
# exists (echo, water-reserve, energy-balance, metabolism, model-bridge), so a saved pipeline can also be
# run against a live platform; the rest are stand-ins that only answer calls, so the editor can still be
# tried end to end.
# Every service rehearses except the real ones nobody has yet checked to write nothing, marked "rehearses": False.
#
# port tuple = (portName, direction, type, required, collection)
def _in(name, type="any", required=False, collection=False):
    return (name, "in", type, required, collection)


def _out(name, type="any"):
    return (name, "out", type, False, False)


SERVICES = [
    {"key": "generate", "label": "Generate Text", "subdomain": "generate",
     "ports": [_out("echo", "string")]},
    {"key": "timer", "label": "Timer Tick", "subdomain": "timer",
     "ports": [_out("tick", "number")]},
    {"key": "random", "label": "Random Number", "subdomain": "random",
     "ports": [_out("value", "number")]},
    {"key": "site-params", "label": "Site Parameters", "subdomain": "site-params",
     "ports": [_out("population", "number"), _out("area", "number"), _out("households", "number")]},

    {"key": "echo", "label": "Echo", "subdomain": "echo",
     "ports": [_in("message", "string", required=True), _out("echo", "string")]},
    {"key": "uppercase", "label": "Uppercase", "subdomain": "uppercase",
     "ports": [_in("text", "string", required=True), _out("text", "string")]},
    {"key": "reverse", "label": "Reverse", "subdomain": "reverse",
     "ports": [_in("text", "string", required=True), _out("text", "string")]},
    {"key": "merge", "label": "JSON Merge", "subdomain": "merge",
     "ports": [_in("in", "any", required=True), _out("out", "any")]},
    {"key": "format-report", "label": "Format Report", "subdomain": "format-report",
     "ports": [_in("data", "any", required=True), _out("text", "string")]},

    {"key": "multiply", "label": "Multiply", "subdomain": "multiply",
     "ports": [_in("value", "number", required=True), _in("factor", "number"), _out("result", "number")]},
    {"key": "sum", "label": "Sum", "subdomain": "sum",
     "ports": [_in("a", "number", required=True), _in("b", "number", required=True), _out("total", "number")]},

    {"key": "water-reserve", "label": "Water Reserve", "subdomain": "water-reserve", "rehearses": False,
     "ports": [_in("population", "number", required=True),
               _in("domesticWaterLitresPerResidentPerDay", "number", required=True),
               _in("storageCapacityM3", "number", required=True),
               _out("daysOfSupply", "number")]},
    {"key": "energy-balance", "label": "Energy Balance", "subdomain": "energy-balance", "rehearses": False,
     "ports": [_in("solarPvAreaM2", "number", required=True),
               _in("solarResourceKwhPerM2PerYear", "number", required=True),
               _in("moduleEfficiency", "number", required=True),
               _in("performanceRatio", "number", required=True),
               _in("solarSoilingLoss", "number", required=True),
               _in("otherGenerationMwhPerYear", "number", required=True),
               _in("annualConsumptionMwhPerYear", "number", required=True),
               _out("percentOfConsumption", "number")]},
    {"key": "metabolism", "label": "Metabolism", "subdomain": "metabolism", "rehearses": False,
     "ports": [_in("intakeKcal", "number", required=True),
               _in("populationCount", "number", required=True),
               _out("balanceKcal", "number")]},
    {"key": "model-bridge", "label": "Model Bridge", "subdomain": "model-bridge", "rehearses": False,
     "ports": [_in("query", "string", required=True), _out("result", "any")]},

    {"key": "score", "label": "Scorer", "subdomain": "score",
     "ports": [_in("item", "string", required=True, collection=True),
               _in("weight", "number"), _out("score", "string")]},
    {"key": "enrich", "label": "Batch Enrich", "subdomain": "enrich",
     "ports": [_in("record", "any", required=True, collection=True), _out("enriched", "any")]},

    {"key": "publish", "label": "Publish", "subdomain": "publish",
     "ports": [_in("payload", "any", required=True), _out("published", "any")]},

    # Its `strategy` port offers the Things a node may choose between.
    {"key": "decide", "label": "Decide", "subdomain": "decide",
     "ports": [_in("in", "any", required=True), _in("strategy", "any"), _out("out", "any")],
     "offers": {"strategy": ["Nearest first", "Cheapest first", "Soonest first"]}},
]


# The systems outside the platform it hears from and tells, and the kinds of message that cross that
# boundary. A kind a system sends arrives at an HTTP connection — one of SERVICES, at its subdomain —
# and is what a pipeline drawn for it starts from; a kind a system is told is what a pipeline may end at.
# Both stand on the Pipeline page's rails: the senders on the left among the catalysts, the told on the
# right among the outputs.
#
# message kind = (key, label, the service key it arrives at or None)
MESSAGE_KINDS = [
    ("reading-batch", "reading batch", "enrich"),
    ("daily-report", "daily report", None),
]

EXTERNAL_SYSTEMS = [
    {"key": "sensor-gateway", "label": "Sensor gateway", "sends": ["reading-batch"], "told": []},
    {"key": "reporting-office", "label": "Reporting office", "sends": [], "told": ["daily-report"], "toldThrough": "publish"},
]

# A cadence starts the pipeline drawn from it every intervalMinutes of model time.
CADENCES = [
    {"key": "every-hour", "label": "Every hour", "intervalMinutes": 60},
]


# A pipeline node is either a service node ("service": <catalog key>) or a boundary node
# ("input"/"output": [port specs]). A boundary node may say what it "standsFor": ("messageKind", key) at
# the start for the kind of message the run comes from, ("cadence", key) at the start for the cadence that
# starts it, or ("pipeline", name) for a pipeline a run is started by. A node the orchestrator runs itself has a
# "kind": "tell" stands for ("externalSystem", key) and sends what reaches it there, "followOn" stands for
# ("pipeline", name) and starts it; each takes in and passes on the ports in "passesOn". "stop" stands for
# nothing and holds no ports: it stops the runs about the Things reaching it, through its kind's ports. Node "at" is the canvas grid cell (column, row) — the generator turns it
# into x/y. "params" binds an input port to a run-parameter key (Params bar on the Pipeline page); "onItemError"
# = "continue" collects partial fan-out results instead of failing the run. A service node may hold
# "outPorts" of its own, and may say what it "chooses": (port, the offered Thing's name) among what its service's
# port offers. A service node may hold "choices" of where its run goes next: each a name, an optional JSONata rule
# in "when", and what the rule "comparesWith" as (port, the offered Thing's name). A wire is taken on "success"
# unless its "takenOn" names "fail" or choices its node holds.
#
# Boundary port spec = (portName, type[, required]); a node-held out port spec = (portName, type).
def col(c, r=0):
    return {"col": c, "row": r}


PIPELINES = [
    # 1. The canonical linear demo, plus a seeded completed run so the History panel and node status rings
    #    light up with no live Phloem.
    {
        "name": "Hello Echo",
        "nodes": [
            {"key": "gen", "service": "generate", "at": col(0)},
            {"key": "echo", "service": "echo", "at": col(1)},
            {"key": "out", "output": [("result", "any")], "at": col(2)},
        ],
        "wires": [
            {"from": "gen", "fromPort": "echo", "to": "echo", "toPort": "message"},
            {"from": "echo", "fromPort": "echo", "to": "out", "toPort": "result"},
        ],
        "runs": [
            {"status": "succeeded", "startedUtc": "2026-07-20T09:15:00Z",
             "nodes": [{"node": "gen", "status": "succeeded"}, {"node": "echo", "status": "succeeded"}]},
            {"status": "failed", "startedUtc": "2026-07-20T09:02:00Z",
             "nodes": [{"node": "gen", "status": "succeeded"}, {"node": "echo", "status": "failed"}]},
        ],
    },

    # 2. Boundary I/O: the Input node's `seed` output is filled from the run param `seed`; the value wired into
    #    the Output node becomes the run result.
    {
        "name": "Boundary I/O Echo",
        "nodes": [
            {"key": "in", "input": [("seed", "string")], "at": col(0)},
            {"key": "echo", "service": "echo", "at": col(1)},
            {"key": "out", "output": [("result", "string", True)], "at": col(2)},
        ],
        "wires": [
            {"from": "in", "fromPort": "seed", "to": "echo", "toPort": "message"},
            {"from": "echo", "fromPort": "echo", "to": "out", "toPort": "result"},
        ],
    },

    # 3. A multi-stage text transform, driven from a run parameter.
    {
        "name": "Text Studio",
        "nodes": [
            {"key": "in", "input": [("text", "string")], "at": col(0)},
            {"key": "upper", "service": "uppercase", "at": col(1)},
            {"key": "rev", "service": "reverse", "at": col(2)},
            {"key": "out", "output": [("text", "string", True)], "at": col(3)},
        ],
        "wires": [
            {"from": "in", "fromPort": "text", "to": "upper", "toPort": "text"},
            {"from": "upper", "fromPort": "text", "to": "rev", "toPort": "text"},
            {"from": "rev", "fromPort": "text", "to": "out", "toPort": "text"},
        ],
    },

    # 4. Two sources land at different to-paths of one input, so JSON Merge deep-merges them.
    {
        "name": "Field Merge",
        "nodes": [
            {"key": "a", "service": "generate", "at": col(0, 0)},
            {"key": "b", "service": "random", "at": col(0, 1)},
            {"key": "merge", "service": "merge", "at": col(1)},
            {"key": "out", "output": [("result", "any", True)], "at": col(2)},
        ],
        "wires": [
            {"from": "a", "fromPort": "echo", "to": "merge", "toPort": "in", "toPath": "greeting"},
            {"from": "b", "fromPort": "value", "to": "merge", "toPort": "in", "toPath": "roll"},
            {"from": "merge", "fromPort": "out", "to": "out", "toPort": "result"},
        ],
    },

    # 5. A JSONata list transform reshapes the upstream output on the wire before it reaches the input.
    {
        "name": "Wire Transform",
        "nodes": [
            {"key": "gen", "service": "generate", "at": col(0)},
            {"key": "echo", "service": "echo", "at": col(1)},
            {"key": "out", "output": [("result", "any")], "at": col(2)},
        ],
        "wires": [
            {"from": "gen", "fromPort": "echo", "to": "echo", "toPort": "message",
             "listTransform": '{"message": "shout: " & $}'},
            {"from": "echo", "fromPort": "echo", "to": "out", "toPort": "result"},
        ],
    },

    # 6. A wider diamond: one source feeds two transforms that merge, then a report, so one pipeline tries
    #    the canvas layout and a merge of several inputs.
    {
        "name": "Diamond Fan",
        "nodes": [
            {"key": "gen", "service": "generate", "at": col(0, 1)},
            {"key": "upper", "service": "uppercase", "at": col(1, 0)},
            {"key": "rev", "service": "reverse", "at": col(1, 2)},
            {"key": "merge", "service": "merge", "at": col(2, 1)},
            {"key": "report", "service": "format-report", "at": col(3, 1)},
            {"key": "out", "output": [("report", "string", True)], "at": col(4, 1)},
        ],
        "wires": [
            {"from": "gen", "fromPort": "echo", "to": "upper", "toPort": "text"},
            {"from": "gen", "fromPort": "echo", "to": "rev", "toPort": "text"},
            {"from": "upper", "fromPort": "text", "to": "merge", "toPort": "in", "toPath": "upper"},
            {"from": "rev", "fromPort": "text", "to": "merge", "toPort": "in", "toPath": "lower"},
            {"from": "merge", "fromPort": "out", "to": "report", "toPort": "data"},
            {"from": "report", "fromPort": "text", "to": "out", "toPort": "report"},
        ],
    },

    # 7. Fan-out: the Scorer's `item` input is a collection, so a list run param spreads into one run item each;
    #    onItemError=continue collects partial results. A seeded run shows fan-out progress in the panel.
    {
        "name": "Fan-out Scoring",
        "nodes": [
            {"key": "score", "service": "score", "at": col(0),
             "params": {"item": "items", "weight": "weight"}, "onItemError": "continue"},
            {"key": "out", "output": [("scores", "any", True)], "at": col(1)},
        ],
        "wires": [{"from": "score", "fromPort": "score", "to": "out", "toPort": "scores"}],
        "runs": [
            {"status": "partial", "startedUtc": "2026-07-21T14:30:00Z",
             "nodes": [{"node": "score", "status": "partial", "fanout": {"done": 4, "total": 5}},
                       {"node": "out", "status": "succeeded"}]},
        ],
    },

    # 8. Water self-sufficiency: all three inputs param-bound, so a run supplies them.
    {
        "name": "Water Self-Sufficiency",
        "nodes": [
            {"key": "water", "service": "water-reserve", "at": col(0),
             "params": {"population": "population",
                        "domesticWaterLitresPerResidentPerDay": "domesticWaterLitresPerResidentPerDay",
                        "storageCapacityM3": "storageCapacityM3"}},
            {"key": "out", "output": [("daysOfSupply", "number", True)], "at": col(1)},
        ],
        "wires": [{"from": "water", "fromPort": "daysOfSupply", "to": "out", "toPort": "daysOfSupply"}],
    },

    # 9. Energy self-sufficiency: every input param-bound.
    {
        "name": "Energy Self-Sufficiency",
        "nodes": [
            {"key": "energy", "service": "energy-balance", "at": col(0),
             "params": {"solarPvAreaM2": "solarPvAreaM2",
                        "solarResourceKwhPerM2PerYear": "solarResourceKwhPerM2PerYear",
                        "moduleEfficiency": "moduleEfficiency",
                        "performanceRatio": "performanceRatio",
                        "solarSoilingLoss": "solarSoilingLoss",
                        "otherGenerationMwhPerYear": "otherGenerationMwhPerYear",
                        "annualConsumptionMwhPerYear": "annualConsumptionMwhPerYear"}},
            {"key": "out", "output": [("percentOfConsumption", "number", True)], "at": col(1)},
        ],
        "wires": [{"from": "energy", "fromPort": "percentOfConsumption", "to": "out", "toPort": "percentOfConsumption"}],
    },

    # 10. Capstone: a source supplies one wired input, two others are param-bound, two analyses run in parallel,
    #     merge into a report, and end at a sink: sources, wires, parameters, a merge and a sink in one pipeline.
    {
        "name": "Site Analysis (Combined)",
        "nodes": [
            {"key": "site", "service": "site-params", "at": col(0, 1)},
            {"key": "water", "service": "water-reserve", "at": col(1, 0),
             "params": {"domesticWaterLitresPerResidentPerDay": "domesticWaterLitresPerResidentPerDay",
                        "storageCapacityM3": "storageCapacityM3"}},
            {"key": "energy", "service": "energy-balance", "at": col(1, 2),
             "params": {"solarPvAreaM2": "solarPvAreaM2",
                        "solarResourceKwhPerM2PerYear": "solarResourceKwhPerM2PerYear",
                        "moduleEfficiency": "moduleEfficiency",
                        "performanceRatio": "performanceRatio",
                        "solarSoilingLoss": "solarSoilingLoss",
                        "otherGenerationMwhPerYear": "otherGenerationMwhPerYear",
                        "annualConsumptionMwhPerYear": "annualConsumptionMwhPerYear"}},
            {"key": "merge", "service": "merge", "at": col(2, 1)},
            {"key": "report", "service": "format-report", "at": col(3, 1)},
            {"key": "publish", "service": "publish", "at": col(4, 1)},
            {"key": "out", "output": [("published", "any")], "at": col(5, 1)},
        ],
        "wires": [
            {"from": "site", "fromPort": "population", "to": "water", "toPort": "population"},
            {"from": "water", "fromPort": "daysOfSupply", "to": "merge", "toPort": "in", "toPath": "water.daysOfSupply"},
            {"from": "energy", "fromPort": "percentOfConsumption", "to": "merge", "toPort": "in", "toPath": "energy.percentOfConsumption"},
            {"from": "merge", "fromPort": "out", "to": "report", "toPort": "data"},
            {"from": "report", "fromPort": "text", "to": "publish", "toPort": "payload"},
            {"from": "publish", "fromPort": "published", "to": "out", "toPort": "published"},
        ],
    },

    # 11. A numeric chain mixing wired and param-bound inputs on the same node.
    {
        "name": "Number Cruncher",
        "nodes": [
            {"key": "rand", "service": "random", "at": col(0)},
            {"key": "mul", "service": "multiply", "at": col(1), "params": {"factor": "factor"}},
            {"key": "sum", "service": "sum", "at": col(2), "params": {"b": "offset"}},
            {"key": "out", "output": [("total", "number", True)], "at": col(3)},
        ],
        "wires": [
            {"from": "rand", "fromPort": "value", "to": "mul", "toPort": "value"},
            {"from": "mul", "fromPort": "result", "to": "sum", "toPort": "a"},
            {"from": "sum", "fromPort": "total", "to": "out", "toPort": "total"},
        ],
    },

    # 12. Fan-out into a sink: a list of records is enriched one item at a time, then published.
    {
        "name": "Enrichment Batch",
        "nodes": [
            {"key": "in", "input": [("records", "any")], "at": col(0)},
            {"key": "enrich", "service": "enrich", "at": col(1), "onItemError": "continue"},
            {"key": "publish", "service": "publish", "at": col(2)},
            {"key": "out", "output": [("published", "any")], "at": col(3)},
        ],
        "wires": [
            {"from": "in", "fromPort": "records", "to": "enrich", "toPort": "record"},
            {"from": "enrich", "fromPort": "enriched", "to": "publish", "toPort": "payload"},
            {"from": "publish", "fromPort": "published", "to": "out", "toPort": "published"},
        ],
    },

    # 13. A run that comes from outside: the start node stands for the kind of message the sensor gateway
    #     sends, and the end node is the answer to whoever posted it.
    {
        "name": "Readings Arrive",
        "nodes": [
            {"key": "in", "input": [("payload", "any")], "at": col(0), "label": "A reading batch arrives",
             "standsFor": ("messageKind", "reading-batch")},
            {"key": "enrich", "service": "enrich", "at": col(1), "onItemError": "continue"},
            {"key": "out", "output": [("enriched", "any", True)], "at": col(2), "label": "The answer"},
        ],
        "wires": [
            {"from": "in", "fromPort": "payload", "to": "enrich", "toPort": "record"},
            {"from": "enrich", "fromPort": "enriched", "to": "out", "toPort": "enriched"},
        ],
    },

    # 14. A run that tells a system outside: the tell node stands for the system told the report, and passes the
    #     report on to the Output node.
    {
        "name": "Daily Report",
        "nodes": [
            {"key": "site", "service": "site-params", "at": col(0)},
            {"key": "report", "service": "format-report", "at": col(1)},
            {"key": "tell", "kind": "tell", "passesOn": [("payload", "any")], "at": col(2), "label": "The office is told",
             "standsFor": ("externalSystem", "reporting-office")},
            {"key": "out", "output": [("payload", "any", True)], "at": col(3), "label": "Reported"},
        ],
        "wires": [
            {"from": "site", "fromPort": "population", "to": "report", "toPort": "data"},
            {"from": "report", "fromPort": "text", "to": "tell", "toPort": "payload"},
            {"from": "tell", "fromPort": "payload", "to": "out", "toPort": "payload"},
        ],
    },

    # 15. A drawing that branches: the decision node takes `accept` when the strategy it was given is nearest or
    #     cheapest first, and `refuse` otherwise, so only the wire taken on that choice runs and the end is reached
    #     once; its `strategy` input is filled with the Thing chosen on the node unless a wire or a parameter fills it.
    {
        "name": "Branching Decision",
        "nodes": [
            {"key": "in", "input": [("subject", "any")], "at": col(0, 1)},
            {"key": "decide", "service": "decide", "at": col(1, 1),
             "chooses": ("strategy", "Cheapest first"),
             "choices": [
                 {"name": "accept", "when": "inputs.strategy.id in $things.id",
                  "comparesWith": [("strategy", "Nearest first"), ("strategy", "Cheapest first")]},
                 {"name": "refuse"},
             ]},
            {"key": "accepted", "service": "echo", "label": "Accepted", "at": col(2, 0)},
            {"key": "refused", "service": "echo", "label": "Refused", "at": col(2, 2)},
            {"key": "out", "output": [("result", "any", True)], "at": col(3, 1)},
        ],
        "wires": [
            {"from": "in", "fromPort": "subject", "to": "decide", "toPort": "in"},
            {"from": "decide", "fromPort": "out", "to": "accepted", "toPort": "message", "takenOn": ["accept"]},
            {"from": "decide", "fromPort": "out", "to": "refused", "toPort": "message", "takenOn": ["refuse"]},
            {"from": "accepted", "fromPort": "echo", "to": "out", "toPort": "result"},
            {"from": "refused", "fromPort": "echo", "to": "out", "toPort": "result"},
        ],
    },

    # 16. A run the clock starts: the start node stands for the hourly cadence, and its `due` port carries the
    #     instant the run was due.
    {
        "name": "Hourly Tally",
        "nodes": [
            {"key": "in", "input": [("due", "string")], "at": col(0), "label": "The hour strikes",
             "standsFor": ("cadence", "every-hour")},
            {"key": "echo", "service": "echo", "at": col(1)},
            {"key": "out", "output": [("tally", "string", True)], "at": col(2)},
        ],
        "wires": [
            {"from": "in", "fromPort": "due", "to": "echo", "toPort": "message"},
            {"from": "echo", "fromPort": "echo", "to": "out", "toPort": "tally"},
        ],
    },

    # 17. A run that starts another: the follow-on node stands for Boundary I/O Echo, so what reaches its `seed`
    #     port becomes that run's `seed` parameter, and it passes the seed on to the Output node.
    {
        "name": "Echo and Follow On",
        "nodes": [
            {"key": "in", "input": [("seed", "string")], "at": col(0)},
            {"key": "echo", "service": "echo", "at": col(1)},
            {"key": "follow", "kind": "followOn", "passesOn": [("seed", "string")], "at": col(2),
             "label": "Boundary I/O Echo follows", "standsFor": ("pipeline", "Boundary I/O Echo")},
            {"key": "out", "output": [("result", "string", True)], "at": col(3)},
        ],
        "wires": [
            {"from": "in", "fromPort": "seed", "to": "echo", "toPort": "message"},
            {"from": "echo", "fromPort": "echo", "to": "follow", "toPort": "seed"},
            {"from": "follow", "fromPort": "seed", "to": "out", "toPort": "result"},
        ],
    },

    # 18. A run that stops others: the stop node writes a stop request for each Thing given in the `things`
    #     parameter, carrying the `reason` parameter, so the runs about those Things stop. Its ports are its kind's.
    {
        "name": "Stop the Runs About Them",
        "nodes": [
            {"key": "in", "input": [("things", "any"), ("reason", "string")], "at": col(0)},
            {"key": "stop", "kind": "stop", "at": col(1), "label": "Stop their runs"},
            {"key": "out", "output": [("requested", "number", True)], "at": col(2)},
        ],
        "wires": [
            {"from": "in", "fromPort": "things", "to": "stop", "toPort": "things"},
            {"from": "in", "fromPort": "reason", "to": "stop", "toPort": "reason"},
            {"from": "stop", "fromPort": "requested", "to": "out", "toPort": "requested"},
        ],
    },

    # 19. An item transform: each record the first enrichment answers is reshaped on the wire and goes on to the
    #     second enrichment by itself, without waiting for slower records.
    {
        "name": "Each Item Reshaped",
        "nodes": [
            {"key": "in", "input": [("records", "any")], "at": col(0)},
            {"key": "first", "service": "enrich", "at": col(1), "onItemError": "continue", "label": "Enrich first"},
            {"key": "again", "service": "enrich", "at": col(2), "onItemError": "continue", "label": "Enrich again"},
            {"key": "out", "output": [("enriched", "any")], "at": col(3)},
        ],
        "wires": [
            {"from": "in", "fromPort": "records", "to": "first", "toPort": "record"},
            {"from": "first", "fromPort": "enriched", "to": "again", "toPort": "record",
             "itemTransform": '{"record": $, "reshaped": true}'},
            {"from": "again", "fromPort": "enriched", "to": "out", "toPort": "enriched"},
        ],
    },
]
