"""Spec for declaring one service in a seed from its manifest: the service, its connection, its ports and the
vocabulary the orchestrator requires come out of the manifest plus the deployment's subdomain, port and
program; a published pipeline runs it; a seed that already declares the service keeps its own Things; a second
run changes nothing; --remove takes it back out."""
import io
import json
import os
import subprocess
import sys
import tempfile
import threading
import unittest
from http.server import BaseHTTPRequestHandler, HTTPServer
from unittest import mock

import declare_service as D
import generate as G
from test_generate import seed_binding_run_stopping_without_the_orchestrator

HERE = os.path.dirname(os.path.abspath(__file__))

RASTER_MANIFEST = {
    "service": "Raster reader",
    "rehearses": True,
    "ports": [
        {"portName": "raster", "direction": "in", "type": "string", "required": True},
        {"portName": "lon", "direction": "in", "type": "number", "required": False},
        {"portName": "bbox", "direction": "in", "type": "array"},
        {"portName": "result", "direction": "out", "type": "object", "required": False},
    ],
    "settings": [
        {"name": "operation", "required": True, "values": ["metadata", "point", "zonal"]},
        {"name": "resampling", "values": ["nearest", "bilinear"]},
        {"name": "retries", "default": 2},
    ],
}


def value(thing, name):
    return D.property_value(thing, name)


def things_named(seed, name):
    return [t for t in seed["Things"] if t["Name"] == name]


def connection_named(seed, name):
    """The connection and the node running it share the service's name; the connection is the one reached at a subdomain."""
    [connection] = [t for t in things_named(seed, name) if value(t, "Subdomain")]
    return connection


def rels_of(seed, subject=None, predicate_name=None, target=None):
    names = {t["Id"]: t["Name"] for t in seed["Things"]}
    return [r for r in seed["Relationships"]
            if (subject is None or r["Subject"] == subject)
            and (predicate_name is None or names.get(r["Predicate"]) == predicate_name)
            and (target is None or r["Target"] == target)]


def bound_in_seed(seed, word):
    binds = {t["Id"] for t in seed["Things"] if t["Name"] == "binds"}
    return [r["Target"] for r in seed["Relationships"] if r["Subject"] == G.role_id(word) and r["Predicate"] in binds]


def reached_along(seed, subject, word):
    """The Things a Thing reaches along the predicate the role for `word` binds."""
    predicates = bound_in_seed(seed, word)
    return [r["Target"] for r in rels_of(seed, subject) if r["Predicate"] in predicates]


def declared_into(seed,manifest=RASTER_MANIFEST, subdomain="raster", port=5110, program="/srv/raster/app.py", name=None):
    parsed = D.parse_manifest(manifest)
    kit, declared = D.build(parsed, subdomain, name or parsed["name"] or subdomain, port, program)
    found = D.already_declared(seed, declared, subdomain)
    counts = G.merge_into(kit, seed, found)
    return kit, declared, found, counts


def validate(seed):
    with tempfile.TemporaryDirectory() as scratch:
        path = os.path.join(scratch, "declared.seed.json")
        G.dump_seed(seed, path)
        return subprocess.run([sys.executable, "-I", os.path.join(HERE, "validate_fragment.py"), path],
                              capture_output=True, text=True)


