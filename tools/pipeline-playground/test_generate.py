"""The playground generator's ids and the roles its archetypes and predicates play. --namespace gives the
same pipelines different ids per model, so two seeds can load into one broker; with no namespace the
standalone fragment keeps its shared ids; a merge matches the built-in predicates against a target by name
and a Thing playing a role by what the target's role Thing binds, so a target that renamed one keeps its
own.
"""
import unittest
from unittest import mock

import catalog
import generate as G


def build_with_namespace(name):
    G.set_namespace(name)
    try:
        return G.build()
    finally:
        G.set_namespace(None)  # never leak the namespace into another test


def bound_by(things, relationships, word):
    """The Things the role Thing for `word` binds, read the way the editor and the orchestrator read them."""
    binds = {t["Id"] for t in things if t["Name"] == "binds"}
    return [r["Target"] for r in relationships
            if r["Subject"] == G.role_id(word) and r["Predicate"] in binds]


def bound_in_seed(seed, word):
    return bound_by(seed["Things"], seed["Relationships"], word)


def value(properties, name):
    entry = (properties or {}).get(name)
    return entry["value"] if isinstance(entry, dict) else ""


def seed_binding_run_stopping_without_the_orchestrator():
    return {"Name": "Target",
            "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                       {"Id": "target-has", "Name": "has", "Properties": {}},
                       {"Id": G.role_id("runStopping"), "Name": "RunStopping", "Properties": {}},
                       {"Id": "target-stops", "Name": "halts", "Properties": {}},
                       {"Id": "target-orchestrator", "Name": "runsPipeline service", "Properties": {}}],
            "Relationships": [{"Id": "target-binding", "Name": "", "Subject": G.role_id("runStopping"),
                               "Predicate": "target-binds", "Target": "target-stops", "Properties": {}},
                              {"Id": "target-holds", "Name": "", "Subject": "target-stops",
                               "Predicate": "target-has", "Target": "target-orchestrator", "Properties": {}}]}


EVERY_ROLE = (set(G.ARCHETYPE_ROLE.values()) | set(G.PREDICATE_ROLE.values()) | set(G.ROOT_ROLE.values())
              | set(G.TRIGGER_ROLE.values()) | set(G.RESULT_ROLE.values())
              | {G.ERROR_PORT_ROLE, G.STOPPING_CONNECTION_ROLE, G.ORCHESTRATOR_ROLE, G.DAEMON_RUN_MODE_ROLE})
SHARED_BY_EVERY_MODEL = {G.role_id(word) for word in EVERY_ROLE | {"role"}} | set(G.SITE_TEMPLATE_ID.values())


class NamespaceTests(unittest.TestCase):
    def test_two_namespaces_share_no_thing_ids_but_the_role_things_and_the_site_template_things(self):
        alpha = build_with_namespace("Alpha")
        beta = build_with_namespace("Beta")
        self.assertTrue(alpha.things and beta.things)
        self.assertEqual(set(alpha.things) & set(beta.things), SHARED_BY_EVERY_MODEL,
                         "namespaced builds share only the role Things, Role and the site template's Things, which every model declares alike")

    def test_same_namespace_is_stable(self):
        first = build_with_namespace("Alpha")
        second = build_with_namespace("Alpha")
        self.assertEqual(set(first.things), set(second.things))
        self.assertEqual(set(first.rels), set(second.rels))

    def test_namespaced_ids_differ_from_the_default_root(self):
        G.set_namespace(None)
        default = G.build()
        namespaced = build_with_namespace("Alpha")
        self.assertEqual(set(default.things) & set(namespaced.things), SHARED_BY_EVERY_MODEL)

    def test_merge_reconciles_shared_vocabulary_by_name_regardless_of_namespace(self):
        # A target that already has `is` keeps its own id; the namespaced kit's `is` reconciles onto it
        # rather than adding a second `is`.
        seed = {"Name": "Target",
                "Things": [{"Id": "target-is", "Name": "is", "Properties": {}}],
                "Relationships": []}
        G.set_namespace("Alpha")
        try:
            kit = G.build()
            G.merge_into(kit, seed)
        finally:
            G.set_namespace(None)
        is_things = [t for t in seed["Things"] if t["Name"] == "is"]
        self.assertEqual(len(is_things), 1)
        self.assertEqual(is_things[0]["Id"], "target-is")


JOINING_ROLES = ("holdsBox", "holdsPort", "callsThrough", "runsOn", "holdsWire", "holdsPath", "holdsRun", "holdsNodeRun",
                 "holdsAttempt", "holdsMessage", "runOf", "nodeRunOf")


def seed_joining_everything_along_one_predicate():
    return {"Name": "Target",
            "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                       {"Id": "target-joins", "Name": "joins", "Properties": {}},
                       *({"Id": G.role_id(word), "Name": word, "Properties": {}} for word in JOINING_ROLES)],
            "Relationships": [{"Id": f"target-{word}", "Name": "", "Subject": G.role_id(word), "Predicate": "target-binds",
                               "Target": "target-joins", "Properties": {}} for word in JOINING_ROLES]}


class JoiningRoleTests(unittest.TestCase):
    """A pipeline's parts and a run's records are joined along what each joining role binds."""

    def setUp(self):
        G.set_namespace(None)

    def test_each_joining_role_binds_a_predicate_of_its_own_and_none_is_named_has_or_of(self):
        kit = G.build()
        things, rels = list(kit.things.values()), list(kit.rels.values())
        bound = [tid for word in JOINING_ROLES for tid in bound_by(things, rels, word)]

        self.assertEqual(len(bound), len(JOINING_ROLES))
        self.assertEqual(len(set(bound)), len(JOINING_ROLES))
        self.assertTrue(set(bound) <= kit.predicates)
        self.assertEqual([t["Name"] for t in things if t["Name"] in ("has", "of")], [])

    def test_a_merge_joins_everything_along_the_one_predicate_the_targets_roles_all_bind_and_writes_each_join_once(self):
        seed = seed_joining_everything_along_one_predicate()
        G.merge_into(G.build(), seed)

        for word in JOINING_ROLES:
            self.assertEqual(bound_in_seed(seed, word), ["target-joins"], word)
        kit_names = {kit_name for kit_name, word in G.PREDICATE_ROLE.items() if word in JOINING_ROLES}
        roles = {G.role_id(word) for word in JOINING_ROLES}
        self.assertEqual([t["Name"] for t in seed["Things"] if t["Name"] in kit_names and t["Id"] not in roles], [])
        joins = [(r["Subject"], r["Predicate"], r["Target"]) for r in seed["Relationships"]]
        self.assertEqual(len(joins), len(set(joins)))
        run = CatalystVocabularyTests.validate(seed)
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)

    def test_a_second_merge_into_such_a_target_adds_nothing(self):
        seed = seed_joining_everything_along_one_predicate()
        G.merge_into(G.build(), seed)

        self.assertEqual(G.merge_into(G.build(), seed), (0, 0))

    def test_a_target_binding_no_joining_role_gets_the_playgrounds_own_predicates_beside_its_has(self):
        seed = {"Name": "Target", "Things": [{"Id": "target-has", "Name": "has", "Properties": {}}], "Relationships": []}
        G.merge_into(G.build(), seed)

        self.assertEqual([word for word in JOINING_ROLES if "target-has" in bound_in_seed(seed, word)], [])
        self.assertEqual([r for r in seed["Relationships"] if r["Predicate"] == "target-has"], [])

    def test_each_seeded_run_reaches_its_pipeline_and_each_node_run_its_node_by_relationship_alone(self):
        seed = G.as_fragment(G.build())
        [is_] = [t["Id"] for t in seed["Things"] if t["Name"] == "is"]

        def instances(word):
            kinds = bound_in_seed(seed, word)
            return {r["Subject"] for r in seed["Relationships"] if r["Predicate"] == is_ and r["Target"] in kinds}

        runs, node_runs = instances("pipelineRun"), instances("nodeRun")
        self.assertGreater(len(node_runs), 0)
        held = [node_run for run in runs for node_run in related_along(seed, run, "holdsNodeRun")]
        self.assertEqual(sorted(held), sorted(node_runs))
        for run in runs:
            [pipeline] = related_along(seed, run, "runOf")
            for node_run in related_along(seed, run, "holdsNodeRun"):
                [node] = related_along(seed, node_run, "nodeRunOf")
                self.assertIn(node, related_along(seed, pipeline, "holdsBox"))
        self.assertEqual([t["Name"] for t in seed["Things"] if {"nodeId", "pipelineId"} & set(t.get("Properties") or {})], [])


