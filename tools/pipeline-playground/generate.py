#!/usr/bin/env python3
"""Generate example pipelines and services for the Trellis Pipeline page and add them to any model.

The content lives in `catalog.py`; this file turns it into Things and relationships in the seed JSON
shape (as in vos.Infrastructure.Tests/Fixtures/pipeline-demo.seed.json) and either writes a standalone
seed fragment or merges it into an existing seed in place.

    # standalone fragment (load on its own, or inspect the shape)
    python3 generate.py --out PipelinePlayground.seed.json

    # add the playground to any model seed (running it again changes nothing; keeps a .bak)
    python3 generate.py --into ../../path/to/Some.seed.json

    # ...with per-model ids, so the same pipelines in two seeds can load into one broker
    python3 generate.py --into ../../path/to/Some.seed.json --namespace SomeModel

    # take it back out again
    python3 generate.py --into ../../path/to/Some.seed.json --remove

Every id is a version 5 identifier derived from a stable key, so running it again replaces the same
Things rather than adding copies. When merging, the target's own vocabulary is reused rather than
doubled: the built-in `is`/`binds` predicates are matched by name, and each archetype or predicate
playing a role by what the target's role Thing binds — so a model that renamed one keeps its own.
"""

import argparse
import copy
import json
import shutil
import sys
import uuid
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parent))
from catalog import SERVICES, PIPELINES, MESSAGE_KINDS, EXTERNAL_SYSTEMS, CADENCES, _words

# Shared with tools/simulator, so both derive the same ids. With no --namespace this root is used
# directly, keeping the standalone fragment's ids stable. --namespace NAME derives a per-model root
# (uuid5 of NAME under this root), so the same pipelines merged into two model seeds get different ids
# and can load into one broker together.
_ROOT_NAMESPACE = uuid.UUID("6f9b1e2c-4a7d-5b8e-9c0f-1d2e3a4b5c6d")
_id_namespace = _ROOT_NAMESPACE
_TAG = "pipeline-playground"

# The Trellis editor and the Phloem orchestrator find each role Thing by this identifier and follow what it
# binds; nothing reads the archetype and predicate names below, so a model may rename any of them.
ROLE_NAMESPACE = uuid.UUID("c33fcf16-6706-4f93-bfa5-8997bfaaf4bd")


def role_id(word):
    return str(uuid.uuid5(ROLE_NAMESPACE, word))


# Every role Thing `is` this archetype, so a lookup by name passes over a role named like the Thing it binds.
ROLE_ARCHETYPE = role_id("role")


def site_template_id(name):
    """The identifier the VillageOS site template derives for a Thing it declares."""
    return str(uuid.uuid5(uuid.NAMESPACE_URL, f"villageos:site-analysis:{name}"))


# The template declared ConnectionTrigger before it derived identifiers from names.
SITE_TEMPLATE_ID = {
    "ConnectionTrigger": "e4707266-8ff4-5a62-b377-28d10e6ce7e4",
    "Result": site_template_id("Result"),
    "RoleBindsOne": site_template_id("RoleBindsOne"),
}


def role_name(word):
    return word[0].upper() + word[1:]


ARCHETYPE_ROLE = {
    "Pipeline": "pipeline",
    "PipelineNode": "pipelineNode",
    "PipelineInput": "pipelineInput",
    "PipelineOutput": "pipelineOutput",
    "PipelineTell": "pipelineTell",
    "PipelineFollowOn": "pipelineFollowOn",
    "PipelineStop": "pipelineStop",
    "Port": "port",
    "Service": "service",
    "Connection": "connection",
    "PipelineWire": "pipelineWire",
    "PipelineRun": "pipelineRun",
    "NodeRun": "nodeRun",
    "ExternalSystem": "externalSystem",
    "MessageKind": "messageKind",
    "SentMessage": "sentMessage",
    "StopRequest": "stopRequest",
    "Cadence": "cadence",
    "DecisionPath": "decisionPath",
    "RelationshipRule": "relationshipRule",
    "LaunchSettings": "launchSettings",
    "ProtectedCategory": "protectedCategory",
}

PREDICATE_ROLE = {
    "holdsBox": "holdsBox",
    "holdsPort": "holdsPort",
    "callsThrough": "callsThrough",
    "reachesService": "runsOn",
    "holdsWire": "holdsWire",
    "holdsPath": "holdsPath",
    "holdsRun": "holdsRun",
    "holdsNodeRun": "holdsNodeRun",
    "holdsAttempt": "holdsAttempt",
    "holdsMessage": "holdsMessage",
    "runOf": "runOf",
    "nodeRunOf": "nodeRunOf",
    "triggeredBy": "trigger",
    "sends": "sends",
    "told": "told",
    "toldThrough": "toldThrough",
    "arrivesAt": "arrivesAt",
    "standsFor": "standsFor",
    "about": "runSubject",
    "offers": "choice",
    "produced": "producedThing",
    "carries": "wirePredicate",
    "inputConnector": "inputConnector",
    "outputConnector": "outputConnector",
    "takenOn": "takenOn",
    "comparesWith": "comparesWith",
    "requestedBy": "requestedBy",
    "stoppedBy": "stoppedBy",
    "startedBy": "startingRun",
    "repeats": "repeatedRun",
    "notifies": "notifiedConnection",
    "runsAs": "runMode",
    "launchedWith": "serviceLaunchSettings",
    "requires": "requires",
    "along": "along",
    "arrivingAlong": "arrivingAlong",
    "reaching": "reaching",
}

# The two results a wire is taken on, and the error port every service node has without declaring it.
RESULT_ROLE = {"success": "success", "fail": "fail"}
ERROR_PORT_ROLE = "errorPort"
STOPPING_CONNECTION_ROLE = "runStopping"
ORCHESTRATOR_ROLE = "orchestrator"
DAEMON_RUN_MODE_ROLE = "daemonRunMode"