class ManifestTests(unittest.TestCase):
    def test_an_object_manifest_is_read_with_its_name_rehearsal_ports_and_settings(self):
        manifest = D.parse_manifest(RASTER_MANIFEST)
        self.assertEqual(manifest["name"], "Raster reader")
        self.assertTrue(manifest["rehearses"])
        self.assertEqual([(p["portName"], p["direction"], p["type"], p["required"], p["collection"]) for p in manifest["ports"]],
                         [("raster", "in", "string", True, False), ("lon", "in", "number", False, False),
                          ("bbox", "in", "array", False, False), ("result", "out", "object", False, False)])
        self.assertEqual([s["name"] for s in manifest["settings"]], ["operation", "resampling", "retries"])

    def test_a_bare_list_of_ports_is_a_manifest_that_names_nothing_and_does_not_rehearse(self):
        manifest = D.parse_manifest([{"portName": "message", "direction": "in", "type": "string", "required": True},
                                     {"portName": "echo", "direction": "out", "type": "string"}])
        self.assertIsNone(manifest["name"])
        self.assertFalse(manifest["rehearses"])
        self.assertEqual([p["portName"] for p in manifest["ports"]], ["message", "echo"])
        self.assertEqual(manifest["settings"], [])

    def test_a_port_without_a_direction_is_refused(self):
        with self.assertRaises(D.ManifestError):
            D.parse_manifest({"ports": [{"portName": "raster", "type": "string"}]})

    def test_a_manifest_without_ports_is_refused(self):
        with self.assertRaises(D.ManifestError):
            D.parse_manifest({"service": "Raster reader"})

    def test_a_setting_without_a_name_is_refused(self):
        with self.assertRaises(D.ManifestError):
            D.parse_manifest({"ports": [], "settings": [{"values": ["a", "b"]}]})

    def test_a_setting_is_written_with_the_type_of_its_value(self):
        self.assertEqual(D.typed_setting(True), {"typeInfo": "vos.Boolean", "value": True})
        self.assertEqual(D.typed_setting(2), {"typeInfo": "vos.LongInteger", "value": 2})
        self.assertEqual(D.typed_setting(0.5), {"typeInfo": "vos.Double", "value": 0.5})
        self.assertEqual(D.typed_setting("nearest"), {"typeInfo": "vos.String", "value": "nearest"})

    def test_a_manifest_is_read_from_a_running_service_as_from_a_file(self):
        answer = io.BytesIO(json.dumps(RASTER_MANIFEST).encode("utf-8"))
        with mock.patch("urllib.request.urlopen", return_value=answer) as opened:
            manifest = D.read_manifest("http://localhost:5110/manifest")
        [asked] = opened.call_args.args
        self.assertEqual(getattr(asked, "full_url", asked), "http://localhost:5110/manifest")
        self.assertEqual(manifest["name"], "Raster reader")
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "manifest.json")
            with open(path, "w", encoding="utf-8") as f:
                json.dump(RASTER_MANIFEST, f)
            self.assertEqual(D.read_manifest(path), manifest)

    def test_a_setting_takes_its_default_then_its_first_allowed_value_when_required_and_is_otherwise_empty(self):
        manifest = D.parse_manifest(RASTER_MANIFEST)
        by_name = {s["name"]: s for s in manifest["settings"]}
        self.assertEqual(D.setting_value(by_name["operation"]), "metadata")
        self.assertEqual(D.setting_value(by_name["resampling"]), "")
        self.assertEqual(D.setting_value(by_name["retries"]), 2)