class RoleBindingTests(unittest.TestCase):
    """What the editor and the orchestrator read: a role Thing binds what plays it, and a merge finds the
    target's archetype through that binding rather than by the name this generator happens to use."""

    def test_every_role_binds_one_thing_and_nothing_carries_a_mark(self):
        kit = G.build()
        things, rels = list(kit.things.values()), list(kit.rels.values())
        for word in EVERY_ROLE:
            self.assertEqual(len(bound_by(things, rels, word)), 1, word)
            self.assertEqual(kit.things[G.role_id(word)]["Name"], word[0].upper() + word[1:])
        self.assertEqual([(t["Name"], name) for t in things for name in t["Properties"] if name.startswith("__Is")], [])

    def test_the_wire_predicate_is_bound_by_its_role_and_is_a_predicate_not_a_wire(self):
        kit = G.build()
        things, rels = list(kit.things.values()), list(kit.rels.values())
        [carries] = bound_by(things, rels, "wirePredicate")
        is_ids = {t["Id"] for t in things if t["Name"] == "is"}
        kinds = {r["Target"] for r in rels if r["Subject"] == carries and r["Predicate"] in is_ids}
        [predicate_root] = bound_by(things, rels, "predicate")
        self.assertEqual(kit.things[carries]["Name"], "carries")
        self.assertEqual(kinds, {predicate_root}, "carries is a Predicate and nothing else, not a kind of wire")

    def test_no_thing_is_a_kind_one_of_its_other_kinds_already_is(self):
        kit = G.build()
        is_ids = {t["Id"] for t in kit.things.values() if t["Name"] == "is"}
        kinds_of = {}
        for r in kit.rels.values():
            if r["Predicate"] in is_ids:
                kinds_of.setdefault(r["Subject"], set()).add(r["Target"])

        def reached_from(start):
            reached, waiting = set(), list(kinds_of.get(start, ()))
            while waiting:
                kind = waiting.pop()
                if kind not in reached:
                    reached.add(kind)
                    waiting.extend(kinds_of.get(kind, ()))
            return reached

        implied = [(kit.things[thing]["Name"], kit.things[kind]["Name"])
                   for thing, kinds in kinds_of.items() for kind in kinds
                   if any(kind in reached_from(other) for other in kinds - {kind})]
        self.assertEqual(implied, [], "a Thing names only its nearest kinds")

    def test_every_role_thing_is_role_and_role_is_configuration(self):
        kit = G.build()
        things, rels = list(kit.things.values()), list(kit.rels.values())
        is_ids = {t["Id"] for t in things if t["Name"] == "is"}
        role = kit.things[G.role_id("role")]
        self.assertEqual((role["Name"], role.get("IsArchetype")), ("Role", True))
        for word in EVERY_ROLE:
            self.assertTrue(any(r["Subject"] == G.role_id(word) and r["Predicate"] in is_ids and r["Target"] == role["Id"]
                                for r in rels), word)
        [configuration] = bound_by(things, rels, "configuration")
        self.assertTrue(any(r["Subject"] == role["Id"] and r["Predicate"] in is_ids and r["Target"] == configuration
                            for r in rels))

    def test_each_trigger_is_the_thing_its_role_binds(self):
        kit = G.build()
        things, rels = list(kit.things.values()), list(kit.rels.values())
        for trigger, word in G.TRIGGER_ROLE.items():
            [bound] = bound_by(things, rels, word)
            self.assertEqual(kit.things[bound]["Name"], trigger)

    def test_merge_keeps_the_targets_own_role_archetype(self):
        target_role = {"Id": G.role_id("role"), "Name": "the target's Role", "IsArchetype": True, "Properties": {}}
        seed = {"Name": "Target", "Things": [dict(target_role)], "Relationships": []}
        G.merge_into(G.build(), seed)

        self.assertEqual([t for t in seed["Things"] if t["Id"] == G.role_id("role")], [target_role])

    def test_merge_never_takes_a_role_for_a_thing_that_shares_its_name(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-is", "Name": "is", "Properties": {}},
                           {"Id": G.role_id("role"), "Name": "Role", "IsArchetype": True, "Properties": {}},
                           {"Id": G.role_id("cadence"), "Name": "Cadence", "Properties": {}}],
                "Relationships": [{"Id": "cadence-is-role", "Name": "", "Subject": G.role_id("cadence"),
                                   "Predicate": "target-is", "Target": G.role_id("role"), "Properties": {}}]}
        G.merge_into(G.build(), seed)

        [cadence] = bound_in_seed(seed, "cadence")
        self.assertNotEqual(cadence, G.role_id("cadence"))

    def test_a_role_thing_has_the_standard_identifier_of_its_word(self):
        self.assertEqual(G.role_id("pipeline"), "f8bc9986-6eef-54d9-9940-4aca2497109b")

    def test_merge_reuses_a_renamed_archetype_the_target_binds(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                           {"Id": G.role_id("pipeline"), "Name": "the target's pipeline role", "Properties": {}},
                           {"Id": "target-pipeline", "Name": "Workflow", "Properties": {}}],
                "Relationships": [{"Id": "target-binding", "Name": "", "Subject": G.role_id("pipeline"),
                                   "Predicate": "target-binds", "Target": "target-pipeline", "Properties": {}}]}
        G.merge_into(G.build(), seed)

        self.assertEqual(bound_in_seed(seed, "pipeline"), ["target-pipeline"])
        self.assertEqual([t["Name"] for t in seed["Things"] if t["Id"] == G.role_id("pipeline")],
                         ["the target's pipeline role"])
        self.assertEqual([t for t in seed["Things"] if t["Name"] == "Pipeline"], [])
        self.assertTrue(any(r["Target"] == "target-pipeline" for r in seed["Relationships"]
                            if r["Id"] != "target-binding"),
                        "the playground's pipelines must `is` the target's own archetype")

    def test_merging_twice_leaves_one_binding_per_role_and_adds_nothing(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        G.merge_into(G.build(), seed)
        after_first = (len(seed["Things"]), len(seed["Relationships"]))
        G.merge_into(G.build(), seed)

        self.assertEqual((len(seed["Things"]), len(seed["Relationships"])), after_first)
        for word in EVERY_ROLE:
            self.assertEqual(len(bound_in_seed(seed, word)), 1, f"the {word} role must bind exactly one Thing")

    def test_remove_leaves_the_target_its_role_things_and_what_they_bind(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        G.merge_into(G.build(), seed)
        G.remove_from(G.build(), seed)

        for word in EVERY_ROLE:
            self.assertEqual(len(bound_in_seed(seed, word)), 1, word)

    def test_merge_keeps_the_ports_of_a_stop_kind_the_target_binds_and_adds_none_of_its_own(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                           {"Id": "target-has", "Name": "has", "Properties": {}},
                           {"Id": G.role_id("holdsPort"), "Name": "HoldsPort", "Properties": {}},
                           {"Id": G.role_id("pipelineStop"), "Name": "PipelineStop", "Properties": {}},
                           {"Id": "target-stop", "Name": "Halt", "IsArchetype": True, "Properties": {}},
                           {"Id": "target-things", "Name": "Halt things", "Properties": {}}],
                "Relationships": [{"Id": "target-binding", "Name": "", "Subject": G.role_id("pipelineStop"),
                                   "Predicate": "target-binds", "Target": "target-stop", "Properties": {}},
                                  {"Id": "target-port-binding", "Name": "", "Subject": G.role_id("holdsPort"),
                                   "Predicate": "target-binds", "Target": "target-has", "Properties": {}},
                                  {"Id": "target-holds", "Name": "", "Subject": "target-stop",
                                   "Predicate": "target-has", "Target": "target-things", "Properties": {}}]}
        G.merge_into(G.build(), seed)

        held = [r["Target"] for r in seed["Relationships"] if r["Subject"] == "target-stop" and r["Predicate"] == "target-has"]
        self.assertEqual(held, ["target-things"])

    def test_a_merge_into_a_target_binding_run_stopping_without_the_orchestrator_role_is_refused_naming_both(self):
        import copy
        seed = seed_binding_run_stopping_without_the_orchestrator()
        held = copy.deepcopy(seed)

        with self.assertRaises(ValueError) as refused:
            G.merge_into(G.build(), seed)

        self.assertIn("runStopping", str(refused.exception))
        self.assertIn("orchestrator", str(refused.exception))
        self.assertEqual(seed, held)

    def test_the_generator_refuses_such_a_target_naming_both_roles_and_leaves_the_seed_as_it_was(self):
        import os, subprocess, sys, tempfile
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "Target.seed.json")
            G.dump_seed(seed_binding_run_stopping_without_the_orchestrator(), path)
            with open(path, encoding="utf-8") as written:
                held = written.read()

            run = subprocess.run([sys.executable, "-I", os.path.join(os.path.dirname(os.path.abspath(__file__)), "generate.py"),
                                  "--into", path, "--no-backup"], capture_output=True, text=True)

            self.assertEqual(run.returncode, 2, run.stdout + run.stderr)
            self.assertIn("runStopping", run.stderr)
            self.assertIn("orchestrator", run.stderr)
            with open(path, encoding="utf-8") as written:
                self.assertEqual(written.read(), held)

    def test_remove_leaves_the_stop_kind_its_ports(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        G.merge_into(G.build(), seed)
        G.remove_from(G.build(), seed)

        [stop_kind] = bound_in_seed(seed, "pipelineStop")
        self.assertEqual(len(related_along(seed, stop_kind, "holdsPort")), 3)

    def test_merge_binds_an_archetype_the_target_holds_by_name_but_never_bound(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-pipeline", "Name": "Pipeline", "Properties": {}}],
                "Relationships": []}
        G.merge_into(G.build(), seed)

        self.assertEqual(bound_in_seed(seed, "pipeline"), ["target-pipeline"])


class PortLookupTests(unittest.TestCase):
    def test_a_node_s_own_port_wins_over_its_service_s_port_of_the_same_name_and_direction(self):
        port_ids = {("node", "accept", "out"): "node.out.accept", ("service", "accept", "out"): "service.out.accept",
                    ("service", "in", "in"): "service.in.in"}

        self.assertEqual(G.port_of(port_ids, "node", "service", "accept", "out"), "node.out.accept")
        self.assertEqual(G.port_of(port_ids, "node", "service", "in", "in"), "service.in.in")


class CatalystVocabularyTests(unittest.TestCase):
    """The rails of the Pipeline page read external systems, kinds of message and what a boundary node
    stands for through the roles that bind them, so the kit declares each once and relates through the
    predicates those roles bind."""

    def setUp(self):
        G.set_namespace(None)
        self.kit = G.build()

    def bound(self, word):
        return bound_by(list(self.kit.things.values()), list(self.kit.rels.values()), word)

    def test_a_predicate_playing_a_role_reconciles_onto_a_target_that_holds_it_by_name(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-stands-for", "Name": "standsFor", "Properties": {}}],
                "Relationships": []}
        G.merge_into(self.kit, seed)
        stands_for = [t for t in seed["Things"] if t["Name"] == "standsFor"]
        self.assertEqual([t["Id"] for t in stands_for], ["target-stands-for"])
        self.assertEqual(bound_in_seed(seed, "standsFor"), ["target-stands-for"])

    def test_every_sent_kind_arrives_at_an_http_connection_and_every_told_kind_is_a_kind(self):
        [sends] = self.bound("sends")
        [told] = self.bound("told")
        [arrives_at] = self.bound("arrivesAt")
        [kind_archetype] = self.bound("messageKind")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        rels = list(self.kit.rels.values())
        kinds = {r["Subject"] for r in rels if r["Predicate"] == is_ and r["Target"] == kind_archetype}
        sent = [r["Target"] for r in rels if r["Predicate"] == sends]
        told_kinds = [r["Target"] for r in rels if r["Predicate"] == told]
        self.assertTrue(sent and told_kinds)
        self.assertTrue(set(sent + told_kinds) <= kinds)
        for kind in sent:
            connections = [r["Target"] for r in rels if r["Subject"] == kind and r["Predicate"] == arrives_at]
            self.assertEqual(len(connections), 1, self.kit.things[kind]["Name"])
            self.assertIn("Subdomain", self.kit.things[connections[0]]["Properties"])

    def triggers_of(self, connection):
        [triggered_by] = self.bound("trigger")
        return [self.kit.things[r["Target"]]["Name"] for r in self.kit.rels.values()
                if r["Subject"] == connection and r["Predicate"] == triggered_by]

    def told_through(self):
        [told_through] = self.bound("toldThrough")
        return {r["Subject"]: r["Target"] for r in self.kit.rels.values() if r["Predicate"] == told_through}

    def test_every_service_connection_is_reached_over_http(self):
        [connection_archetype] = self.bound("connection")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        connections = {r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == connection_archetype}
        notified = {r["Target"] for r in self.kit.rels.values() if r["Predicate"] in self.bound("notifiedConnection")}
        for connection in connections - notified:
            self.assertEqual(self.triggers_of(connection), ["http"], self.kit.things[connection]["Name"])

    def notified_connection_of(self, predicate):
        [notifies] = self.bound("notifiedConnection")
        [connection] = [r["Target"] for r in self.kit.rels.values() if r["Subject"] == predicate and r["Predicate"] == notifies]
        return connection

    def test_a_system_that_is_told_names_a_predicate_whose_connection_is_written_along_and_bound_to_a_service(self):
        [told] = self.bound("told")
        told_systems = {r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == told}
        through = self.told_through()
        self.assertEqual(set(through), told_systems)
        for system, predicate in through.items():
            connection = self.notified_connection_of(predicate)
            self.assertEqual(self.triggers_of(connection), ["graph"], self.kit.things[system]["Name"])
            self.assertEqual(len(self.connected_along(connection, "runsOn")), 1, self.kit.things[system]["Name"])

    def test_stops_is_a_predicate_that_names_a_connection_and_is_no_connection(self):
        [connection_archetype] = self.bound("connection")
        [predicate_root] = self.bound("predicate")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        [stops] = self.bound("runStopping")
        connection = self.notified_connection_of(stops)
        self.assertEqual(self.kit.things[connection]["Name"], "stops connection")
        self.assertIn((connection, is_, connection_archetype), self.kit.rels)
        self.assertIn((stops, is_, predicate_root), self.kit.rels)
        self.assertNotIn((stops, is_, connection_archetype), self.kit.rels)
        self.assertEqual(self.triggers_of(stops), [])
        self.assertEqual(self.connected_along(stops, "runsOn"), [])

    def test_each_told_through_predicate_is_a_predicate_that_names_its_connection_and_is_no_connection(self):
        [connection_archetype] = self.bound("connection")
        [predicate_root] = self.bound("predicate")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        for predicate in self.told_through().values():
            name, connection = self.kit.things[predicate]["Name"], self.notified_connection_of(predicate)
            self.assertEqual(self.kit.things[connection]["Name"], f"{name} connection")
            self.assertIn((predicate, is_, predicate_root), self.kit.rels, name)
            self.assertNotIn((predicate, is_, connection_archetype), self.kit.rels, name)
            self.assertEqual(self.triggers_of(predicate), [], name)
            self.assertEqual(self.connected_along(predicate, "runsOn"), [], name)

    def test_merge_adds_no_connection_for_a_stopping_predicate_the_target_binds(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                           {"Id": G.role_id("runStopping"), "Name": "RunStopping", "Properties": {}},
                           {"Id": "target-stops", "Name": "halts", "Properties": {}},
                           {"Id": G.role_id("orchestrator"), "Name": "Orchestrator", "Properties": {}},
                           {"Id": "target-runner", "Name": "runner", "IsArchetype": True, "Properties": {}}],
                "Relationships": [{"Id": "target-binding", "Name": "", "Subject": G.role_id("runStopping"),
                                   "Predicate": "target-binds", "Target": "target-stops", "Properties": {}},
                                  {"Id": "target-orchestrator-binding", "Name": "", "Subject": G.role_id("orchestrator"),
                                   "Predicate": "target-binds", "Target": "target-runner", "Properties": {}}]}
        G.merge_into(self.kit, seed)

        self.assertEqual([t for t in seed["Things"] if t["Name"] == "stops connection"], [])
        notifies = bound_in_seed(seed, "notifiedConnection")
        self.assertEqual([r for r in seed["Relationships"] if r["Subject"] == "target-stops" and r["Predicate"] in notifies], [])

    def test_a_node_binding_inputs_to_run_parameters_spells_the_property_in_full(self):
        bound = [t for t in self.kit.things.values() if value(t.get("Properties"), "parameterBindings")]
        self.assertGreater(len(bound), 0)
        self.assertEqual([t for t in self.kit.things.values() if value(t.get("Properties"), "paramBindings")], [])

    def choices_held_by(self, holder):
        return set(self.connected_along(holder, "holdsPath")) & set(self.bound_instances("decisionPath"))

    def test_the_decide_node_holds_its_choices_and_each_wire_from_it_is_taken_on_one(self):
        decide = G.stable_id(G._TAG, "node", "Branching Decision", "decide")
        choices = {self.kit.things[c]["Name"]: c for c in self.choices_held_by(decide)}
        self.assertEqual(set(choices), {"accept", "refuse"})
        self.assertEqual(self.choices_held_by(G.stable_id(G._TAG, "service", "decide")), set())
        from_decide = self.wires_from(decide)
        self.assertEqual(sorted(self.kit.things[taken]["Name"] for wire in from_decide for taken in self.connected_along(wire, "takenOn")),
                         ["accept", "refuse"])

    def test_accept_is_taken_by_a_rule_comparing_the_chosen_strategy_with_two_offered_ones_and_refuse_by_none(self):
        decide = G.stable_id(G._TAG, "node", "Branching Decision", "decide")
        choices = {self.kit.things[c]["Name"]: c for c in self.choices_held_by(decide)}
        self.assertEqual(value(self.kit.things[choices["accept"]]["Properties"], "when"), "inputs.strategy.id in $things.id")
        self.assertEqual(value(self.kit.things[choices["refuse"]]["Properties"], "when"), "")
        self.assertEqual(sorted(self.kit.things[t]["Name"] for t in self.connected_along(choices["accept"], "comparesWith")),
                         ["CheapestFirst", "NearestFirst"])
        self.assertEqual(self.connected_along(choices["refuse"], "comparesWith"), [])

    def test_the_strategy_port_offers_three_things_and_the_node_chose_one_of_them(self):
        [offers] = self.bound("choice")
        port = G.stable_id(G._TAG, "port", "decide", "strategy", "in")
        decide = G.stable_id(G._TAG, "node", "Branching Decision", "decide")
        offered = {r["Target"] for r in self.kit.rels.values() if r["Subject"] == port and r["Predicate"] == offers}
        chosen = {r["Target"] for r in self.kit.rels.values() if r["Subject"] == decide and r["Predicate"] == offers}
        self.assertEqual({self.kit.things[t]["Name"] for t in offered}, {"NearestFirst", "CheapestFirst", "SoonestFirst"})
        self.assertEqual({self.kit.things[t]["Name"] for t in chosen}, {"CheapestFirst"})
        self.assertTrue(chosen <= offered)

    def wires(self):
        [holds_wire] = self.bound("holdsWire")
        held = {r["Target"] for r in self.kit.rels.values() if r["Predicate"] == holds_wire}
        return [wire for wire in self.bound_instances("pipelineWire") if wire in held]

    def wires_from(self, node):
        wires = set(self.wires())
        return [wire for wire in self.connected_along(node, "holdsWire") if wire in wires]

    def connected(self, wire, word):
        [connector] = self.bound(word)
        return [r["Target"] for r in self.kit.rels.values() if r["Subject"] == wire and r["Predicate"] == connector]

    def test_every_wire_relates_to_one_out_port_and_one_in_port_and_names_neither(self):
        wires = self.wires()
        self.assertGreater(len(wires), 0)
        for wire in wires:
            [out_port] = self.connected(wire, "inputConnector")
            [in_port] = self.connected(wire, "outputConnector")
            self.assertEqual(value(self.kit.things[out_port]["Properties"], "direction"), "out")
            self.assertEqual(value(self.kit.things[in_port]["Properties"], "direction"), "in")
            properties = self.kit.things[wire]["Properties"]
            self.assertNotIn("fromPort", properties)
            self.assertNotIn("toPort", properties)
            self.assertEqual(set(properties), {"fromPath", "toPath", "listTransform", "itemTransform"})

    def test_every_wire_is_taken_on_a_result_or_a_decision_path(self):
        [is_] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "is"]
        [path_archetype] = self.bound("decisionPath")
        paths = {r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == path_archetype}
        takeable = set(self.bound("success") + self.bound("fail")) | paths
        for wire in self.wires():
            taken = self.connected_along(wire, "takenOn")
            self.assertTrue(taken, f"{self.kit.things[wire]['Name']} is taken on nothing")
            self.assertLessEqual(set(taken), takeable)

    def test_every_pipeline_ends_at_one_output_node_that_each_of_its_nodes_reaches(self):
        [holds_wire] = self.bound("holdsWire")
        [is_] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "is"]
        [output_archetype] = self.bound("pipelineOutput")
        [carries] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "carries"]
        for pipeline in self.bound_instances("pipeline"):
            nodes = set(self.connected_along(pipeline, "holdsBox"))
            ends = {n for n in nodes if any(r["Subject"] == n and r["Predicate"] == is_ and r["Target"] == output_archetype for r in self.kit.rels.values())}
            name = self.kit.things[pipeline]["Name"]
            self.assertEqual(len(ends), 1, f"{name} has {len(ends)} Output nodes")
            feeds = {}
            for wire in self.wires():
                source = next(r["Subject"] for r in self.kit.rels.values() if r["Target"] == wire and r["Predicate"] == holds_wire)
                target = next(r["Target"] for r in self.kit.rels.values() if r["Subject"] == wire and r["Predicate"] == carries)
                feeds.setdefault(target, set()).add(source)
            reaching, frontier = set(ends), list(ends)
            while frontier:
                for source in feeds.get(frontier.pop(), ()):
                    if source not in reaching:
                        reaching.add(source)
                        frontier.append(source)
            self.assertEqual(nodes - reaching, set(), f"in {name} these cannot reach the Output node")

    def connected_along(self, wire, word):
        [predicate] = self.bound(word)
        return [r["Target"] for r in self.kit.rels.values() if r["Subject"] == wire and r["Predicate"] == predicate]

    def bound_instances(self, word):
        [archetype] = self.bound(word)
        [is_] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "is"]
        return [r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == archetype]

    def test_two_wires_between_the_same_two_ports_placing_at_different_paths_are_two_wire_things(self):
        extra = {"from": "a", "fromPort": "echo", "to": "merge", "toPort": "in", "toPath": "copy"}
        pipelines = [{**pipe, "wires": pipe["wires"] + [extra]} if pipe["name"] == "Field Merge" else pipe
                     for pipe in G.PIPELINES]
        with mock.patch.object(G, "PIPELINES", pipelines):
            kit = G.build()

        source = G.stable_id(G._TAG, "node", "Field Merge", "a")
        named = f"{kit.things[source]['Name']}.echo to {kit.things[G.stable_id(G._TAG, 'node', 'Field Merge', 'merge')]['Name']}.in"
        placed = sorted(value(t["Properties"], "toPath") for t in kit.things.values() if t["Name"] == named)
        self.assertEqual(placed, ["copy", "greeting"])

    def test_no_wire_is_drawn_as_a_relationship_between_two_nodes(self):
        [wire_archetype] = self.bound("pipelineWire")
        is_ = next(tid for tid, t in self.kit.things.items() if t["Name"] == "is")
        carrying = {r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == wire_archetype}
        nodes = {G.stable_id(G._TAG, "node", pipe["name"], node["key"]) for pipe in G.PIPELINES for node in pipe["nodes"]}
        self.assertEqual([r["Name"] for r in self.kit.rels.values() if r["Predicate"] in carrying and r["Subject"] in nodes], [])

    def test_the_text_studio_wire_from_uppercase_takes_its_value_from_the_out_port_named_like_its_in_port(self):
        upper = G.stable_id(G._TAG, "node", "Text Studio", "upper")
        [wire] = self.wires_from(upper)
        self.assertEqual(self.connected(wire, "inputConnector"), [G.stable_id(G._TAG, "port", "uppercase", "text", "out")])
        self.assertEqual(self.connected(wire, "outputConnector"), [G.stable_id(G._TAG, "port", "reverse", "text", "in")])

    def test_the_fragment_validator_refuses_a_wire_taking_its_value_from_an_in_port(self):
        [connector] = self.bound("inputConnector")
        fragment = G.as_fragment(self.kit)
        upper_out = G.stable_id(G._TAG, "port", "uppercase", "text", "out")
        upper_in = G.stable_id(G._TAG, "port", "uppercase", "text", "in")
        for r in fragment["Relationships"]:
            if r["Predicate"] == connector and r["Target"] == upper_out:
                r["Target"] = upper_in

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Text Studio] the wire from 'Uppercase' to 'Reverse' takes its value from 'uppercase.in.text', "
                      "which is not an out port of 'Uppercase'", run.stdout)

    def test_the_fragment_validator_refuses_a_wire_with_two_input_connectors(self):
        [connector] = self.bound("inputConnector")
        fragment = G.as_fragment(self.kit)
        upper = G.stable_id(G._TAG, "node", "Text Studio", "upper")
        [wire] = self.wires_from(upper)
        fragment["Relationships"].append({"Id": "second-input-connector", "Name": "", "Subject": wire, "Predicate": connector,
                                          "Target": G.stable_id(G._TAG, "port", "uppercase", "text", "in"), "Properties": {}})

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Text Studio] the wire from 'Uppercase' to 'Reverse' relates to 2 ports along inputConnector", run.stdout)

    def test_the_fragment_validator_refuses_a_wire_drawn_as_a_relationship_between_two_nodes(self):
        carries = next(tid for tid, t in self.kit.things.items() if t["Name"] == "carries")
        fragment = G.as_fragment(self.kit)
        upper = G.stable_id(G._TAG, "node", "Text Studio", "upper")
        reverse = G.stable_id(G._TAG, "node", "Text Studio", "rev")
        fragment["Relationships"].append({"Id": "node-to-node-wire", "Name": "", "Subject": upper, "Predicate": carries,
                                          "Target": reverse, "Properties": {}})

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Text Studio] the wire from 'Uppercase' to 'Reverse' is drawn as a relationship between the two nodes", run.stdout)

    def test_the_fragment_validator_refuses_an_output_node_standing_for_a_system(self):
        fragment = G.as_fragment(self.kit)
        [stands_for] = self.bound("standsFor")
        output = G.stable_id(G._TAG, "node", "Daily Report", "out")
        office = next(t["Id"] for t in fragment["Things"] if t["Name"] == "ReportingOffice")
        fragment["Relationships"].append({"Id": "output-stands-for", "Name": "", "Subject": output, "Predicate": stands_for,
                                          "Target": office, "Properties": {}})

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Daily Report] 'Reported' is the Output node and stands for 'ReportingOffice'; a tell node wired on to it tells a system", run.stdout)

    def test_the_fragment_validator_accepts_every_drawing(self):
        run = self.validate(G.as_fragment(self.kit))
        self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
        self.assertIn("Branching Decision", run.stdout)
        self.assertIn("Echo and Follow On", run.stdout)
        self.assertIn("Stop the Runs About Them", run.stdout)
        self.assertIn("Each Item Reshaped", run.stdout)

    def test_each_item_reshaped_carries_an_item_transform_between_two_nodes_that_run_once_per_item(self):
        wire = self.kit.things[G.stable_id(G._TAG, "wire", "Each Item Reshaped", "first", "enriched", "again", "record", "")]
        self.assertEqual(value(wire["Properties"], "itemTransform"), '{"record": $, "reshaped": true}')
        self.assertEqual(value(wire["Properties"], "listTransform"), "")
        self.assertEqual(wire["Name"], "Enrich first.enriched to Enrich again.record")

    def test_the_fragment_validator_refuses_a_stop_node_in_a_model_binding_nothing_to_requested_by(self):
        fragment = G.as_fragment(self.kit)
        fragment["Relationships"] = [r for r in fragment["Relationships"] if r["Subject"] != G.role_id("requestedBy")]

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Stop the Runs About Them] 'Stop their runs' stops runs, but the model binds nothing to the role requestedBy", run.stdout)

    def test_the_fragment_validator_refuses_a_choice_no_port_offers(self):
        [offers] = self.bound("choice")
        decide = G.stable_id(G._TAG, "node", "Branching Decision", "decide")
        fragment = G.as_fragment(self.kit)
        fragment["Things"].append({"Id": "unoffered", "Name": "At random", "Properties": {}})
        fragment["Relationships"].append({"Id": "unoffered-choice", "Name": "", "Subject": decide, "Predicate": offers,
                                          "Target": "unoffered", "Properties": {}})

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("'Decide' chose 'At random', which no in port of it offers", run.stdout)

    def test_the_fragment_validator_refuses_a_model_whose_pipeline_role_binds_nothing(self):
        fragment = G.as_fragment(self.kit)
        fragment["Relationships"] = [r for r in fragment["Relationships"] if r["Subject"] != G.role_id("pipeline")]

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("no Thing is bound to the roles: pipeline", run.stdout)

    def test_the_fragment_validator_names_each_role_a_pipelines_parts_are_joined_along_that_binds_nothing(self):
        for word in ("holdsBox", "holdsPort", "callsThrough", "runsOn", "holdsWire", "holdsPath"):
            fragment = G.as_fragment(self.kit)
            fragment["Relationships"] = [r for r in fragment["Relationships"] if r["Subject"] != G.role_id(word)]

            run = self.validate(fragment)

            self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
            self.assertIn(f"no Thing is bound to the roles: {word}\n", run.stdout)

    def test_the_fragment_validator_refuses_two_nodes_joined_along_a_predicate_named_has_that_no_role_binds(self):
        fragment = G.as_fragment(self.kit)
        fragment["Things"].append({"Id": "unbound-has", "Name": "has", "Properties": {}})
        fragment["Relationships"].append({"Id": "node-has-node", "Name": "", "Predicate": "unbound-has", "Properties": {},
                                          "Subject": G.stable_id(G._TAG, "node", "Text Studio", "upper"),
                                          "Target": G.stable_id(G._TAG, "node", "Text Studio", "rev")})

        run = self.validate(fragment)

        self.assertEqual(run.returncode, 1, run.stdout + run.stderr)
        self.assertIn("[Text Studio] the wire from 'Uppercase' to 'Reverse' is drawn as a relationship between the two nodes", run.stdout)

    @staticmethod
    def validate(fragment):
        import os, subprocess, sys, tempfile
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "fragment.seed.json")
            G.dump_seed(fragment, path)
            here = os.path.dirname(os.path.abspath(__file__))
            return subprocess.run([sys.executable, "-I", os.path.join(here, "validate_fragment.py"), path],
                                  capture_output=True, text=True)

    def test_every_drawing_is_published_so_the_model_starts_it(self):
        [pipeline_archetype] = self.bound("pipeline")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        drawings = [r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == pipeline_archetype]
        self.assertTrue(drawings)
        for drawing in drawings:
            self.assertEqual(self.kit.things[drawing]["Properties"]["published"], {"typeInfo": "vos.Boolean", "value": True})

    def test_only_the_services_known_to_write_nothing_rehearse(self):
        rehearsing = {t["Name"] for t in self.kit.things.values() if t["Properties"].get("rehearses", {}).get("value") is True}
        self.assertIn("echo service", rehearsing)
        self.assertIn("decide service", rehearsing)
        self.assertNotIn("waterReserve service", rehearsing)

    def test_the_two_pipelines_drawn_from_outside_stand_for_their_ends(self):
        [stands_for] = self.bound("standsFor")
        stood = {(self.kit.things[r["Subject"]]["Name"], self.kit.things[r["Target"]]["Name"])
                 for r in self.kit.rels.values() if r["Predicate"] == stands_for}
        self.assertEqual(stood, {("A reading batch arrives", "ReadingBatch"), ("The office is told", "ReportingOffice"),
                                 ("The hour strikes", "EveryHour"), ("Boundary I/O Echo follows", "Boundary I/O Echo")})

    def ports_held_by(self, holder):
        ports = set(self.bound_instances("port"))
        held = [self.kit.things[port]["Properties"] for port in self.connected_along(holder, "holdsPort") if port in ports]
        return sorted((value(port, "portName"), value(port, "direction")) for port in held)

    def test_a_follow_on_node_starts_the_boundary_echo_with_the_seed_echo_answered_and_passes_it_on(self):
        [follow_on] = self.bound_instances("pipelineFollowOn")
        self.assertEqual(self.kit.things[follow_on]["Name"], "Boundary I/O Echo follows")
        self.assertEqual(self.ports_held_by(follow_on), [("seed", "in"), ("seed", "out")])
        [carries] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "carries"]
        wires_out = self.wires_from(follow_on)
        [reached] = [r["Target"] for r in self.kit.rels.values() if r["Subject"] in wires_out and r["Predicate"] == carries]
        self.assertIn(reached, self.bound_instances("pipelineOutput"))

    def test_a_stop_node_takes_its_ports_from_its_kind_which_holds_things_reason_and_requested(self):
        [stop] = self.bound_instances("pipelineStop")
        [stop_kind] = self.bound("pipelineStop")
        self.assertEqual(self.kit.things[stop]["Name"], "Stop their runs")
        self.assertEqual(self.ports_held_by(stop), [])
        self.assertEqual(self.ports_held_by(stop_kind), [("reason", "in"), ("requested", "out"), ("things", "in")])

    def test_the_stop_kind_is_a_pipeline_node(self):
        [stop_kind] = self.bound("pipelineStop")
        [node_archetype] = self.bound("pipelineNode")
        [is_] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "is"]
        self.assertIn((stop_kind, is_, node_archetype), self.kit.rels)

    def test_requested_by_is_bound_so_a_stop_request_names_the_run_that_wrote_it_and_spares_it(self):
        [requested_by] = self.bound("requestedBy")
        self.assertEqual(self.kit.things[requested_by]["Name"], "requestedBy")

    def test_a_stop_request_is_a_kind_declaring_its_reason_empty_and_a_run_relates_to_the_one_that_stopped_it(self):
        [stop_request] = self.bound("stopRequest")
        self.assertTrue(self.kit.things[stop_request].get("IsArchetype"))
        self.assertEqual(self.kit.things[stop_request]["Properties"]["reason"], {"typeInfo": "vos.String", "value": ""})
        [stopped_by] = self.bound("stoppedBy")
        self.assertIn(stopped_by, self.kit.predicates)

    def test_a_stop_request_reaches_the_orchestrator_through_the_connection_its_predicate_names(self):
        [stops] = self.bound("runStopping")
        stops_connection = self.notified_connection_of(stops)
        [connection] = self.bound("connection")
        [graph] = self.bound("graphTrigger")
        [service] = self.bound("service")
        [is_] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "is"]
        [triggered_by] = self.bound("trigger")
        self.assertIn((stops_connection, is_, connection), self.kit.rels)
        self.assertIn((stops_connection, triggered_by, graph), self.kit.rels)
        [orchestrator] = self.connected_along(stops_connection, "runsOn")
        self.assertIn(service, is_ancestors(list(self.kit.things.values()), list(self.kit.rels.values()), orchestrator))
        self.assertNotIn("Subdomain", self.kit.things[stops_connection]["Properties"])

    def test_a_run_reaches_the_run_that_started_it_and_the_run_it_repeats_along_predicates_the_model_binds(self):
        [started_by] = self.bound("startingRun")
        [repeats] = self.bound("repeatedRun")
        self.assertEqual((self.kit.things[started_by]["Name"], self.kit.things[repeats]["Name"]), ("startedBy", "repeats"))
        self.assertTrue({started_by, repeats} <= self.kit.predicates)

    def test_the_daily_report_tells_the_office_through_a_tell_node_wired_on_to_an_output_node_standing_for_nothing(self):
        [stands_for] = self.bound("standsFor")
        [tell] = self.bound_instances("pipelineTell")
        self.assertEqual(self.kit.things[tell]["Name"], "The office is told")
        [carries] = [t["Id"] for t in self.kit.things.values() if t["Name"] == "carries"]
        wires_out = self.wires_from(tell)
        [reached] = [r["Target"] for r in self.kit.rels.values() if r["Subject"] in wires_out and r["Predicate"] == carries]
        self.assertIn(reached, self.bound_instances("pipelineOutput"))
        self.assertFalse([r for r in self.kit.rels.values() if r["Subject"] in self.bound_instances("pipelineOutput") and r["Predicate"] == stands_for])

    def test_the_hourly_cadence_is_a_cadence_declaring_its_interval_and_its_last_due_instant(self):
        [cadence_archetype] = self.bound("cadence")
        [is_] = [tid for tid, t in self.kit.things.items() if t["Name"] == "is"]
        [hourly] = [r["Subject"] for r in self.kit.rels.values() if r["Predicate"] == is_ and r["Target"] == cadence_archetype]
        properties = self.kit.things[hourly]["Properties"]
        self.assertEqual(properties["intervalMinutes"], {"typeInfo": "vos.Double", "value": 60.0})
        self.assertEqual(properties["lastDue"]["typeInfo"], "vos.DateTime")
        self.assertIsNone(properties["lastDue"]["value"])