# Kept equal to what tools/seed-migrate/pipeline-enable.js writes in the broker's repository; the program path
# assumes this checkout sits beside the broker's.
ORCHESTRATOR_PROGRAM = "../../VillageOS-API/vos.Service.Phloem/bin/Debug/net10.0/vos.Service.Phloem.dll"
ORCHESTRATOR_SUBDOMAIN = "phloem"
ORCHESTRATOR_PORT = 7410
ORCHESTRATOR_LABEL = _words("Orchestrator", "Orchestrator", "Orquestador", "Orchestrateur", "Orchestratore",
                            "Orchestrator", "المنسّق")

# The three roots every archetype sits under: what a model sets up, what then happens there, and what a
# relationship runs along.
ROOT_ROLE = {
    "Configuration": "configuration",
    "Operation": "operation",
    "Predicate": "predicate",
}

# The platform recognises a trigger as the Thing the role for that word binds, never by the trigger's name.
TRIGGER_ROLE = {
    "http": "httpTrigger",
    "graph": "graphTrigger",
}


def set_namespace(name):
    """Rebind the id namespace to a per-model root so merged pipeline ids differ per seed. An empty or
    absent name restores the shared root that the standalone fragment uses."""
    global _id_namespace
    _id_namespace = uuid.uuid5(_ROOT_NAMESPACE, name) if name else _ROOT_NAMESPACE

# Turn a node's grid cell into the pixel x and y the Pipeline page reads back and saves.
_COL_WIDTH = 260
_ROW_HEIGHT = 150
_ORIGIN = 60


def stable_id(*parts):
    return str(uuid.uuid5(_id_namespace, "/".join(str(p) for p in parts)))


def canvas_position(col, row=0):
    return {"x": typed(float(_ORIGIN + col * _COL_WIDTH), "vos.Double"),
            "y": typed(float(_ORIGIN + row * _ROW_HEIGHT), "vos.Double")}


def typed(value, type_info):
    return {"typeInfo": type_info, "value": value}


def wording(words):
    return typed(json.dumps(words, ensure_ascii=False), "vos.String")


class Kit:
    """Gathers the playground's Things and relationships, keyed by derived id so building again gives the
    same set. `shared` holds the generic vocabulary (is, binds, the predicates and archetypes that play a role),
    which is matched against a target model's own when merging rather than copied."""

    def __init__(self):
        self.things = {}          # id -> Thing dict
        self.rels = {}            # key that tells duplicates apart -> Relationship dict
        self.shared = set()       # ids of the vocabulary reconciled against a target model
        self.role_of = {}         # id of a Thing playing a role -> the role's id (how a target's copy is found)
        self.role_things = set()  # ids of the role Things, which a target holds under the same ids or not at all
        self.predicates = set()   # ids of every predicate declared, whether or not a relationship runs along it
        self.held_by = {}         # id of a Thing a merge leaves out where the target keeps its own holder -> the holder
        self.instance_of_shared = {}  # id of a Thing that is a shared kind -> that kind
        self.site_template_things = set()  # ids a target holds under the site template's identifier or not at all
        self._name = {}           # id -> Name (for readable relationship labels)

    def thing(self, tid, name, properties=None, shared=False, archetype=False):
        if tid not in self.things:
            self.things[tid] = {"Id": tid, "Name": name, "Properties": properties or {}}
            if archetype:
                self.things[tid]["IsArchetype"] = True
            self._name[tid] = name
            if shared:
                self.shared.add(tid)
        return tid

    def rel(self, subject, predicate, target):
        key = (subject, predicate, target)
        if key not in self.rels:
            name = f"{self._name.get(subject, '?')} {self._name.get(predicate, '?')} {self._name.get(target, '?')}"
            self.rels[key] = {
                "Id": stable_id(_TAG, "rel", *(str(k) for k in key)),
                "Name": name,
                "Subject": subject, "Predicate": predicate, "Target": target,
                "Properties": {},
            }
        return self.rels[key]

    def bind(self, word, tid):
        """The role Thing for `word`, binding the Thing that plays it."""
        binds = self.thing(stable_id(_TAG, "predicate", "binds"), "binds", shared=True)
        role = role_id(word)
        self.thing(role, role_name(word))
        self.role_things.add(role)
        self.rel(role, binds, tid)
        self.role_of[tid] = role
        return tid

    def site_template_thing(self, name, properties=None, archetype=False):
        """A Thing the site template declares and no role binds, under the template's identifier."""
        tid = self.thing(SITE_TEMPLATE_ID[name], name, properties, shared=True, archetype=archetype)
        self.site_template_things.add(tid)
        return tid

    def predicate(self, name):
        """A predicate found on merge by the role it plays, or by name: the built-in `is`, or one a target
        already holds under the name, which then plays the role as it reconciles."""
        tid = self.thing(stable_id(_TAG, "predicate", name), name, shared=True)
        self.predicates.add(tid)
        return self.bind(PREDICATE_ROLE[name], tid) if name in PREDICATE_ROLE else tid

    def archetype(self, role, name=None):
        """An archetype that says what it is through the role Thing that binds it. The name is this
        generator's own choice and defaults to the role; nothing reads it."""
        name = name or role
        tid = self.thing(stable_id(_TAG, "archetype", name), name, shared=True, archetype=True)
        return self.bind(ARCHETYPE_ROLE[role], tid)


def port_of(port_ids, node_id, also_held_by, name, direction):
    """A port the node holds itself wins over its service's or its kind's, as the orchestrator lists a node's own
    ports first."""
    return port_ids.get((node_id, name, direction)) or port_ids[(also_held_by, name, direction)]


