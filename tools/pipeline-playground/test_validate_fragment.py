import unittest

import generate as G
import validate_fragment as V


def seed(predicate_names):
    things = [{"Id": "subject", "Name": "Harvest pipeline"}, {"Id": "target", "Name": "Rain gauge node"}]
    relationships = []
    for index, name in enumerate(predicate_names):
        things.append({"Id": f"predicate-{index}", "Name": name})
        relationships.append({"Subject": "subject", "Predicate": f"predicate-{index}", "Target": "target"})
    return {"Things": things, "Relationships": relationships}


class PredicateNamesAreMatchedExactly(unittest.TestCase):
    def test_a_predicate_named_exactly_is_followed(self):
        model = V.Model(seed(["is", "binds"]))

        self.assertEqual([thing["Id"] for thing in model.outgoing("subject", "is")], ["target"])
        self.assertEqual(model.bound.get("subject"), ["target"])

    def test_a_predicate_whose_name_differs_only_in_case_is_another_predicate(self):
        model = V.Model(seed(["Is", "Binds"]))

        self.assertEqual(model.outgoing("subject", "is"), [])
        self.assertIsNone(model.bound.get("subject"))


def told_through_seed(notified_from):
    things = [{"Id": thing_id, "Name": name} for thing_id, name in [
        ("is", "is"), ("binds", "binds"), ("toldThrough", "toldThrough"), ("notifies", "notifies"),
        (V.EXTERNAL_SYSTEM, "externalSystem"), (V.CONNECTION, "connection"), (V.TOLD_THROUGH, "toldThroughPredicate"),
        (V.NOTIFIED_CONNECTION, "notifiedConnection"), ("ExternalSystem", "ExternalSystem"), ("Connection", "Connection"),
        ("Telling", "Telling"), ("office", "Reporting office"), ("tellsReportingOffice", "tellsReportingOffice"),
        ("office-connection", "tellsReportingOffice connection")]]
    relationships = [{"Subject": subject, "Predicate": predicate, "Target": target} for subject, predicate, target in [
        (V.EXTERNAL_SYSTEM, "binds", "ExternalSystem"), (V.CONNECTION, "binds", "Connection"),
        (V.TOLD_THROUGH, "binds", "toldThrough"), (V.NOTIFIED_CONNECTION, "binds", "notifies"),
        ("office", "is", "ExternalSystem"), ("office-connection", "is", "Connection"),
        ("tellsReportingOffice", "is", "Telling"), ("office", "toldThrough", "tellsReportingOffice"),
        (notified_from, "notifies", "office-connection")]]
    return {"Things": things, "Relationships": relationships}


class ATellNodeTellsASystemAlongAPredicateThatNamesItsConnection(unittest.TestCase):
    def test_a_system_told_through_a_predicate_naming_a_connection_along_notifies_is_told_along_that_predicate(self):
        model = V.Model(told_through_seed("tellsReportingOffice"))

        self.assertIs(model.told_through("office"), model.things["tellsReportingOffice"])

    def test_a_system_whose_told_through_predicate_names_a_connection_only_through_a_kind_it_is_cannot_be_told(self):
        model = V.Model(told_through_seed("Telling"))

        self.assertIsNone(model.told_through("office"))


class ThePaletteListsServicesAStepCanWire(unittest.TestCase):
    def test_a_connection_whose_service_declares_no_port_is_left_out(self):
        kit = G.build()
        [connection_kind] = [tid for tid, role in kit.role_of.items() if role == G.role_id("connection")]
        [service_kind] = [tid for tid, role in kit.role_of.items() if role == G.role_id("service")]
        [is_] = [tid for tid, t in kit.things.items() if t["Name"] == "is"]
        [reaches_service] = [tid for tid, role in kit.role_of.items() if role == G.role_id("runsOn")]
        service = kit.thing("portless-service", "registersEndpoint service")
        connection = kit.thing("portless-connection", "registersEndpoint", {"Subdomain": G.typed("delta", "vos.String")})
        kit.rel(service, is_, service_kind)
        kit.rel(connection, is_, connection_kind)
        kit.rel(connection, reaches_service, service)

        listed = [c["subdomain"] for c in V.Model(G.as_fragment(kit)).connections()]

        self.assertNotIn("delta", listed)
        self.assertIn("echo", listed)


if __name__ == "__main__":
    unittest.main()