def is_ancestors(things, relationships, tid):
    """Everything above a Thing through `is`, read as the platform reads it."""
    is_ids = {t["Id"] for t in things if t["Name"] == "is"}
    parents = {}
    for r in relationships:
        if r["Predicate"] in is_ids:
            parents.setdefault(r["Subject"], []).append(r["Target"])
    found, pending = set(), [tid]
    while pending:
        for parent in parents.get(pending.pop(), ()):
            if parent not in found:
                found.add(parent)
                pending.append(parent)
    return found


class ModelRootsTests(unittest.TestCase):
    """Configuration is what a model sets up, operation what then happens, and a predicate what a relationship
    runs along; a reader finds each root through its role and asks for everything below it, so every archetype
    must be under exactly one, every predicate under Predicate, and every role Thing under Configuration."""

    def setUp(self):
        G.set_namespace(None)
        self.kit = G.build()
        self.things, self.rels = list(self.kit.things.values()), list(self.kit.rels.values())
        [self.configuration] = bound_by(self.things, self.rels, "configuration")
        [self.operation] = bound_by(self.things, self.rels, "operation")
        [self.predicate] = bound_by(self.things, self.rels, "predicate")
        self.roots = {self.configuration, self.operation, self.predicate}

    def test_every_archetype_is_under_exactly_one_root(self):
        for thing in self.things:
            if not thing.get("IsArchetype") or thing["Id"] in self.roots:
                continue
            above = is_ancestors(self.things, self.rels, thing["Id"])
            self.assertEqual(len(above & self.roots), 1, thing["Name"])

    def test_every_predicate_it_relates_along_or_declares_is_under_the_predicate_root(self):
        for tid in {r["Predicate"] for r in self.rels} | self.kit.predicates:
            self.assertIn(self.predicate, is_ancestors(self.things, self.rels, tid), self.kit.things[tid]["Name"])

    def test_a_predicate_declared_for_the_orchestrator_alone_is_under_the_predicate_root_too(self):
        about = next(t["Id"] for t in self.things if t["Name"] == "about")
        self.assertNotIn(about, {r["Predicate"] for r in self.rels})
        self.assertIn(self.predicate, is_ancestors(self.things, self.rels, about))

    def test_no_predicate_is_placed_directly_under_configuration(self):
        is_ = next(t["Id"] for t in self.things if t["Name"] == "is")
        placed = {r["Subject"] for r in self.rels if r["Predicate"] == is_ and r["Target"] == self.configuration}
        self.assertEqual(sorted(self.kit.things[tid]["Name"] for tid in placed & self.kit.predicates), [])

    def test_runs_are_operation_and_the_rest_is_configuration(self):
        by_name = {t["Name"]: t["Id"] for t in self.things if t["Id"] not in self.kit.role_things}
        for operational in ("PipelineRun", "NodeRun", "SentMessage"):
            self.assertIn(self.operation, is_ancestors(self.things, self.rels, by_name[operational]), operational)
        for configured in ("Pipeline", "Service", "PlatformServiceConnection", "Strategy"):
            self.assertIn(self.configuration, is_ancestors(self.things, self.rels, by_name[configured]), configured)

    def test_every_role_thing_is_under_configuration(self):
        for tid in self.kit.role_things:
            self.assertIn(self.configuration, is_ancestors(self.things, self.rels, tid), self.kit.things[tid]["Name"])

    def test_merge_places_onto_the_roots_the_target_binds_and_adds_no_second_root(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                           {"Id": G.role_id("configuration"), "Name": "configuration role", "Properties": {}},
                           {"Id": G.role_id("operation"), "Name": "operation role", "Properties": {}},
                           {"Id": G.role_id("predicate"), "Name": "predicate role", "Properties": {}},
                           {"Id": "target-set-up", "Name": "Set-up", "IsArchetype": True, "Properties": {}},
                           {"Id": "target-doing", "Name": "Doing", "IsArchetype": True, "Properties": {}},
                           {"Id": "target-joining", "Name": "Joining", "IsArchetype": True, "Properties": {}}],
                "Relationships": [{"Id": "b1", "Name": "", "Subject": G.role_id("configuration"), "Predicate": "target-binds", "Target": "target-set-up", "Properties": {}},
                                  {"Id": "b2", "Name": "", "Subject": G.role_id("operation"), "Predicate": "target-binds", "Target": "target-doing", "Properties": {}},
                                  {"Id": "b3", "Name": "", "Subject": G.role_id("predicate"), "Predicate": "target-binds", "Target": "target-joining", "Properties": {}}]}
        G.merge_into(G.build(), seed)

        self.assertEqual([t["Name"] for t in seed["Things"] if t["Name"] in ("Configuration", "Operation", "Predicate")], [])
        [pipeline] = bound_in_seed(seed, "pipeline")
        [run] = bound_in_seed(seed, "pipelineRun")
        about = next(t["Id"] for t in seed["Things"] if t["Name"] == "about")
        self.assertIn("target-set-up", is_ancestors(seed["Things"], seed["Relationships"], pipeline))
        self.assertIn("target-doing", is_ancestors(seed["Things"], seed["Relationships"], run))
        self.assertIn("target-joining", is_ancestors(seed["Things"], seed["Relationships"], about))

    def test_merge_adds_no_is_the_targets_own_kinds_already_reach(self):
        seed = {"Name": "Target",
                "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                           {"Id": "target-is", "Name": "is", "Properties": {}},
                           {"Id": "target-has", "Name": "has", "Properties": {}},
                           {"Id": G.role_id("holdsBox"), "Name": "HoldsBox", "Properties": {}},
                           {"Id": G.role_id("predicate"), "Name": "predicate role", "Properties": {}},
                           {"Id": "target-joining", "Name": "Joining", "IsArchetype": True, "Properties": {}},
                           {"Id": "target-holding", "Name": "Holding", "IsArchetype": True, "Properties": {}}],
                "Relationships": [{"Id": "b1", "Name": "", "Subject": G.role_id("predicate"), "Predicate": "target-binds", "Target": "target-joining", "Properties": {}},
                                  {"Id": "b2", "Name": "", "Subject": G.role_id("holdsBox"), "Predicate": "target-binds", "Target": "target-has", "Properties": {}},
                                  {"Id": "i1", "Name": "", "Subject": "target-holding", "Predicate": "target-is", "Target": "target-joining", "Properties": {}},
                                  {"Id": "i2", "Name": "", "Subject": "target-has", "Predicate": "target-is", "Target": "target-holding", "Properties": {}}]}
        G.merge_into(G.build(), seed)

        def kinds_of(subject):
            return {r["Target"] for r in seed["Relationships"] if r["Subject"] == subject and r["Predicate"] == "target-is"}

        about = next(t["Id"] for t in seed["Things"] if t["Name"] == "about")
        self.assertEqual(kinds_of("target-has"), {"target-holding"})
        self.assertEqual(kinds_of(about), {"target-joining"})

    def test_remove_leaves_the_vocabulary_where_the_roots_hold_it(self):
        seed = {"Name": "Target", "Things": [], "Relationships": []}
        G.merge_into(G.build(), seed)
        G.remove_from(G.build(), seed)

        [configuration] = bound_in_seed(seed, "configuration")
        [pipeline] = bound_in_seed(seed, "pipeline")
        self.assertIn(configuration, is_ancestors(seed["Things"], seed["Relationships"], pipeline))