def declare_dag_vocabulary(k):
    """What the orchestrator resolves a drawing from and records a run along, every role it requires bound: the
    predicates, the archetypes, the two results a wire is taken on, the error port and the trigger a service's
    connection is reached over; and the kind of launch settings the broker starts a service with. Shared, so a
    merge reuses what a target already holds."""
    v = SimpleNamespace()
    v.is_ = k.predicate("is")
    v.holds_box = k.predicate("holdsBox")
    v.holds_port = k.predicate("holdsPort")
    v.calls_through = k.predicate("callsThrough")
    v.reaches_service = k.predicate("reachesService")
    v.holds_wire = k.predicate("holdsWire")
    v.holds_path = k.predicate("holdsPath")
    v.holds_node_run = k.predicate("holdsNodeRun")
    v.run_of = k.predicate("runOf")
    v.node_run_of = k.predicate("nodeRunOf")
    k.predicate("holdsRun")
    k.predicate("holdsAttempt")
    k.predicate("holdsMessage")
    v.carries = k.predicate("carries")
    v.triggered_by = k.predicate("triggeredBy")
    v.input_connector = k.predicate("inputConnector")
    v.output_connector = k.predicate("outputConnector")
    v.taken_on = k.predicate("takenOn")
    v.compares_with = k.predicate("comparesWith")
    k.predicate("launchedWith")

    v.Pipeline = k.archetype("Pipeline")
    v.PipelineNode = k.archetype("PipelineNode")
    v.PipelineInput = k.archetype("PipelineInput")
    v.PipelineOutput = k.archetype("PipelineOutput")
    v.Port = k.archetype("Port")
    v.Service = k.archetype("Service")
    v.Connection = k.archetype("Connection", "PlatformServiceConnection")
    v.PipelineWire = k.archetype("PipelineWire")
    v.DecisionPath = k.archetype("DecisionPath")
    v.ProtectedCategory = k.archetype("ProtectedCategory")
    k.rel(k.archetype("LaunchSettings"), v.is_, v.ProtectedCategory)

    # Every service's connection is an HTTP connection at its subdomain, which is what makes it a catalyst
    # the Pipelines page lists. The trigger is a Thing the connection relates to, as the platform reads it.
    v.ConnectionTrigger = k.site_template_thing("ConnectionTrigger", archetype=True)
    v.http = k.thing(stable_id(_TAG, "trigger", "http"), "http", shared=True)
    k.bind(TRIGGER_ROLE["http"], v.http)
    k.rel(v.http, v.is_, v.ConnectionTrigger)
    k.rel(v.PipelineInput, v.is_, v.PipelineNode)  # boundary nodes are pipeline nodes too
    k.rel(v.PipelineOutput, v.is_, v.PipelineNode)

    v.Result = k.site_template_thing("Result", archetype=True)
    v.results = {word: k.bind(role, k.thing(stable_id(_TAG, "result", word), word, shared=True))
                 for word, role in RESULT_ROLE.items()}
    for result in v.results.values():
        k.rel(result, v.is_, v.Result)
    v.error_port = k.thing(stable_id(_TAG, "port", "error"), "error", {
        "portName": typed("error", "vos.String"),
        "direction": typed("out", "vos.String"),
        "type": typed("string", "vos.String"),
    }, shared=True)
    k.rel(v.error_port, v.is_, v.Port)
    k.bind(ERROR_PORT_ROLE, v.error_port)
    return v


def declare_port(k, v, port_ids, owner_id, owner_key, name, direction, type, required, collection, each_item_once=False, tag=_TAG):
    pid = stable_id(tag, "port", owner_key, name, direction)
    port_ids[(owner_id, name, direction)] = pid
    props = {
        "portName": typed(name, "vos.String"),
        "direction": typed(direction, "vos.String"),
        "type": typed(type, "vos.String"),
        "required": typed(required, "vos.Boolean"),
    }
    if collection:
        props["collection"] = typed(True, "vos.Boolean")
    if each_item_once:
        props["eachItemOnce"] = typed(True, "vos.Boolean")
    k.thing(pid, f"{owner_key}.{direction}.{name}", props)
    k.rel(pid, v.is_, v.Port)
    k.rel(owner_id, v.holds_port, pid)
    return pid


def state_launch_settings(k, service, key, program, tag=_TAG):
    """The launch settings the broker starts `service` with, naming its program. They are left out of a merge
    where the target keeps its own service, because a service is started with one set of them."""
    stated = {"ExecutablePath": typed(program, "vos.String")} if program is not None else {}
    settings = k.thing(stable_id(tag, "launchSettings", key), f"{k.things[service]['Name']} launch settings", stated)
    k.held_by[settings] = service
    k.rel(settings, k.predicate("is"), k.archetype("LaunchSettings"))
    k.rel(service, k.predicate("launchedWith"), settings)
    return settings


def graph_connection_notified_by(k, v, predicate, graph, service, connection_id):
    """The connection a relationship along `predicate` calls, which the predicate names along `notifies`."""
    connection = k.thing(connection_id, f"{k.things[predicate]['Name']} connection")
    k.rel(connection, v.is_, v.Connection)
    k.rel(connection, v.triggered_by, graph)
    k.rel(connection, v.reaches_service, service)
    k.rel(predicate, k.predicate("notifies"), connection)
    return connection