class EmptySeedTests(unittest.TestCase):
    """A seed holding nothing of the service comes out with everything the orchestrator reads."""

    def setUp(self):
        G.set_namespace(None)
        self.seed = {"Name": "Target", "Things": [], "Relationships": []}
        self.kit, self.declared, self.found, _ = declared_into(self.seed)

    def test_nothing_was_found(self):
        self.assertEqual(self.found, {})

    def test_the_services_launch_settings_name_its_program_beneath_the_kind_the_role_binds(self):
        [service] = things_named(self.seed, "Raster reader service")
        [settings] = reached_along(self.seed, service["Id"], "serviceLaunchSettings")
        [stated] = [t for t in self.seed["Things"] if t["Id"] == settings]
        self.assertEqual(stated["Properties"], {"ExecutablePath": {"typeInfo": "vos.String", "value": "/srv/raster/app.py"}})
        [kind] = bound_in_seed(self.seed, "launchSettings")
        self.assertEqual(len(rels_of(self.seed, settings, "is", kind)), 1)
        [protected] = bound_in_seed(self.seed, "protectedCategory")
        self.assertEqual(len(rels_of(self.seed, kind, "is", protected)), 1)

    def test_the_service_carries_its_port_and_rehearsal_and_is_what_the_service_role_binds(self):
        [service] = things_named(self.seed, "Raster reader service")
        self.assertNotIn("ExecutablePath", service["Properties"])
        self.assertEqual(service["Properties"]["ServicePort"], {"typeInfo": "vos.LongInteger", "value": 5110})
        self.assertEqual(service["Properties"]["rehearses"], {"typeInfo": "vos.Boolean", "value": True})
        [archetype] = bound_in_seed(self.seed, "service")
        self.assertEqual(len(rels_of(self.seed, service["Id"], "is", archetype)), 1)

    def test_the_connection_carries_the_subdomain_holds_the_service_and_is_triggered_over_http(self):
        connection = connection_named(self.seed, "Raster reader")
        self.assertEqual(value(connection, "Subdomain"), "raster")
        [archetype] = bound_in_seed(self.seed, "connection")
        self.assertEqual(len(rels_of(self.seed, connection["Id"], "is", archetype)), 1)
        [service] = things_named(self.seed, "Raster reader service")
        self.assertEqual(reached_along(self.seed, connection["Id"], "runsOn"), [service["Id"]])
        [http] = bound_in_seed(self.seed, "httpTrigger")
        self.assertEqual(len(rels_of(self.seed, connection["Id"], "triggeredBy", http)), 1)

    def test_one_port_thing_per_manifest_port_with_the_manifests_properties(self):
        [service] = things_named(self.seed, "Raster reader service")
        [port_archetype] = bound_in_seed(self.seed, "port")
        [error_port] = bound_in_seed(self.seed, "errorPort")
        held = [port for port in reached_along(self.seed, service["Id"], "holdsPort") if port != error_port]
        ports = {value(t, "portName"): t for t in self.seed["Things"] if t["Id"] in held}
        self.assertEqual(set(ports), {"raster", "lon", "bbox", "result"})
        for port in ports.values():
            self.assertEqual(len(rels_of(self.seed, port["Id"], "is", port_archetype)), 1)
        self.assertEqual(ports["raster"]["Properties"]["required"], {"typeInfo": "vos.Boolean", "value": True})
        self.assertEqual(value(ports["bbox"], "type"), "array")
        self.assertEqual(value(ports["result"], "direction"), "out")

    def test_only_an_input_whose_manifest_says_it_takes_each_item_once_carries_the_mark(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        declared_into(seed, [{"portName": "reservoir", "direction": "in", "type": "object", "collection": True, "eachItemOnce": True},
                             {"portName": "reading", "direction": "in", "type": "object"}], subdomain="reservoirs")
        marks = {value(t, "portName"): t["Properties"].get("eachItemOnce") for t in seed["Things"]
                 if value(t, "portName") in ("reservoir", "reading")}
        self.assertEqual(marks, {"reservoir": {"typeInfo": "vos.Boolean", "value": True}, "reading": None})

    def test_the_service_holds_the_bound_error_port_its_node_wires_to_the_output_node(self):
        [service] = things_named(self.seed, "Raster reader service")
        [error_port] = bound_in_seed(self.seed, "errorPort")
        self.assertEqual(reached_along(self.seed, service["Id"], "holdsPort").count(error_port), 1)

    def test_the_validator_refuses_the_error_wire_of_a_service_that_does_not_hold_the_bound_error_port(self):
        [service] = things_named(self.seed, "Raster reader service")
        [error_port] = bound_in_seed(self.seed, "errorPort")
        held_error_port = rels_of(self.seed, service["Id"], target=error_port)
        self.seed["Relationships"] = [r for r in self.seed["Relationships"] if r not in held_error_port]
        run = validate(self.seed)
        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("takes its value from 'error', which is not an out port of 'Raster reader'", run.stdout)

    def test_the_service_node_carries_each_setting(self):
        [node] = [t for t in things_named(self.seed, "Raster reader") if "operation" in t["Properties"]]
        self.assertEqual(node["Properties"]["operation"], {"typeInfo": "vos.String", "value": "metadata"})
        self.assertEqual(node["Properties"]["resampling"], {"typeInfo": "vos.String", "value": ""})
        self.assertEqual(node["Properties"]["retries"], {"typeInfo": "vos.LongInteger", "value": 2})

    def test_the_pipeline_is_published_and_the_validator_accepts_it(self):
        [pipeline] = things_named(self.seed, "Raster reader pipeline")
        self.assertEqual(pipeline["Properties"]["published"], {"typeInfo": "vos.Boolean", "value": True})
        run = validate(self.seed)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertIn("Raster reader pipeline", run.stdout)

    def test_every_role_the_orchestrator_requires_binds_one_thing(self):
        for word in ("connection", "service", "pipeline", "pipelineNode", "pipelineInput", "pipelineOutput", "port",
                     "pipelineWire", "inputConnector", "outputConnector", "takenOn", "success", "fail", "errorPort",
                     "decisionPath", "comparesWith", "httpTrigger", "configuration", "operation", "predicate",
                     "holdsBox", "holdsPort", "callsThrough", "runsOn", "holdsWire", "holdsPath", "holdsRun",
                     "holdsNodeRun", "holdsAttempt", "holdsMessage", "runOf", "nodeRunOf", "serviceLaunchSettings",
                     "launchSettings", "protectedCategory"):
            self.assertEqual(len(bound_in_seed(self.seed, word)), 1, word)

    def test_the_service_node_binds_each_required_in_port_to_the_run_parameter_of_its_name_and_no_input_node_is_drawn(self):
        [node] = [t for t in things_named(self.seed, "Raster reader") if "operation" in t["Properties"]]
        self.assertEqual(json.loads(value(node, "parameterBindings") or "{}"), {"raster": "raster"})
        self.assertEqual(things_named(self.seed, "Input"), [])

    def test_the_output_node_takes_every_out_port_and_the_error(self):
        wires = [t for t in self.seed["Things"] if " to " in t["Name"] and "fromPath" in t["Properties"]]
        self.assertEqual(sorted(t["Name"] for t in wires),
                         ["Raster reader.error to Output.error", "Raster reader.result to Output.result"])
        [success] = bound_in_seed(self.seed, "success")
        [fail] = bound_in_seed(self.seed, "fail")
        taken = {t["Name"]: [r["Target"] for r in rels_of(self.seed, t["Id"], "takenOn")] for t in wires}
        self.assertEqual(taken["Raster reader.error to Output.error"], [fail])
        self.assertEqual(taken["Raster reader.result to Output.result"], [success])
        [error_port] = bound_in_seed(self.seed, "errorPort")
        [error_wire] = [t for t in wires if t["Name"].startswith("Raster reader.error")]
        self.assertEqual([r["Target"] for r in rels_of(self.seed, error_wire["Id"], "inputConnector")], [error_port])

    def test_a_service_with_no_required_in_port_starts_at_its_own_node(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        declared_into(seed, [{"portName": "tick", "direction": "out", "type": "number"}], subdomain="timer")
        self.assertEqual(things_named(seed, "Input"), [])
        self.assertEqual(len(things_named(seed, "Output")), 1)
        run = validate(seed)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)

    def test_a_second_run_changes_nothing(self):
        before = json.dumps(self.seed, sort_keys=True)
        _, _, found, counts = declared_into(self.seed)
        self.assertEqual(counts, (0, 0))
        self.assertEqual(json.dumps(self.seed, sort_keys=True), before)
        self.assertEqual(set(found), {self.declared["connection"], self.declared["service"], *self.declared["ports"].values()})

    def test_remove_takes_the_service_its_connection_its_ports_and_the_pipeline_out_and_leaves_the_vocabulary(self):
        G.remove_from(self.kit, self.seed)
        for name in ("Raster reader", "Raster reader service", "Raster reader service launch settings", "Raster reader pipeline",
                     "Input", "Output"):
            self.assertEqual(things_named(self.seed, name), [], name)
        self.assertEqual([t for t in self.seed["Things"] if "portName" in t["Properties"] and value(t, "portName") != "error"], [])
        for word in ("connection", "service", "pipeline", "errorPort"):
            self.assertEqual(len(bound_in_seed(self.seed, word)), 1, word)


def seed_declaring_its_own_service(binding_the_roles=True):
    """A seed declaring a service the way a site seed does: the connection and service archetypes under its
    own names, bound by the roles the platform reads them through; every part joined along one predicate; the
    service's port inherited from a prototype; one of the manifest's ports missing."""
    bound = {"connection": "v-connection-kind", "service": "v-service-kind", "runsOn": "v-has", "holdsPort": "v-has",
             "callsThrough": "v-has", "holdsBox": "v-has", "holdsWire": "v-has"} if binding_the_roles else {}
    role_things = [{"Id": G.role_id(word), "Name": G.role_name(word), "Properties": {}} for word in bound]
    if binding_the_roles:
        role_things.append({"Id": "v-binds", "Name": "binds", "Properties": {}})
    bindings = [{"Id": f"b-{word}", "Name": "", "Subject": G.role_id(word), "Predicate": "v-binds", "Target": target, "Properties": {}}
                for word, target in bound.items()]
    return {"Name": "Village", "Things": [
        *role_things,
        {"Id": "v-is", "Name": "is", "Properties": {}},
        {"Id": "v-has", "Name": "has", "Properties": {}},
        {"Id": "v-connection-kind", "Name": "Connection kind", "IsArchetype": True, "Properties": {}},
        {"Id": "v-service-kind", "Name": "Programme", "IsArchetype": True, "Properties": {}},
        {"Id": "v-prototype", "Name": "Raster prototype", "IsArchetype": True,
         "Properties": {"ServicePort": {"typeInfo": "vos.LongInteger", "value": 7110}}},
        {"Id": "v-service", "Name": "The reader", "Properties": {}},
        {"Id": "v-connection", "Name": "Reader connection", "Properties": {"Subdomain": {"typeInfo": "vos.String", "value": "Raster"}}},
        {"Id": "v-port-raster", "Name": "the raster", "Properties": {"portName": {"typeInfo": "vos.String", "value": "raster"},
                                                                     "direction": {"typeInfo": "vos.String", "value": "in"},
                                                                     "type": {"typeInfo": "vos.String", "value": "string"},
                                                                     "required": {"typeInfo": "vos.Boolean", "value": True}}},
        {"Id": "v-port-result", "Name": "the result", "Properties": {"portName": {"typeInfo": "vos.String", "value": "result"},
                                                                     "direction": {"typeInfo": "vos.String", "value": "out"},
                                                                     "type": {"typeInfo": "vos.String", "value": "object"}}},
        {"Id": "v-http", "Name": "http", "Properties": {}},
    ], "Relationships": [
        *bindings,
        {"Id": "r1", "Name": "", "Subject": "v-connection", "Predicate": "v-is", "Target": "v-connection-kind", "Properties": {}},
        {"Id": "r2", "Name": "", "Subject": "v-connection", "Predicate": "v-has", "Target": "v-service", "Properties": {}},
        {"Id": "r3", "Name": "", "Subject": "v-service", "Predicate": "v-is", "Target": "v-prototype", "Properties": {}},
        {"Id": "r4", "Name": "", "Subject": "v-prototype", "Predicate": "v-is", "Target": "v-service-kind", "Properties": {}},
        {"Id": "r5", "Name": "", "Subject": "v-prototype", "Predicate": "v-has", "Target": "v-port-raster", "Properties": {}},
        {"Id": "r6", "Name": "", "Subject": "v-service", "Predicate": "v-has", "Target": "v-port-result", "Properties": {}},
    ]}


class SeedAlreadyDeclaringTheServiceTests(unittest.TestCase):
    def setUp(self):
        G.set_namespace(None)
        self.seed = seed_declaring_its_own_service()
        self.before = {t["Id"]: json.dumps(t, sort_keys=True) for t in self.seed["Things"]}
        self.kit, self.declared, self.found, _ = declared_into(self.seed, port=5110, program="/srv/raster/app.py")

    def test_the_connection_is_found_by_its_subdomain_whatever_its_case_the_service_as_what_it_holds_and_each_port_by_name_and_direction(self):
        self.assertEqual(self.found[self.declared["connection"]], "v-connection")
        self.assertEqual(self.found[self.declared["service"]], "v-service")
        self.assertEqual(self.found[self.declared["ports"][("raster", "in")]], "v-port-raster")
        self.assertEqual(self.found[self.declared["ports"][("result", "out")]], "v-port-result")
        self.assertNotIn(self.declared["ports"][("lon", "in")], self.found)

    def test_the_seeds_own_things_are_kept_as_they_were(self):
        for thing in self.seed["Things"]:
            if thing["Id"] in self.before:
                self.assertEqual(json.dumps(thing, sort_keys=True), self.before[thing["Id"]], thing["Name"])
        self.assertEqual(things_named(self.seed, "Raster reader"), [t for t in things_named(self.seed, "Raster reader") if "operation" in t["Properties"]])
        self.assertEqual(things_named(self.seed, "Raster reader service"), [])
        self.assertEqual([r for r in self.seed["Relationships"] if r["Subject"] == "v-connection" and r["Id"] not in ("r1", "r2")], [])

    def test_the_seeds_own_service_is_given_no_second_set_of_launch_settings(self):
        self.assertEqual(reached_along(self.seed, "v-service", "serviceLaunchSettings"), [])
        self.assertEqual([t["Name"] for t in self.seed["Things"] if "ExecutablePath" in t["Properties"]], [])

    def test_the_ports_the_seed_lacks_are_added_to_its_own_service(self):
        [error_port] = bound_in_seed(self.seed, "errorPort")
        added = [r["Target"] for r in rels_of(self.seed, "v-service", "has") if r["Target"] not in ("v-port-result", error_port)]
        names = {value(t, "portName") for t in self.seed["Things"] if t["Id"] in added}
        self.assertEqual(names, {"lon", "bbox"})

    def test_the_pipeline_runs_the_seeds_own_connection_and_its_wires_reach_the_seeds_own_ports(self):
        [node] = [t for t in things_named(self.seed, "Raster reader") if "operation" in t["Properties"]]
        self.assertEqual([r["Target"] for r in rels_of(self.seed, node["Id"], "has") if r["Target"] == "v-connection"], ["v-connection"])
        self.assertEqual(json.loads(value(node, "parameterBindings") or "{}"), {"raster": "raster"})
        wires = {t["Name"]: t for t in self.seed["Things"] if " to " in t["Name"] and "fromPath" in t["Properties"]}
        self.assertNotIn("Input.raster to Raster reader.raster", wires)
        from_result = wires["Raster reader.result to Output.result"]
        self.assertEqual([r["Target"] for r in rels_of(self.seed, from_result["Id"], "inputConnector")], ["v-port-result"])

    def test_the_seeds_own_archetypes_keep_playing_the_roles(self):
        self.assertEqual(bound_in_seed(self.seed, "connection"), ["v-connection-kind"])
        self.assertEqual(bound_in_seed(self.seed, "service"), ["v-service-kind"])
        self.assertEqual(things_named(self.seed, "PlatformServiceConnection"), [])

    def test_the_service_and_its_ports_are_found_along_what_the_roles_bind_whatever_the_seed_calls_it(self):
        seed = seed_declaring_its_own_service()
        [joining] = things_named(seed, "has")
        joining["Name"] = "joins"
        _, declared, found, _ = declared_into(seed)

        self.assertEqual(found[declared["service"]], "v-service")
        self.assertEqual(found[declared["ports"][("raster", "in")]], "v-port-raster")
        self.assertEqual(found[declared["ports"][("result", "out")]], "v-port-result")
        run = validate(seed)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)

    def test_a_seed_binding_no_role_keeps_its_connection_which_comes_to_reach_the_manifests_service(self):
        seed = seed_declaring_its_own_service(binding_the_roles=False)
        _, declared, found, _ = declared_into(seed)

        self.assertEqual(found, {declared["connection"]: "v-connection"})
        [connection_archetype] = bound_in_seed(seed, "connection")
        self.assertEqual(len(rels_of(seed, "v-connection", "is", connection_archetype)), 1)
        self.assertEqual(reached_along(seed, "v-connection", "runsOn"), [declared["service"]])
        run = validate(seed)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)

    def test_remove_leaves_the_seeds_own_things_and_takes_back_what_was_added(self):
        G.remove_from(self.kit, self.seed)
        for tid, text in self.before.items():
            [thing] = [t for t in self.seed["Things"] if t["Id"] == tid]
            self.assertEqual(json.dumps(thing, sort_keys=True), text)
        self.assertEqual(things_named(self.seed, "Raster reader pipeline"), [])
        self.assertEqual([r["Target"] for r in rels_of(self.seed, "v-service", "has")], ["v-port-result"])
        self.assertEqual([r["Id"] for r in self.seed["Relationships"] if r["Id"].startswith("r")], ["r1", "r2", "r3", "r4", "r5", "r6"])

    def test_a_connection_holding_no_service_is_given_the_manifests_service_and_its_ports(self):
        seed = seed_declaring_its_own_service()
        seed["Relationships"] = [r for r in seed["Relationships"] if r["Id"] != "r2"]
        seed["Things"].append({"Id": "v-note", "Name": "a note", "Properties": {}})
        seed["Relationships"].append({"Id": "r7", "Name": "", "Subject": "v-connection", "Predicate": "v-has", "Target": "v-note", "Properties": {}})
        kit, declared, found, _ = declared_into(seed)

        self.assertEqual(found, {declared["connection"]: "v-connection"})
        [service] = things_named(seed, "Raster reader service")
        self.assertEqual([r["Target"] for r in rels_of(seed, "v-connection", "has")], ["v-note", service["Id"]])
        [error_port] = bound_in_seed(seed, "errorPort")
        manifest_ports = {found.get(kit_id, kit_id) for kit_id in declared["ports"].values()}
        self.assertEqual({r["Target"] for r in rels_of(seed, service["Id"], "has")}, manifest_ports | {error_port})
        self.assertIn("added service 'Raster reader service'", D.describe(seed, kit, declared, found))

    def test_a_seed_holding_nothing_of_the_service_is_reported_as_all_added(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        kit, declared, found, _ = declared_into(seed)
        lines = D.describe(seed, kit, declared, found)
        self.assertTrue(all(line.startswith("added ") for line in lines), lines)
        self.assertIn("added connection 'Raster reader'", lines)

    def test_what_was_found_and_what_was_added_is_reported(self):
        lines = D.describe(self.seed, self.kit, self.declared, self.found)
        self.assertIn("found connection 'Reader connection'", lines)
        self.assertIn("found service 'The reader'", lines)
        self.assertIn("found in port 'raster'", lines)
        self.assertIn("added in port 'lon'", lines)
        self.assertIn("added pipeline 'Raster reader pipeline'", lines)


class CommandLineTests(unittest.TestCase):
    def run_tool(self, *arguments):
        return subprocess.run([sys.executable, "-I", os.path.join(HERE, "declare_service.py"), *arguments],
                              capture_output=True, text=True)

    def test_the_tool_edits_the_seed_in_place_keeps_a_backup_and_reports(self):
        with tempfile.TemporaryDirectory() as scratch:
            manifest = os.path.join(scratch, "manifest.json")
            with open(manifest, "w", encoding="utf-8") as f:
                json.dump(RASTER_MANIFEST, f)
            seed = os.path.join(scratch, "Target.seed.json")
            G.dump_seed({"Name": "Target", "Things": [], "Relationships": []}, seed)

            run = self.run_tool("--manifest", manifest, "--subdomain", "raster", "--port", "5110",
                                "--program", "/srv/raster/app.py", "--into", seed)

            self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
            self.assertIn("added connection 'Raster reader'", run.stdout)
            self.assertIn("Merged into Target", run.stdout)
            self.assertTrue(os.path.exists(seed + ".bak"))
            edited = G.load_seed(seed)
            self.assertEqual(len(things_named(edited, "Raster reader pipeline")), 1)
            validated = subprocess.run([sys.executable, "-I", os.path.join(HERE, "validate_fragment.py"), seed],
                                       capture_output=True, text=True)
            self.assertEqual(validated.returncode, 0, validated.stdout + validated.stderr)

            removed = self.run_tool("--manifest", manifest, "--subdomain", "raster", "--into", seed, "--remove")
            self.assertEqual(removed.returncode, 0, removed.stdout + removed.stderr)
            self.assertEqual(things_named(G.load_seed(seed), "Raster reader pipeline"), [])

    def test_the_tool_refuses_a_seed_binding_run_stopping_without_the_orchestrator_naming_both_and_reports_no_addition(self):
        with tempfile.TemporaryDirectory() as scratch:
            manifest = os.path.join(scratch, "manifest.json")
            with open(manifest, "w", encoding="utf-8") as f:
                json.dump(RASTER_MANIFEST, f)
            seed = os.path.join(scratch, "Target.seed.json")
            G.dump_seed(seed_binding_run_stopping_without_the_orchestrator(), seed)
            with open(seed, encoding="utf-8") as f:
                held = f.read()

            run = self.run_tool("--manifest", manifest, "--subdomain", "raster", "--port", "5110",
                                "--program", "/srv/raster/app.py", "--into", seed, "--no-backup")

            self.assertEqual(run.returncode, 2, run.stdout + run.stderr)
            self.assertIn("runStopping", run.stderr)
            self.assertIn("orchestrator", run.stderr)
            self.assertNotIn("added", run.stdout)
            with open(seed, encoding="utf-8") as f:
                self.assertEqual(f.read(), held)

    def test_declaring_needs_the_port_and_the_program(self):
        with tempfile.TemporaryDirectory() as scratch:
            manifest = os.path.join(scratch, "manifest.json")
            with open(manifest, "w", encoding="utf-8") as f:
                json.dump(RASTER_MANIFEST, f)
            run = self.run_tool("--manifest", manifest, "--subdomain", "raster", "--into", manifest)
        self.assertEqual(run.returncode, 2)
        self.assertIn("--port and --program", run.stderr)

    def test_two_namespaces_declare_the_service_under_disjoint_ids_but_the_role_things_and_the_site_template_things(self):
        parsed = D.parse_manifest(RASTER_MANIFEST)
        G.set_namespace("Alpha")
        try:
            alpha, _ = D.build(parsed, "raster", "Raster reader", 5110, "/srv/raster/app.py")
            G.set_namespace("Beta")
            beta, _ = D.build(parsed, "raster", "Raster reader", 5110, "/srv/raster/app.py")
        finally:
            G.set_namespace(None)
        self.assertEqual(set(alpha.things) & set(beta.things),
                         alpha.role_things | alpha.site_template_things | {G.ROLE_ARCHETYPE})



class AServiceThatAsksForAToken:
    """Answers /manifest only to its token, and /moved with a redirect to another service."""

    def __init__(self, token="the-token", moved_to=None):
        self.authorizations = []
        service = self

        class Handler(BaseHTTPRequestHandler):
            def do_GET(self):
                service.authorizations.append(self.headers.get("Authorization"))
                if self.path == "/moved":
                    self.send_response(302)
                    self.send_header("Location", moved_to)
                    self.end_headers()
                    return
                admitted = self.headers.get("Authorization") == f"Bearer {token}"
                self.send_response(200 if admitted else 401)
                self.end_headers()
                if admitted:
                    self.wfile.write(json.dumps(RASTER_MANIFEST).encode("utf-8"))

            def log_message(self, *arguments):
                pass

        self._server = HTTPServer(("127.0.0.1", 0), Handler)
        self.address = f"http://127.0.0.1:{self._server.server_port}"

    def __enter__(self):
        threading.Thread(target=self._server.serve_forever, daemon=True).start()
        return self

    def __exit__(self, *raised):
        self._server.shutdown()
        self._server.server_close()


class TheManifestOfARunningServiceTests(unittest.TestCase):
    def declare(self, address, token=None):
        environment = {key: held for key, held in os.environ.items()
                       if key != "VOS_SERVICE_TOKEN" and not key.lower().endswith("_proxy")}
        if token is not None:
            environment["VOS_SERVICE_TOKEN"] = token
        with tempfile.TemporaryDirectory() as scratch:
            seed = os.path.join(scratch, "Target.seed.json")
            G.dump_seed({"Name": "Target", "Things": [], "Relationships": []}, seed)
            run = subprocess.run([sys.executable, "-I", os.path.join(HERE, "declare_service.py"), "--manifest", address,
                                  "--subdomain", "raster", "--port", "5110", "--program", "/srv/raster/app.py",
                                  "--into", seed, "--no-backup"], capture_output=True, text=True, env=environment, timeout=60)
            return run, G.load_seed(seed)

    def assert_refused(self, run, seed, sentence):
        self.assertEqual(run.returncode, 2, run.stdout + run.stderr)
        self.assertIn(sentence, run.stderr)
        self.assertNotIn("Traceback", run.stderr)
        self.assertEqual(seed["Things"], [])

    def test_the_token_in_the_environment_is_sent_and_the_service_is_declared(self):
        with AServiceThatAsksForAToken() as service:
            run, seed = self.declare(f"{service.address}/manifest", token=" the-token\n")

        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertEqual(service.authorizations, ["Bearer the-token"])
        self.assertTrue(things_named(seed, "Raster reader"))

    def test_without_a_token_the_tool_says_the_service_asks_for_one_and_where_to_put_it(self):
        for token in (None, "", "  "):
            with AServiceThatAsksForAToken() as service:
                run, seed = self.declare(f"{service.address}/manifest", token)

            self.assert_refused(run, seed, "asks for a token: set VOS_SERVICE_TOKEN to one addressed to that service")
            self.assertEqual(service.authorizations, [None])

    def test_a_refused_token_is_reported_and_never_written_out(self):
        with AServiceThatAsksForAToken() as service:
            run, seed = self.declare(f"{service.address}/manifest", token="another-token")

        self.assert_refused(run, seed, "refused the token in VOS_SERVICE_TOKEN")
        self.assertNotIn("another-token", run.stdout + run.stderr)

    def test_the_token_does_not_follow_a_redirect_to_another_service(self):
        with AServiceThatAsksForAToken() as other:
            with AServiceThatAsksForAToken(moved_to=f"{other.address}/manifest") as service:
                run, _ = self.declare(f"{service.address}/moved", token="the-token")

        self.assertEqual(service.authorizations, ["Bearer the-token"])
        self.assertEqual(other.authorizations, [None])
        self.assertEqual(run.returncode, 2, run.stdout + run.stderr)


if __name__ == "__main__":
    unittest.main()