class EachRoleBindsOneTests(unittest.TestCase):
    """A reader takes the first Thing a role binds, so seed validation holds each role to one binding of a Thing
    under a root through the rule RoleBindsOne, which a seed written on its own declares as the site template does."""

    def setUp(self):
        G.set_namespace(None)
        self.seed = G.as_fragment(G.build())

    def roots_of(self, seed):
        return {root for word in ("configuration", "operation", "predicate") for root in bound_in_seed(seed, word)}

    def rules_named_role_binds_one(self, seed):
        return [t for t in seed["Things"] if t["Name"] == "RoleBindsOne"]

    def test_a_seed_written_alone_declares_role_binds_one_once_along_binds_reaching_the_three_roots(self):
        rules = self.rules_named_role_binds_one(self.seed)
        self.assertEqual(len(rules), 1, "RoleBindsOne is declared once")
        [rule] = rules
        for word in ("relationshipRule", "requires", "along", "arrivingAlong", "reaching"):
            self.assertEqual(len(bound_in_seed(self.seed, word)), 1, word)
        [relationship_rule] = bound_in_seed(self.seed, "relationshipRule")
        things = {t["Id"]: t for t in self.seed["Things"]}
        self.assertEqual(set(things[relationship_rule]["Properties"]), {"minimum", "maximum"})
        self.assertIn(relationship_rule, is_ancestors(self.seed["Things"], self.seed["Relationships"], rule["Id"]))
        self.assertEqual(related_along(self.seed, G.ROLE_ARCHETYPE, "requires"), [rule["Id"]])
        binds = [t["Id"] for t in self.seed["Things"] if t["Name"] == "binds"]
        self.assertEqual(related_along(self.seed, rule["Id"], "along"), binds)
        self.assertEqual(set(related_along(self.seed, rule["Id"], "reaching")), self.roots_of(self.seed))
        self.assertEqual((value(rule["Properties"], "minimum"), value(rule["Properties"], "maximum")), (1, 1))

    def test_every_role_in_a_seed_written_alone_binds_exactly_one_thing_under_a_root(self):
        things, rels = self.seed["Things"], self.seed["Relationships"]
        roots = self.roots_of(self.seed)
        names = {t["Id"]: t["Name"] for t in things}
        binds = {t["Id"] for t in things if t["Name"] == "binds"}
        for role in sorted(G._roles_in(self.seed)):
            bound = [r["Target"] for r in rels if r["Subject"] == role and r["Predicate"] in binds]
            under_a_root = [tid for tid in bound if tid in roots or roots & is_ancestors(things, rels, tid)]
            self.assertEqual(len(under_a_root), 1, f"{names[role]} binds {[names[tid] for tid in bound]}")

    def test_a_merge_declares_role_binds_one_once_whether_or_not_the_target_holds_it(self):
        without = {"Name": "Target", "Things": [], "Relationships": []}
        G.merge_into(G.build(), without)
        self.assertEqual(len(self.rules_named_role_binds_one(without)), 1, "merged into a seed without the rule")

        rule = SITE_TEMPLATE_IDENTIFIER["RoleBindsOne"]
        holding = {"Name": "Target",
                   "Things": [{"Id": "target-binds", "Name": "binds", "Properties": {}},
                              {"Id": "target-requires", "Name": "requires", "Properties": {}},
                              {"Id": G.role_id("requires"), "Name": "Requires", "Properties": {}},
                              {"Id": G.ROLE_ARCHETYPE, "Name": "Role", "IsArchetype": True, "Properties": {}},
                              {"Id": rule, "Name": "RoleBindsOne", "Properties": {}}],
                   "Relationships": [{"Id": "b1", "Name": "", "Subject": G.role_id("requires"), "Predicate": "target-binds", "Target": "target-requires", "Properties": {}},
                                     {"Id": "r1", "Name": "", "Subject": G.ROLE_ARCHETYPE, "Predicate": "target-requires", "Target": rule, "Properties": {}}]}
        G.merge_into(G.build(), holding)
        self.assertEqual([t["Id"] for t in self.rules_named_role_binds_one(holding)], [rule])
        self.assertEqual(related_along(holding, G.ROLE_ARCHETYPE, "requires"), [rule])