def declare_orchestrator(k, v):
    """The orchestrator a seed loaded on its own needs before a run can start: the kind of service the
    orchestrator role binds, with launch settings naming its program; its service, which the broker starts with
    itself on its port as a daemon; and the connection reaching it over HTTP at its subdomain. A target binding
    its own orchestrator keeps it, so this service then stands for the one the target holds, and neither the
    connection nor the launch settings are added. Returns the service and the kind of run mode."""
    runs_as = k.predicate("runsAs")
    run_mode = k.thing(stable_id(_TAG, "archetype", "ServiceRunMode"), "ServiceRunMode", shared=True, archetype=True)
    daemon = k.bind(DAEMON_RUN_MODE_ROLE, k.thing(stable_id(_TAG, "runMode", "daemon"), "daemon", shared=True))
    k.rel(daemon, v.is_, run_mode)
    prototype = k.bind(ORCHESTRATOR_ROLE, k.thing(
        stable_id(_TAG, "archetype", "Phloem prototype"), "Phloem prototype", shared=True, archetype=True))
    k.rel(prototype, v.is_, v.Service)
    state_launch_settings(k, prototype, "orchestrator", ORCHESTRATOR_PROGRAM)
    service = k.thing(stable_id(_TAG, "service", "orchestrator"), "Orchestrator service", {
        "wording": wording(ORCHESTRATOR_LABEL),
        "ServicePort": typed(ORCHESTRATOR_PORT, "vos.LongInteger"),
        "AutoStart": typed(True, "vos.Boolean"),
        "SentItsRelationshipsAtLoad": typed(False, "vos.Boolean"),
    })
    k.rel(service, v.is_, prototype)
    k.rel(service, runs_as, daemon)
    k.instance_of_shared[service] = prototype
    connection = k.thing(stable_id(_TAG, "connection", ORCHESTRATOR_SUBDOMAIN), "Phloem",
                         {"wording": wording(_words(*["Phloem"] * 7)),
                          "Subdomain": typed(ORCHESTRATOR_SUBDOMAIN, "vos.String")})
    k.held_by[connection] = prototype
    k.rel(connection, v.is_, v.Connection)
    k.rel(connection, v.triggered_by, v.http)
    k.rel(connection, v.reaches_service, service)
    return service, run_mode


def require_each_role_to_bind_one(k, v, Role, binds, roots):
    """The relationship rule vocabulary seed validation reads, found on a merge through its roles, and the rule
    RoleBindsOne it judges every role by: one binding of a Thing under a root, because a reader takes the first
    binding it meets. Returns the RelationshipRule archetype."""
    count = {"typeInfo": "vos.LongInteger"}
    k.thing(stable_id(_TAG, "archetype", "RelationshipRule"), "RelationshipRule",
            {"minimum": dict(count), "maximum": dict(count)}, shared=True, archetype=True)
    RelationshipRule = k.archetype("RelationshipRule")
    requires, along, reaching = k.predicate("requires"), k.predicate("along"), k.predicate("reaching")
    k.predicate("arrivingAlong")
    rule = k.site_template_thing("RoleBindsOne",
                                 {"minimum": typed(1, "vos.LongInteger"), "maximum": typed(1, "vos.LongInteger")})
    k.rel(rule, v.is_, RelationshipRule)
    k.rel(Role, requires, rule)
    k.rel(rule, along, binds)
    for root in roots:
        k.rel(rule, reaching, root)
    return RelationshipRule


def place_under_roots(k, v, configured=(), operational=()):
    """The three roots every archetype sits under, and where each Thing declared so far goes: the drawing
    vocabulary and `configured` under Configuration, `operational` under Operation, every predicate under
    Predicate, and every role Thing under Role. A target that already binds the roots is reused through the
    roles, like the rest of the shared vocabulary."""
    Configuration = k.bind(ROOT_ROLE["Configuration"],
                           k.thing(stable_id(_TAG, "archetype", "Configuration"), "Configuration", shared=True, archetype=True))
    Operation = k.bind(ROOT_ROLE["Operation"],
                       k.thing(stable_id(_TAG, "archetype", "Operation"), "Operation", shared=True, archetype=True))
    Predicate = k.bind(ROOT_ROLE["Predicate"],
                       k.thing(stable_id(_TAG, "archetype", "Predicate"), "Predicate", shared=True, archetype=True))
    binds = k.thing(stable_id(_TAG, "predicate", "binds"), "binds", shared=True)
    Role = k.thing(ROLE_ARCHETYPE, "Role", archetype=True)
    RelationshipRule = require_each_role_to_bind_one(k, v, Role, binds, (Configuration, Operation, Predicate))
    for archetype in (v.Pipeline, v.PipelineNode, v.Port, v.Service, v.Connection, v.PipelineWire, v.DecisionPath,
                      v.ProtectedCategory, v.ConnectionTrigger, v.Result, RelationshipRule, *configured):
        k.rel(archetype, v.is_, Configuration)
    for archetype in operational:
        k.rel(archetype, v.is_, Operation)
    for predicate in (binds, *sorted(k.predicates)):
        k.rel(predicate, v.is_, Predicate)
    k.rel(Role, v.is_, Configuration)
    for role in sorted(k.role_things):
        k.rel(role, v.is_, Role)