SITE_TEMPLATE_IDENTIFIER = {"ConnectionTrigger": "e4707266-8ff4-5a62-b377-28d10e6ce7e4",
                            "Result": "fb82a508-e401-59e1-979e-0ed7b591f879",
                            "RoleBindsOne": "6c90c6a3-a03c-546f-aa41-5ab5cd36ef6b"}


class SiteTemplateIdentifierTests(unittest.TestCase):
    """The kinds the site template declares and no role binds are found by the template's identifier, never by
    name, since a model may hold another Thing of the same name."""

    def test_a_seed_written_alone_in_any_namespace_writes_each_kind_under_the_site_template_identifier(self):
        for namespace in (None, "Alpha"):
            kit = build_with_namespace(namespace)
            for name, identifier in SITE_TEMPLATE_IDENTIFIER.items():
                self.assertEqual([tid for tid, t in kit.things.items() if t["Name"] == name], [identifier], (namespace, name))

    def test_a_merge_passes_over_a_target_thing_named_like_a_kind_under_another_identifier(self):
        others = {"target-trigger": "ConnectionTrigger", "target-result": "Result", "target-rule": "RoleBindsOne"}
        seed = {"Name": "Target", "Things": [{"Id": tid, "Name": name, "Properties": {}} for tid, name in others.items()],
                "Relationships": []}
        G.merge_into(G.build(), seed)

        held = {t["Id"] for t in seed["Things"]}
        self.assertTrue(set(SITE_TEMPLATE_IDENTIFIER.values()) <= held)
        self.assertEqual([r["Name"] for r in seed["Relationships"] if r["Subject"] in others or r["Target"] in others], [])
        [success] = bound_in_seed(seed, "success")
        self.assertIn(SITE_TEMPLATE_IDENTIFIER["Result"], is_ancestors(seed["Things"], seed["Relationships"], success))

    def test_a_merge_keeps_the_targets_own_thing_under_a_site_template_identifier(self):
        own = {"Id": SITE_TEMPLATE_IDENTIFIER["Result"], "Name": "Result", "IsArchetype": True,
               "_comment": "the target's own", "Properties": {}}
        seed = {"Name": "Target", "Things": [dict(own)], "Relationships": []}
        G.merge_into(G.build(), seed)

        self.assertEqual([t for t in seed["Things"] if t["Name"] == "Result"], [own])


def related_along(seed, subject, word):
    """The Things a Thing reaches along the predicate the role for `word` binds."""
    predicates = bound_in_seed(seed, word)
    return [r["Target"] for r in seed["Relationships"] if r["Subject"] == subject and r["Predicate"] in predicates]


def connections_at(seed, subdomain):
    return [t["Id"] for t in seed["Things"] if value(t.get("Properties"), "Subdomain") == subdomain]


class TheStandaloneSeedStartsARunTests(unittest.TestCase):
    """A seed written with --out is loaded as the only model, so it declares the orchestrator the broker
    starts and reaches under its subdomain, and the role through which the orchestrator finds itself."""

    def setUp(self):
        G.set_namespace(None)
        self.seed = G.as_fragment(G.build())
        self.things = {t["Id"]: t for t in self.seed["Things"]}

    def kinds_of(self, tid):
        return {tid} | is_ancestors(self.seed["Things"], self.seed["Relationships"], tid)

    def orchestrator_service(self):
        connections = connections_at(self.seed, "phloem")
        self.assertEqual(len(connections), 1, "one connection is reached under phloem")
        services = related_along(self.seed, connections[0], "runsOn")
        self.assertEqual(len(services), 1, "the phloem connection holds one service")
        return connections[0], services[0]

    def test_the_orchestrator_role_binds_a_kind_of_service_whose_launch_settings_name_the_program_it_runs_from(self):
        orchestrators = bound_in_seed(self.seed, "orchestrator")
        self.assertEqual(len(orchestrators), 1)
        [service_archetype] = bound_in_seed(self.seed, "service")
        self.assertIn(service_archetype, self.kinds_of(orchestrators[0]))
        [settings] = related_along(self.seed, orchestrators[0], "serviceLaunchSettings")
        self.assertTrue(value(self.things[settings]["Properties"], "ExecutablePath").endswith("vos.Service.Phloem.dll"))

    def test_every_set_of_launch_settings_is_beneath_the_kind_the_role_binds_which_is_directly_a_protected_category(self):
        [kind] = bound_in_seed(self.seed, "launchSettings")
        is_ids = {t["Id"] for t in self.seed["Things"] if t["Name"] == "is"}
        self.assertEqual([r["Target"] for r in self.seed["Relationships"] if r["Subject"] == kind and r["Predicate"] in is_ids],
                         bound_in_seed(self.seed, "protectedCategory"))
        launched = {tid: related_along(self.seed, tid, "serviceLaunchSettings") for tid in self.things}
        pointing = {tid: settings for tid, settings in launched.items() if settings}
        self.assertEqual(len(pointing), 1 + len([service for service in catalog.SERVICES if "program" in service]))
        for settings in pointing.values():
            self.assertEqual(len(settings), 1)
            self.assertIn(kind, self.kinds_of(settings[0]))

    def test_no_service_and_no_kind_of_one_states_a_program(self):
        [service_archetype] = bound_in_seed(self.seed, "service")
        self.assertEqual([thing["Name"] for tid, thing in self.things.items()
                          if service_archetype in self.kinds_of(tid) and "ExecutablePath" in thing["Properties"]], [])

    def test_the_broker_finds_an_endpoint_under_phloem_reached_over_http_started_with_the_broker_on_its_port(self):
        connection, service = self.orchestrator_service()
        self.assertEqual(related_along(self.seed, connection, "trigger"), bound_in_seed(self.seed, "httpTrigger"))
        self.assertEqual(set(bound_in_seed(self.seed, "orchestrator")) & self.kinds_of(service), set(bound_in_seed(self.seed, "orchestrator")))
        properties = self.things[service]["Properties"]
        self.assertEqual(value(properties, "ServicePort"), 7410)
        self.assertIs(value(properties, "AutoStart"), True)
        self.assertIs(value(properties, "SentItsRelationshipsAtLoad"), False)

    def test_the_orchestrator_runs_as_a_daemon(self):
        _, service = self.orchestrator_service()
        daemons = bound_in_seed(self.seed, "daemonRunMode")
        self.assertEqual(len(daemons), 1)
        run_modes = [mode for kind in self.kinds_of(service) for mode in related_along(self.seed, kind, "runMode")]
        self.assertEqual(run_modes, daemons)

    def test_the_stop_connection_holds_the_orchestrator_service(self):
        _, service = self.orchestrator_service()
        [stops] = bound_in_seed(self.seed, "runStopping")
        [stops_connection] = related_along(self.seed, stops, "notifiedConnection")
        self.assertEqual(related_along(self.seed, stops_connection, "runsOn"), [service])