def build():
    k = Kit()
    v = declare_dag_vocabulary(k)
    is_, carries, triggered_by = v.is_, v.carries, v.triggered_by
    input_connector, output_connector, taken_on, compares_with = v.input_connector, v.output_connector, v.taken_on, v.compares_with
    Pipeline, PipelineNode, PipelineInput, PipelineOutput = v.Pipeline, v.PipelineNode, v.PipelineInput, v.PipelineOutput
    Service, Connection, PipelineWire, DecisionPath = v.Service, v.Connection, v.PipelineWire, v.DecisionPath
    http, results, error_port = v.http, v.results, v.error_port

    sends = k.predicate("sends")
    told = k.predicate("told")
    told_through = k.predicate("toldThrough")
    arrives_at = k.predicate("arrivesAt")
    stands_for = k.predicate("standsFor")
    offers = k.predicate("offers")
    # Declared for the orchestrator, which relates a run to its subject, a node run to each Thing the node
    # produced, a stop request to the run that wrote it, a stopped run to the request that stopped it, and a run
    # to the run whose end started it or the run a person started again in its place.
    k.predicate("about")
    k.predicate("produced")
    k.predicate("requestedBy")
    k.predicate("stoppedBy")
    k.predicate("startedBy")
    k.predicate("repeats")

    run_by_the_orchestrator = {"tell": k.archetype("PipelineTell"), "followOn": k.archetype("PipelineFollowOn"),
                               "stop": k.archetype("PipelineStop")}
    PipelineRun = k.archetype("PipelineRun")
    NodeRun = k.archetype("NodeRun")
    ExternalSystem = k.archetype("ExternalSystem")
    MessageKind = k.archetype("MessageKind")
    SentMessage = k.archetype("SentMessage")
    StopRequest = k.archetype("StopRequest")
    k.things[StopRequest]["Properties"]["reason"] = typed("", "vos.String")
    Cadence = k.archetype("Cadence")

    # A connection a predicate names along notifies is called when a relationship is written, not reached at a subdomain.
    graph = k.thing(stable_id(_TAG, "trigger", "graph"), "graph", shared=True)
    k.bind(TRIGGER_ROLE["graph"], graph)
    k.rel(graph, is_, v.ConnectionTrigger)
    for kind in run_by_the_orchestrator.values():
        k.rel(kind, is_, PipelineNode)

    port_ids = {}

    def make_port(owner_id, owner_key, name, direction, type, required, collection):
        return declare_port(k, v, port_ids, owner_id, owner_key, name, direction, type, required, collection)

    stop_kind = run_by_the_orchestrator["stop"]
    for (name, direction, type, required) in (("things", "in", "any", True), ("reason", "in", "string", False),
                                              ("requested", "out", "number", False)):
        k.held_by[make_port(stop_kind, "PipelineStop", name, direction, type, required, False)] = stop_kind

    # A stop request is related along this predicate, and the broker sends it to the orchestrator through the
    # connection the predicate names; that connection has no subdomain, so no HTTP request reaches it.
    stops = k.bind(STOPPING_CONNECTION_ROLE, k.thing(stable_id(_TAG, "connection", "stops"), "stops", shared=True))
    k.predicates.add(stops)
    orchestrator, run_mode = declare_orchestrator(k, v)
    stops_connection = graph_connection_notified_by(k, v, stops, graph, orchestrator, stable_id(_TAG, "connection", "stops connection"))
    k.held_by[stops_connection] = stops

    # Each service → a Service (declaring its ports) wrapped in a PlatformServiceConnection (the palette
    # entry, carrying the Subdomain it is called at).
    connection_by_key = {}
    service_by_key = {}
    offered_by_key = {}
    strategy_kind = k.thing(stable_id(_TAG, "kind", "Strategy"), "Strategy", archetype=True)
    for svc in SERVICES:
        svc_id = k.thing(stable_id(_TAG, "service", svc["key"]), f"{svc['name']} service",
                         {"wording": wording(svc["label"]), "rehearses": typed(svc.get("rehearses", True), "vos.Boolean")})
        service_by_key[svc["key"]] = svc_id
        k.rel(svc_id, is_, Service)
        for (name, direction, type, required, collection) in svc["ports"]:
            make_port(svc_id, svc["key"], name, direction, type, required, collection)
        # What an in port offers is related to the port itself, so every node bound to the service may choose
        # among the same Things.
        for port_name, offered in svc.get("offers", {}).items():
            for choice in offered:
                offered_id = k.thing(stable_id(_TAG, "offered", svc["key"], port_name, choice["name"]), choice["name"],
                                     {"wording": wording(choice["label"])})
                k.rel(offered_id, is_, strategy_kind)
                k.rel(port_ids[(svc_id, port_name, "in")], offers, offered_id)
                offered_by_key[(svc["key"], port_name, choice["name"])] = offered_id

        conn_id = k.thing(stable_id(_TAG, "connection", svc["key"]), svc["name"],
                          {"wording": wording(svc["label"]), "Subdomain": typed(svc["subdomain"], "vos.String")})
        k.rel(conn_id, is_, Connection)
        k.rel(conn_id, v.reaches_service, svc_id)
        k.rel(conn_id, triggered_by, http)
        connection_by_key[svc["key"]] = conn_id

    # Each kind of message becomes a MessageKind arriving at the HTTP connection that reads it, and each external
    # system an ExternalSystem that sends and is told its kinds.
    kind_by_key = {}
    for (key, name, label, arrives_at_service) in MESSAGE_KINDS:
        kind_id = k.thing(stable_id(_TAG, "message-kind", key), name, {"wording": wording(label)})
        k.rel(kind_id, is_, MessageKind)
        if arrives_at_service:
            k.rel(kind_id, arrives_at, connection_by_key[arrives_at_service])
        kind_by_key[key] = kind_id
    system_by_key = {}
    for system in EXTERNAL_SYSTEMS:
        system_id = k.thing(stable_id(_TAG, "external-system", system["key"]), system["name"],
                            {"wording": wording(system["label"])})
        k.rel(system_id, is_, ExternalSystem)
        for key in system["sends"]:
            k.rel(system_id, sends, kind_by_key[key])
        for key in system["told"]:
            k.rel(system_id, told, kind_by_key[key])
        if system.get("toldThrough"):
            through_id = k.thing(stable_id(_TAG, "told-through", system["key"]), f"tells{system['name']}",
                                 {"wording": wording(system["toldThroughLabel"])})
            k.predicates.add(through_id)
            graph_connection_notified_by(k, v, through_id, graph, service_by_key[system["toldThrough"]],
                                         stable_id(_TAG, "told-through", system["key"], "connection"))
            k.rel(system_id, told_through, through_id)
        system_by_key[system["key"]] = system_id

    # lastDue is declared empty because the orchestrator's write updates a property and never creates one.
    cadence_by_key = {}
    for cadence in CADENCES:
        cadence_id = k.thing(stable_id(_TAG, "cadence", cadence["key"]), cadence["name"], {
            "wording": wording(cadence["label"]),
            "intervalMinutes": typed(float(cadence["intervalMinutes"]), "vos.Double"),
            "lastDue": typed(None, "vos.DateTime"),
        })
        k.rel(cadence_id, is_, Cadence)
        cadence_by_key[cadence["key"]] = cadence_id

    stood_for = {"messageKind": kind_by_key, "externalSystem": system_by_key, "cadence": cadence_by_key,
                 "pipeline": {pipe["name"]: stable_id(_TAG, "pipeline", pipe["name"]) for pipe in PIPELINES}}

    for pipe in PIPELINES:
        pipe_id = k.thing(stable_id(_TAG, "pipeline", pipe["name"]), pipe["name"], {"published": typed(True, "vos.Boolean")})
        k.rel(pipe_id, is_, Pipeline)

        node_id = {}
        ports_also_held_by = {}
        choice_by_key = {}
        for node in pipe["nodes"]:
            nid = stable_id(_TAG, "node", pipe["name"], node["key"])
            node_id[node["key"]] = nid
            if "service" in node:
                ports_also_held_by[node["key"]] = service_by_key[node["service"]]
            elif "kind" in node:
                ports_also_held_by[node["key"]] = run_by_the_orchestrator[node["kind"]]
            props = canvas_position(node["at"]["col"], node["at"]["row"])
            if node.get("params"):
                props["parameterBindings"] = typed(json.dumps(node["params"]), "vos.String")
            if node.get("onItemError"):
                props["onItemError"] = typed(node["onItemError"], "vos.String")

            if "service" in node:
                label = node.get("label", next(s["label"]["en"] for s in SERVICES if s["key"] == node["service"]))
                k.thing(nid, label, props)
                k.rel(nid, is_, PipelineNode)
                k.rel(nid, v.calls_through, connection_by_key[node["service"]])
                for (pname, ptype) in node.get("outPorts", []):
                    make_port(nid, f"{pipe['name']}.{node['key']}", pname, "out", ptype, False, False)
                if node.get("chooses"):
                    port_name, name = node["chooses"]
                    k.rel(nid, offers, offered_by_key[(node["service"], port_name, name)])
                for choice in node.get("choices", []):
                    choice_id = k.thing(stable_id(_TAG, "decisionPath", pipe["name"], node["key"], choice["name"]), choice["name"],
                                        {"when": typed(choice.get("when", ""), "vos.String")})
                    k.rel(choice_id, is_, DecisionPath)
                    k.rel(nid, v.holds_path, choice_id)
                    for port_name, name in choice.get("comparesWith", []):
                        k.rel(choice_id, compares_with, offered_by_key[(node["service"], port_name, name)])
                    choice_by_key[(node["key"], choice["name"])] = choice_id
            elif "kind" in node:
                k.thing(nid, node["label"], props)
                k.rel(nid, is_, run_by_the_orchestrator[node["kind"]])
                for (pname, ptype) in node.get("passesOn", []):
                    for direction in ("in", "out"):
                        make_port(nid, f"{pipe['name']}.{node['key']}", pname, direction, ptype, direction == "in", False)
                if node.get("standsFor"):
                    kind, key = node["standsFor"]
                    k.rel(nid, stands_for, stood_for[kind][key])
            else:
                is_input = "input" in node
                label = node.get("label", "Input" if is_input else "Output")
                k.thing(nid, label, props)
                k.rel(nid, is_, PipelineInput if is_input else PipelineOutput)
                direction = "out" if is_input else "in"
                for spec in node["input" if is_input else "output"]:
                    pname, ptype = spec[0], spec[1]
                    prequired = spec[2] if len(spec) > 2 else False
                    make_port(nid, f"{pipe['name']}.{node['key']}", pname, direction, ptype, prequired, False)
                if node.get("standsFor"):
                    kind, key = node["standsFor"]
                    k.rel(nid, stands_for, stood_for[kind][key])

            k.rel(pipe_id, v.holds_box, nid)

        # Every value is declared, empty where unset, because a property write on a Thing updates and does not
        # create, so the page could never set one left out.
        for wire in pipe["wires"]:
            source, target = node_id[wire["from"]], node_id[wire["to"]]
            wid = stable_id(_TAG, "wire", pipe["name"], wire["from"], wire["fromPort"], wire["to"], wire["toPort"], wire.get("toPath", ""))
            k.thing(wid, f"{k.things[source]['Name']}.{wire['fromPort']} to {k.things[target]['Name']}.{wire['toPort']}",
                    {name: typed(wire.get(name, ""), "vos.String") for name in ("fromPath", "toPath", "listTransform", "itemTransform")})
            k.rel(wid, is_, PipelineWire)
            k.rel(source, v.holds_wire, wid)
            k.rel(wid, carries, target)
            out_port = error_port if wire["fromPort"] == "error" else port_of(port_ids, source, ports_also_held_by.get(wire["from"]), wire["fromPort"], "out")
            k.rel(wid, input_connector, out_port)
            k.rel(wid, output_connector, port_of(port_ids, target, ports_also_held_by.get(wire["to"]), wire["toPort"], "in"))
            for taken in wire.get("takenOn", ["success"]):
                k.rel(wid, taken_on, results.get(taken) or choice_by_key[(wire["from"], taken)])

        # Seeded run history: a PipelineRun -runOf-> pipeline, holding NodeRuns so the History
        # panel and node status rings show data with no live Phloem. A fan-out node also gets per-item NodeRuns
        # (carrying index/total) that drive its progress count.
        for run_index, run in enumerate(pipe.get("runs", [])):
            run_id = stable_id(_TAG, "run", pipe["name"], run_index)
            k.thing(run_id, f"{pipe['name']} run {run_index + 1}", {
                "status": typed(run["status"], "vos.String"),
                "startedUtc": typed(run["startedUtc"], "vos.String"),
            })
            k.rel(run_id, is_, PipelineRun)
            k.rel(run_id, v.run_of, pipe_id)
            for nr in run["nodes"]:
                target = node_id[nr["node"]]
                agg_id = stable_id(_TAG, "noderun", pipe["name"], run_index, nr["node"])
                k.thing(agg_id, f"{nr['node']} @ run {run_index + 1}", {
                    "status": typed(nr["status"], "vos.String"),
                })
                k.rel(agg_id, is_, NodeRun)
                k.rel(agg_id, v.node_run_of, target)
                k.rel(run_id, v.holds_node_run, agg_id)
                fan = nr.get("fanout")
                if fan:
                    for item in range(fan["total"]):
                        item_id = stable_id(_TAG, "noderun-item", pipe["name"], run_index, nr["node"], item)
                        status = "succeeded" if item < fan["done"] else "failed"
                        k.thing(item_id, f"{nr['node']} item {item} @ run {run_index + 1}", {
                            "status": typed(status, "vos.String"),
                            "index": typed(item, "vos.LongInteger"),
                            "total": typed(fan["total"], "vos.LongInteger"),
                        })
                        k.rel(item_id, is_, NodeRun)
                        k.rel(item_id, v.node_run_of, target)
                        k.rel(run_id, v.holds_node_run, item_id)

    place_under_roots(k, v, configured=(ExternalSystem, MessageKind, Cadence, strategy_kind, run_mode),
                      operational=(PipelineRun, NodeRun, SentMessage, StopRequest))
    return k