def seed_binding_its_own_orchestrator():
    return {"Name": "Target", "Things": [
        {"Id": "target-binds", "Name": "binds", "Properties": {}},
        {"Id": "target-is", "Name": "is", "Properties": {}},
        {"Id": "target-has", "Name": "has", "Properties": {}},
        {"Id": G.role_id("orchestrator"), "Name": "Orchestrator", "Properties": {}},
        {"Id": "target-prototype", "Name": "Pipeline runner prototype", "IsArchetype": True, "Properties": {}},
        {"Id": "target-service", "Name": "Pipeline runner", "Properties": {}},
        {"Id": "target-connection", "Name": "Pipeline runner connection",
         "Properties": {"Subdomain": G.typed("phloem", "vos.String")}},
    ], "Relationships": [
        {"Id": "target-binding", "Name": "", "Subject": G.role_id("orchestrator"), "Predicate": "target-binds",
         "Target": "target-prototype", "Properties": {}},
        {"Id": "target-service-is", "Name": "", "Subject": "target-service", "Predicate": "target-is",
         "Target": "target-prototype", "Properties": {}},
        {"Id": "target-connection-has", "Name": "", "Subject": "target-connection", "Predicate": "target-has",
         "Target": "target-service", "Properties": {}},
    ]}


class AMergeIntoAModelBindingItsOwnOrchestratorTests(unittest.TestCase):
    def setUp(self):
        G.set_namespace(None)
        self.kit = G.build()
        self.seed = seed_binding_its_own_orchestrator()
        G.merge_into(self.kit, self.seed)

    def test_no_second_orchestrator_connection_or_kind_is_added(self):
        self.assertEqual(connections_at(self.seed, "phloem"), ["target-connection"])
        self.assertEqual(bound_in_seed(self.seed, "orchestrator"), ["target-prototype"])
        added_services = [t["Name"] for t in self.seed["Things"]
                          if "target-prototype" in is_ancestors(self.seed["Things"], self.seed["Relationships"], t["Id"])]
        self.assertEqual(added_services, ["Pipeline runner"])

    def test_the_models_own_orchestrator_is_given_no_launch_settings(self):
        self.assertEqual(related_along(self.seed, "target-prototype", "serviceLaunchSettings"), [])
        self.assertEqual([t["Name"] for t in self.seed["Things"] if "ExecutablePath" in t["Properties"]], [])

    def test_the_stop_connection_holds_the_models_own_orchestrator_service(self):
        [stops] = bound_in_seed(self.seed, "runStopping")
        [stops_connection] = related_along(self.seed, stops, "notifiedConnection")
        self.assertEqual(related_along(self.seed, stops_connection, "runsOn"), ["target-service"])