def load_seed(path):
    with open(path, encoding="utf-8") as f:
        return json.load(f)


def dump_seed(seed, path):
    """Write in the seed house style — top-level keys in their existing order, with the Things and
    Relationships arrays one compact object per line and every letter written as itself. Existing entities
    re-serialize byte-for-byte, so a merge only adds lines rather than reformatting the whole file."""
    with open(path, "w", encoding="utf-8") as f:
        f.write("{\n")
        keys = list(seed.keys())
        for ki, key in enumerate(keys):
            tail = "" if ki == len(keys) - 1 else ","
            value = seed[key]
            if key in ("Things", "Relationships") and isinstance(value, list):
                f.write(f"  {json.dumps(key)}: [\n")
                for ri, entity in enumerate(value):
                    f.write("    " + json.dumps(entity, ensure_ascii=False) + ("" if ri == len(value) - 1 else ",") + "\n")
                f.write(f"  ]{tail}\n")
            else:
                f.write(f"  {json.dumps(key)}: {json.dumps(value, ensure_ascii=False)}{tail}\n")
        f.write("}\n")


def _with_what_the_broker_starts(kit):
    """The kit with the port and the launch settings of each service that can run. Only the seed loaded on its own
    states them: the broker addresses a token to the service's Thing, so two models holding the playground under
    different identifiers would each want a program of its own on the one port."""
    if _id_namespace != _ROOT_NAMESPACE:
        return kit
    kit = copy.deepcopy(kit)
    for svc in SERVICES:
        if "program" in svc:
            service = stable_id(_TAG, "service", svc["key"])
            kit.things[service]["Properties"]["ServicePort"] = typed(svc["port"], "vos.LongInteger")
            state_launch_settings(kit, service, svc["key"], svc["program"])
    return kit


def as_fragment(kit):
    kit = _with_what_the_broker_starts(kit)
    return {
        "Id": stable_id(_TAG, "seed"),
        "Name": "PipelinePlayground",
        "Things": list(kit.things.values()),
        "Relationships": list(kit.rels.values()),
    }


def _roles_in(seed):
    """The Things directly `is` Role, as the platform's seed validation requires of a role."""
    is_ids = {t["Id"] for t in seed["Things"] if t["Name"] == "is"}
    return {r.get("Subject") for r in seed["Relationships"]
            if r.get("Predicate") in is_ids and r.get("Target") == ROLE_ARCHETYPE}


class MergeRefused(ValueError):
    pass


def merge_into(kit, seed, found=None):
    """Merge the kit into a loaded seed in place, reusing the target's own vocabulary instead of duplicating
    it: a Thing playing a role is found through what the target's role Thing binds, so a model that renamed
    one keeps its name, and the built-in `is`/`binds` predicates are found by name. A Thing the
    target has under the same name but has never bound comes to play the role as it reconciles, because the
    binding is the only thing that says what it is for. A role Thing, and a Thing the site template declares
    that no role binds, is matched by its identifier alone and a target's own is kept, since every model
    declares it under the same one.

    `found` maps a kit Thing's id to the target's own Thing standing for it, found by the caller in a way of
    its own. The target's Thing is kept as it is, with every relationship it already has; the kit adds only
    what reaches it from a Thing the target did not hold. A kit Thing that is a shared kind the target holds
    stands for the target's first Thing of that kind, found the same way."""
    found = dict(found or {})
    seed.setdefault("Things", [])
    seed.setdefault("Relationships", [])
    roles = _roles_in(seed)
    by_name = {}
    for t in seed["Things"]:
        if t["Id"] not in roles:
            by_name.setdefault(t["Name"], t["Id"])
    binds_ids = {t["Id"] for t in seed["Things"] if t["Name"] == "binds"}
    bound_by_role = {}
    for r in seed["Relationships"]:
        if r.get("Predicate") in binds_ids:
            bound_by_role.setdefault(r.get("Subject"), r.get("Target"))
    if role_id(STOPPING_CONNECTION_ROLE) in bound_by_role and role_id(ORCHESTRATOR_ROLE) not in bound_by_role:
        raise MergeRefused(
            f"{seed.get('Name', 'the seed')} binds the {STOPPING_CONNECTION_ROLE} role but not the {ORCHESTRATOR_ROLE} "
            f"role, so runs would go through the playground's orchestrator and stop requests through its own: "
            f"bind both roles or neither")
    thing_ids = {t["Id"] for t in seed["Things"]}
    rel_keys = {(r.get("Subject"), r.get("Predicate"), r.get("Target")) for r in seed["Relationships"]}

    remap = {}
    for sid in kit.shared - kit.site_template_things:
        role = kit.role_of.get(sid)
        existing = bound_by_role.get(role) if role else None
        if existing is None:
            existing = by_name.get(kit.things[sid]["Name"])
        if existing and existing != sid:
            remap[sid] = existing
    is_ids = {t["Id"] for t in seed["Things"] if t["Name"] == "is"}
    archetype_ids = {t["Id"] for t in seed["Things"] if t.get("IsArchetype")}
    for instance, kind in kit.instance_of_shared.items():
        if kind in remap and instance not in found:
            standing = next((r.get("Subject") for r in seed["Relationships"]
                             if r.get("Predicate") in is_ids and r.get("Target") == remap[kind]
                             and r.get("Subject") not in archetype_ids), None)
            if standing:
                found[instance] = standing
    remap.update(found)

    def m(i):
        return remap.get(i, i)

    # A target's own Thing already holds what it needs: a second set of a kind's ports would leave a required one
    # unfilled on every node of that kind, and a second service under a connection would be sent every call too.
    held_by_a_kept_holder = {held for held, holder in kit.held_by.items() if holder in remap}

    added_things = 0
    added = []
    for tid, t in kit.things.items():
        if tid in remap or tid in held_by_a_kept_holder or (tid in thing_ids and (
                tid in kit.role_things or tid == ROLE_ARCHETYPE or tid in kit.site_template_things)):
            continue
        if tid in thing_ids:
            for i, existing in enumerate(seed["Things"]):
                if existing["Id"] == tid:
                    seed["Things"][i] = t
                    break
        else:
            seed["Things"].append(t)
            thing_ids.add(tid)
            added_things += 1

    for r in kit.rels.values():
        if r["Subject"] in held_by_a_kept_holder or r["Target"] in held_by_a_kept_holder:
            continue
        if r["Subject"] in found and r["Target"] in remap:
            continue
        s, p, t = m(r["Subject"]), m(r["Predicate"]), m(r["Target"])
        key = (s, p, t)
        if key in rel_keys:
            continue
        added.append({**r, "Subject": s, "Predicate": p, "Target": t})
        rel_keys.add(key)

    kept = _without_an_is_another_is_reaches(seed["Things"], seed["Relationships"], added)
    seed["Relationships"].extend(kept)
    return added_things, len(kept)