class SeedWritingTests(unittest.TestCase):
    def test_a_seed_naming_a_thing_outside_ascii_is_written_back_byte_for_byte(self):
        import json, os, tempfile
        held = ('{\n'
                '  "Name": "Gärten",\n'
                '  "Things": [\n'
                '    {"Id": "a", "Name": "Größe"}\n'
                '  ],\n'
                '  "Relationships": [\n'
                '  ]\n'
                '}\n')
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "target.seed.json")
            with open(path, "w", encoding="utf-8") as target:
                target.write(held)
            with open(path, encoding="utf-8") as target:
                G.dump_seed(json.load(target), path)
            with open(path, encoding="utf-8") as target:
                self.assertEqual(held, target.read())


VOCABULARY_KINDS = {"Service", "PlatformServiceConnection", "Strategy", "MessageKind", "ExternalSystem", "Predicate",
                    "Cadence"}
# The site template names a service kind "<name> prototype", a service "<connection> service" and a connection a
# predicate names "<predicate> connection"; every other name it gives is a single word.
NAMED_LIKE_THE_TEMPLATE = r"^[A-Za-z][A-Za-z0-9]*( prototype| service| connection)?$"


def page_languages():
    import os
    locales = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "vos.Trellis", "src", "i18n", "locales")
    return sorted(name[:-len(".ts")] for name in os.listdir(locales) if name.endswith(".ts") and name != "types.ts")


class TheVocabularyIsNamedLikeTheTemplatesTests(unittest.TestCase):
    """The kinds, services, connections and predicates the playground declares are named without spaces, as the
    templates name theirs; what a page shows for one is its wording, in every language a page is read in."""

    def setUp(self):
        G.set_namespace(None)
        self.kit = G.build()
        self.seed = G.as_fragment(self.kit)

    def vocabulary(self):
        names = {t["Id"]: t["Name"] for t in self.seed["Things"]}
        return [t for t in self.seed["Things"]
                if {names.get(kind) for kind in is_ancestors(self.seed["Things"], self.seed["Relationships"], t["Id"])}
                & VOCABULARY_KINDS]

    def test_each_name_the_playground_declares_in_its_vocabulary_is_formed_as_the_site_template_forms_its_own(self):
        import re
        self.assertEqual(sorted(t["Name"] for t in self.vocabulary() if not re.match(NAMED_LIKE_THE_TEMPLATE, t["Name"])), [])

    def test_each_service_is_named_after_its_connection(self):
        names = {t["Id"]: t["Name"] for t in self.seed["Things"]}
        for connection in (t for t in self.vocabulary() if value(t.get("Properties"), "Subdomain") not in ("", "phloem")):
            [service] = related_along(self.seed, connection["Id"], "runsOn")
            self.assertEqual(names[service], f"{connection['Name']} service")

    def test_each_vocabulary_thing_a_page_shows_carries_its_words_in_every_page_language(self):
        import json
        languages = page_languages()
        self.assertIn("en", languages)
        notifies = {t["Id"] for t in self.seed["Things"] if t["Name"] == "notifies"}
        called_on_a_write = {r["Target"] for r in self.seed["Relationships"] if r["Predicate"] in notifies}
        shown = [t for t in self.vocabulary() if t["Id"] not in self.kit.shared and t["Id"] not in called_on_a_write]
        unworded = []
        for thing in shown:
            stated = value(thing.get("Properties"), "wording")
            words = json.loads(stated) if stated else {}
            if sorted(language for language, text in words.items() if text.strip()) != languages:
                unworded.append(thing["Name"])
        self.assertEqual(sorted(unworded), [])


class TheProgramsTheBrokerStartsTests(unittest.TestCase):
    """Read from the files the tool writes."""

    RUNNABLE = {"echo": "vos.Service.CSharp.Echo", "waterReserve": "vos.Service.WaterReserve",
                "modelBridge": "vos.Service.ModelBridge"}

    def written(self, way, *arguments):
        import os, subprocess, sys, tempfile
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "Written.seed.json")
            if way == "--into":
                G.dump_seed({"Name": "Target", "Things": [], "Relationships": []}, path)
            here = os.path.dirname(os.path.abspath(__file__))
            run = subprocess.run([sys.executable, "-I", os.path.join(here, "generate.py"), way, path, "--no-backup", *arguments],
                                 capture_output=True, text=True)
            self.assertEqual(run.returncode, 0, run.stdout + run.stderr)
            return G.load_seed(path)

    @staticmethod
    def started_in(seed):
        """The port of each service of the catalog and the program its launch settings name, by the name of its connection."""
        named = {f"{service['name']} service": service["name"] for service in catalog.SERVICES}
        things = {t["Id"]: t for t in seed["Things"]}
        started = {}
        for service in (t for t in seed["Things"] if t["Name"] in named):
            launched_with = related_along(seed, service["Id"], "serviceLaunchSettings")
            if launched_with or "ServicePort" in service["Properties"]:
                program = value(things[launched_with[0]]["Properties"], "ExecutablePath") if launched_with else ""
                started[named[service["Name"]]] = (service["Properties"].get("ServicePort"), program)
        return started

    def test_in_the_stand_alone_seed_each_service_with_a_program_states_it_and_a_port_of_its_own(self):
        started = self.started_in(self.written("--out"))

        self.assertEqual({name: program.rsplit("/", 1)[-1] for name, (_, program) in started.items()},
                         {name: f"{project}.dll" for name, project in self.RUNNABLE.items()})
        ports = [port["value"] for port, _ in started.values()]
        self.assertEqual(len({*ports, G.ORCHESTRATOR_PORT}), len(ports) + 1, "each program listens on a port of its own")
        self.assertEqual({port["typeInfo"] for port, _ in started.values()}, {"vos.LongInteger"})

    def test_each_program_is_built_by_a_project_of_this_repository(self):
        import pathlib
        repository = pathlib.Path(__file__).resolve().parents[2]
        for _, program in self.started_in(self.written("--out")).values():
            project = program.rsplit("/", 1)[-1].removesuffix(".dll")
            self.assertTrue((repository / project / f"{project}.csproj").is_file(), program)

    def test_a_model_the_playground_is_merged_into_starts_none_of_them(self):
        self.assertEqual(self.started_in(self.written("--into")), {})
        self.assertEqual(self.started_in(self.written("--into", "--namespace", "Alpha")), {})

    def test_a_fragment_under_a_models_own_identifiers_starts_none_of_them(self):
        self.assertEqual(self.started_in(self.written("--out", "--namespace", "Alpha")), {})


if __name__ == "__main__":
    unittest.main()