def _without_an_is_another_is_reaches(things, held, added):
    """`added` less each `is` whose subject reaches the same kind through another of its kinds, held or added."""
    is_ids = {t["Id"] for t in things if t["Name"] == "is"}
    kinds = {}
    for r in (*held, *added):
        if r["Predicate"] in is_ids:
            kinds.setdefault(r["Subject"], set()).add(r["Target"])

    def reached_through_another(subject, kind):
        frontier = [k for k in kinds.get(subject, ()) if k != kind]
        seen = set(frontier)
        while frontier:
            current = frontier.pop()
            if current == kind:
                return True
            for above in kinds.get(current, ()):
                if above not in seen:
                    seen.add(above)
                    frontier.append(above)
        return False

    kept = []
    for r in added:
        if r["Predicate"] in is_ids and reached_through_another(r["Subject"], r["Target"]):
            kinds[r["Subject"]].discard(r["Target"])
        else:
            kept.append(r)
    return kept


def remove_from(kit, seed):
    """Strip a previously-merged playground back out, leaving the reconciled shared vocabulary in place
    along with the role Things, what they bind, and where each sits under the roots."""
    kept = kit.shared | kit.role_things
    kept |= {held for held, holder in kit.held_by.items() if holder in kept}
    drop_things = {tid for tid in kit.things if tid not in kept}
    drop_rels = {r["Id"] for r in kit.rels.values() if r["Subject"] not in kept or r["Target"] not in kept}
    before_t, before_r = len(seed.get("Things", [])), len(seed.get("Relationships", []))
    seed["Things"] = [t for t in seed.get("Things", []) if t["Id"] not in drop_things]
    seed["Relationships"] = [r for r in seed.get("Relationships", []) if r.get("Id") not in drop_rels]
    return before_t - len(seed["Things"]), before_r - len(seed["Relationships"])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", metavar="FILE", help="write a standalone seed fragment")
    parser.add_argument("--into", metavar="SEED", help="merge the playground into an existing seed in place")
    parser.add_argument("--remove", action="store_true", help="with --into, strip the playground back out")
    parser.add_argument("--no-backup", action="store_true", help="with --into, do not write a .bak")
    parser.add_argument("--namespace", metavar="NAME",
                        help="derive per-model ids from NAME (pass the model/seed name) so the same DAGs "
                             "merged into different seeds get disjoint ids and coexist in one broker; omit "
                             "for the shared standalone identity. Use the same NAME with --remove.")
    args = parser.parse_args()

    set_namespace(args.namespace)
    kit = build()

    if not args.out and not args.into:
        parser.error("nothing to do: pass --out FILE and/or --into SEED")

    if args.out:
        dump_seed(as_fragment(kit), args.out)
        print(f"Wrote {args.out}: {len(kit.things)} things, {len(kit.rels)} relationships.")

    if args.into:
        seed = load_seed(args.into)
        if not args.no_backup:
            shutil.copyfile(args.into, args.into + ".bak")
        if args.remove:
            dt, dr = remove_from(kit, seed)
            print(f"Removed {dt} things, {dr} relationships from {seed.get('Name', args.into)}.")
        else:
            try:
                dt, dr = merge_into(kit, seed)
            except MergeRefused as refused:
                parser.error(str(refused))
            print(f"Merged into {seed.get('Name', args.into)}: +{dt} things, +{dr} relationships.")
        dump_seed(seed, args.into)


if __name__ == "__main__":
    main()
