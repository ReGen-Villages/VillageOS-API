"""The generic simulator: saving and reading actions, the BalanceLedger's one writer per balance,
resumable checkpoints, and a run against a stand-in Mycelium that raises an error whenever a balance
would go below zero. The timelines here are plain Things and a reservoir.
"""
import base64
import contextlib
import io
import json
import os
import tempfile
import threading
import unittest
import urllib.parse
import urllib.request

import e2e_fragment as E
import mycelium as M
import simulator as S


def _unwrap(value):
    return value["value"] if isinstance(value, dict) else value


class FakeMycelium:
    """Records every call and keeps each Thing's balance, raising a 400 (as Mycelium's Adjust does)
    if a decrement would go negative, so a run that passes shows the ledger never took more than there was."""

    def __init__(self):
        self.things, self.rels, self.facts, self.balances, self.order = {}, [], [], {}, []
        self.observations, self.deleted, self.fragments = [], [], []
        self.posts, self.answers = [], {}
        self._lock = threading.Lock()

    def create_typed_thing(self, name, properties=None, thing_id=None):
        with self._lock:
            if thing_id in self.things:
                raise RuntimeError("POST /api/things -> 409 duplicate id")
            properties = properties or {}
            self.things[thing_id] = properties
            if "storedM3" in properties:
                self.balances[thing_id] = _unwrap(properties["storedM3"])
            self.order.append(("thing", thing_id))

    def create_relationship(self, subject_id, predicate_id, target_id):
        with self._lock:
            self.rels.append((subject_id, predicate_id, target_id))
            self.order.append(("rel", subject_id, target_id))

    def set_fact(self, thing_id, prop, value):
        with self._lock:
            self.facts.append((thing_id, prop, value))

    def apply_fragment(self, things, relationships, name="simulator fragment"):
        """Record the fragment and apply it as the server appears to the client: add or update each
        Thing (storing its typed Properties, and a storedM3 balance as create_typed_thing does)
        and each relationship, so posting it again changes nothing."""
        with self._lock:
            self.fragments.append({"name": name, "things": things, "relationships": relationships})
            for t in things:
                properties = t.get("Properties", {})
                self.things[t["Id"]] = properties
                if "storedM3" in properties:
                    self.balances[t["Id"]] = _unwrap(properties["storedM3"])
                self.order.append(("thing", t["Id"]))
            for r in relationships:
                self.rels.append((r["Subject"], r["Predicate"], r["Target"]))
                self.order.append(("rel", r["Subject"], r["Target"]))

    def set_observation(self, thing_id, prop, value, observed_at=None):
        with self._lock:
            self.observations.append((thing_id, prop, value, observed_at))

    def increment(self, thing_id, prop, amount):
        with self._lock:
            self.balances[thing_id] = self.balances.get(thing_id, 0) + amount

    def decrement(self, thing_id, prop, amount):
        with self._lock:
            have = self.balances.get(thing_id, 0)
            if amount > have:
                raise RuntimeError(f"POST decrements -> 400 available={have} requested={amount}")
            self.balances[thing_id] = have - amount

    def delete_thing(self, thing_id):
        with self._lock:
            self.deleted.append(thing_id)
            self.things.pop(thing_id, None)

    def post(self, path, body=None, headers=None, address=None):
        with self._lock:
            self.posts.append({"address": address, "path": path, "body": body, "headers": headers})
            return self.answers.get(path, {})

    def load_model(self, document):
        with self._lock:
            for t in document["Things"]:
                properties = t.get("Properties", {})
                self.things[t["Id"]] = properties
                if "storedM3" in properties:
                    self.balances[t["Id"]] = _unwrap(properties["storedM3"])
            for r in document["Relationships"]:
                self.rels.append((r["Subject"], r["Predicate"], r["Target"]))

    # A double that yielded an empty stream would pass every assertion while testing nothing.
    _NO_STREAM = ("This double records writes and does not emulate the change stream. "
                  "Subscribe, follow and unsubscribe are server behaviour: test them against a "
                  "running Mycelium, the way e2e_fragment.py does.")

    def subscribe(self, selector):
        raise NotImplementedError(self._NO_STREAM)

    def follow(self, subscription_id, last=0, token_in_query=False):
        raise NotImplementedError(self._NO_STREAM)

    def unsubscribe(self, subscription_id):
        raise NotImplementedError(self._NO_STREAM)


def _timeline():
    """A tiny generic timeline: a filled reservoir, then paced widgets that draw it down past empty."""
    acts = [
        S.Action(0, 0, "setup", "create_thing",
                 {"name": "Reservoir-A", "thing_id": "reservoir", "properties": {"storedM3": 10}}, "Reservoir-A"),
        S.Action(0, 1, "setup", "ledger_set", {"thing_id": "reservoir", "amount": 10}, "Reservoir-A"),
    ]
    seq = 2
    for i in range(6):                              # 6 widgets x 2 units = 12 requested > 10 available
        acts.append(S.Action(float(i), seq, "worker", "create_thing",
                    {"name": f"W{i}", "thing_id": f"w{i}", "properties": {"n": i}}, f"W{i}"))
        seq += 1
        acts.append(S.Action(float(i), seq, "worker", "create_rel",
                    {"subject_id": f"w{i}", "predicate_id": "has", "target_id": "reservoir"}, f"W{i}|has|reservoir"))
        seq += 1
        acts.append(S.Action(float(i), seq, "worker", "decrement",
                    {"thing_id": "reservoir", "prop": "storedM3", "amount": 2}, f"draw{i}"))
        seq += 1
    return acts


def _fast(**kw):
    kw.setdefault("speed", 1e9)
    kw.setdefault("run_id", "test")
    return kw


class _Response(io.BytesIO):
    """A canned body in the context-manager shape urlopen answers with."""

    def __enter__(self):
        return self

    def __exit__(self, *_):
        return False


@contextlib.contextmanager
def _urlopen_replaced_by(fake):
    original = urllib.request.urlopen
    urllib.request.urlopen = fake
    try:
        yield
    finally:
        urllib.request.urlopen = original


def _capture_request(response_json):
    """A urlopen stand-in that records the one request it is given and answers with response_json."""
    captured = {}

    def fake_urlopen(req, timeout=None, **kwargs):
        captured["method"] = req.get_method()
        captured["url"] = req.full_url
        captured["headers"] = {k.lower(): v for k, v in req.header_items()}
        captured["body"] = req.data
        return _Response(json.dumps(response_json).encode())

    return captured, fake_urlopen


A_KEY_PREFIX = "vos_sk_0123456789"
A_KEY = A_KEY_PREFIX + "abcdefghijklmnop"


def _granted(token):
    return {"access_token": token, "token_type": "Bearer", "expires_in": 300}


def _basic(key):
    return "Basic " + base64.b64encode(f"{key[:17]}:{key}".encode()).decode()


class TheKeyIsTheClientOfTheClientCredentialsGrant(unittest.TestCase):
    """A token is fetched with POST /oauth/token, the key in the Basic header as the client of the
    client_credentials grant, its first 17 characters as the identifier and the whole key as the secret,
    and a model named in the model field.

    Every client here is given an empty environment, so what the shell running the tests happens to
    export cannot supply a credential the case did not ask for."""

    def test_ready_token_is_used_verbatim_without_a_mint(self):
        client = M.MyceliumClient("http://h", token="ready-jwt", environment={})
        self.assertEqual(client.token(), "ready-jwt")

    def test_the_key_is_presented_in_the_basic_header_with_the_grant_and_the_model_in_the_form(self):
        captured, fake = _capture_request(_granted("minted-jwt"))
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", api_key=A_KEY, model_id="m-1", environment={})
            self.assertEqual(client.token(), "minted-jwt")

        self.assertEqual(captured["method"], "POST")
        self.assertEqual(captured["url"], "http://h/oauth/token")
        self.assertEqual(captured["headers"].get("authorization"), _basic(A_KEY))
        self.assertEqual(captured["headers"].get("content-type"), "application/x-www-form-urlencoded")
        self.assertEqual(urllib.parse.parse_qs(captured["body"].decode()),
                         {"grant_type": ["client_credentials"], "model": ["m-1"]})

    def test_without_a_model_the_form_names_only_the_grant(self):
        captured, fake = _capture_request(_granted("minted-jwt"))
        with _urlopen_replaced_by(fake):
            M.MyceliumClient("http://h", api_key=A_KEY, environment={}).token()

        self.assertEqual(urllib.parse.parse_qs(captured["body"].decode()), {"grant_type": ["client_credentials"]})


class CredentialsComeFromTheEnvironment(unittest.TestCase):
    """Where a credential comes from. A command line is readable by every process on the host and is
    kept in the shell's history file, so the client reads both from the environment. An in-process
    caller may still hand one over directly — a library call is not a command line."""

    def test_the_token_comes_from_the_environment(self):
        client = M.MyceliumClient("http://h", environment={M.TOKEN_VARIABLE: "environment-jwt"})

        self.assertEqual(client.token(), "environment-jwt")

    def test_the_api_key_comes_from_the_environment(self):
        captured, fake = _capture_request(_granted("minted-jwt"))
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", environment={M.API_KEY_VARIABLE: A_KEY})
            self.assertEqual(client.token(), "minted-jwt")

        self.assertEqual(captured["headers"].get("authorization"), _basic(A_KEY))

    def test_a_credential_handed_over_directly_wins_over_the_environment(self):
        client = M.MyceliumClient("http://h", token="in-process-jwt",
                                  environment={M.TOKEN_VARIABLE: "environment-jwt"})

        self.assertEqual(client.token(), "in-process-jwt")

    def test_no_credential_anywhere_names_both_variables(self):
        with self.assertRaises(RuntimeError) as refused:
            M.MyceliumClient("http://h", environment={}).token()

        self.assertIn(M.TOKEN_VARIABLE, str(refused.exception))
        self.assertIn(M.API_KEY_VARIABLE, str(refused.exception))


class CredentialFlagsAreRefused(unittest.TestCase):
    """Neither credential is an argument. A run that passes one is told the argument is unknown,
    rather than reaching the model with the secret in the process table."""

    def _refusal(self, main, argv):
        stderr = io.StringIO()
        with contextlib.redirect_stderr(stderr), self.assertRaises(SystemExit):
            main(argv)
        return stderr.getvalue()

    def test_the_simulator_refuses_a_token_argument(self):
        refusal = self._refusal(S.main, ["--timeline", "run.jsonl", "--token", "an.editor.jwt"])

        self.assertIn("unrecognized arguments: --token", refusal)

    def test_the_simulator_refuses_an_api_key_argument(self):
        refusal = self._refusal(S.main, ["--timeline", "run.jsonl", "--api-key", "KEY-123"])

        self.assertIn("unrecognized arguments: --api-key", refusal)

    def test_the_fragment_check_refuses_a_token_argument(self):
        refusal = self._refusal(E.main, ["--token", "an.editor.jwt"])

        self.assertIn("unrecognized arguments: --token", refusal)

    def test_the_fragment_check_refuses_an_api_key_argument(self):
        refusal = self._refusal(E.main, ["--api-key", "KEY-123"])

        self.assertIn("unrecognized arguments: --api-key", refusal)


class TheStreamAddressCarriesAStreamToken(unittest.TestCase):
    """A stream address is recorded, so the bearer never goes in one: `stream_url` mints a stream token
    and writes that instead."""

    def test_the_address_carries_a_minted_stream_token_and_not_the_bearer(self):
        captured, fake = _capture_request({"token": "a-stream-token"})

        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", token="the-bearer")
            url = client.stream_url("sub-1", last=7)

        self.assertIn("/api/auth/stream-token", captured["url"])
        self.assertEqual(captured["headers"].get("authorization"), "Bearer the-bearer")
        self.assertIn("access_token=a-stream-token", url)
        self.assertNotIn("the-bearer", url)
        self.assertIn("lastEventId=7", url)


def _scripted_requests(responses):
    """Drive urlopen from a scripted list of (status, payload) and record every request.
    status None means a normal 200 returning payload."""
    calls = []

    def fake_urlopen(req, timeout=None, **kwargs):
        calls.append({
            "url": req.full_url,
            "headers": {k.lower(): v for k, v in req.header_items()},
        })
        status, payload = responses.pop(0)
        if status is not None:
            raise urllib.error.HTTPError(req.full_url, status, "err", {}, io.BytesIO(b"denied"))
        return _Response(json.dumps(payload).encode())

    return calls, fake_urlopen


class ExpiredTokenIsReminted(unittest.TestCase):
    """A kept token expires during a long run, which would stop it with 401 at its first write after
    expiry, so a 401 on a signed-in call fetches a new token with the API key and tries once more."""

    def test_401_remints_the_token_and_retries_once(self):
        calls, fake = _scripted_requests([
            (None, _granted("first-jwt")),       # initial mint
            (401, None),                         # the cached token has expired
            (None, _granted("second-jwt")),      # re-mint
            (None, {"ok": True}),                # retry succeeds
        ])
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", api_key="KEY-123", environment={})
            result = client._json("POST", "/api/things", {"Name": "T"})

        self.assertEqual(result, {"ok": True})
        writes = [c for c in calls if "/api/things" in c["url"]]
        self.assertEqual(len(writes), 2)
        self.assertEqual(writes[0]["headers"].get("authorization"), "Bearer first-jwt")
        self.assertEqual(writes[1]["headers"].get("authorization"), "Bearer second-jwt")

    def test_a_second_401_surfaces_rather_than_looping(self):
        calls, fake = _scripted_requests([
            (None, _granted("first-jwt")),
            (401, None),
            (None, _granted("second-jwt")),
            (401, None),                         # still refused — the key itself is not accepted
        ])
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", api_key="KEY-123", environment={})
            with self.assertRaises(RuntimeError):
                client._json("POST", "/api/things", {"Name": "T"})

        self.assertEqual(len([c for c in calls if "/api/things" in c["url"]]), 2)

    def test_401_without_an_api_key_is_not_retried(self):
        calls, fake = _scripted_requests([(401, None)])
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", token="ready-jwt", environment={})
            with self.assertRaises(RuntimeError):
                client._json("POST", "/api/things", {"Name": "T"})

        self.assertEqual(len(calls), 1)          # nothing to re-mint from, so it surfaces at once


class ActionSerialization(unittest.TestCase):
    def test_roundtrips_through_jsonl(self):
        acts = _timeline()
        with tempfile.NamedTemporaryFile(suffix=".jsonl", delete=False) as fh:
            path = fh.name
        try:
            S.write_timeline(path, acts)
            back = S.load_timeline(path)
            self.assertEqual([a.to_dict() for a in acts], [a.to_dict() for a in back])
        finally:
            os.unlink(path)

    def test_setup_is_tagged_by_actor(self):
        acts = _timeline()
        self.assertTrue(all(a.is_setup for a in acts if a.actor == "setup"))
        self.assertFalse(any(a.is_setup for a in acts if a.actor == "worker"))


class BalanceLedgerNeverOversells(unittest.TestCase):
    def test_concurrent_consumers_short_and_never_go_negative(self):
        client = FakeMycelium()
        client.balances["reservoir"] = 100
        ledger = S.BalanceLedger(client)
        ledger.set("reservoir", 100)
        taken, lock = [], threading.Lock()

        def consume():
            got = ledger.consume("reservoir", "storedM3", 3)   # 50 x 3 = 150 requested
            with lock:
                taken.append(got)

        threads = [threading.Thread(target=consume) for _ in range(50)]
        for t in threads:
            t.start()
        for t in threads:
            t.join()
        self.assertEqual(sum(taken), 100)
        self.assertEqual(client.balances["reservoir"], 0)
        self.assertEqual(ledger.balance("reservoir"), 0)


class CheckpointResumes(unittest.TestCase):
    def test_records_and_reloads(self):
        with tempfile.NamedTemporaryFile(suffix=".ckpt", delete=False) as fh:
            path = fh.name
        try:
            cp = S.Checkpoint(path)
            self.assertEqual(cp.applied, -1)
            cp.record(4, 40.0)
            cp.record(8, 80.0)
            self.assertEqual(S.Checkpoint(path).applied, 8)
            self.assertEqual(S.Checkpoint(path).offset, 80.0)
        finally:
            os.unlink(path)

    def test_a_resumed_run_skips_the_committed_prefix(self):
        with tempfile.NamedTemporaryFile(suffix=".ckpt", delete=False) as fh:
            path = fh.name
        try:
            acts = _timeline()
            first = FakeMycelium()
            S.Simulator(first, **_fast(checkpoint=path)).run(acts)
            self.assertGreater(len(first.things), 0)
            second = FakeMycelium()
            S.Simulator(second, **_fast(checkpoint=path)).run(acts)
            self.assertEqual(len(second.things), 0)     # everything already committed
        finally:
            os.unlink(path)


class Stopped(Exception):
    """Ends a run between two actions, as a killed process does."""


class APlatformTheRunIsStoppedOn(FakeMycelium):
    """Keeps its balances between runs, and stops the run at the adjustment numbered ``stop_at``, before or after
    applying it."""

    def __init__(self, stop_at=None, applies_the_last=False):
        super().__init__()
        self.sent, self.stop_at, self.applies_the_last = [], stop_at, applies_the_last

    def _adjust(self, apply, thing_id, prop, amount, signed):
        stops = len(self.sent) + 1 == self.stop_at
        if stops and not self.applies_the_last:
            raise Stopped
        apply(thing_id, prop, amount)
        self.sent.append(signed)
        if stops:
            raise Stopped

    def increment(self, thing_id, prop, amount):
        self._adjust(super().increment, thing_id, prop, amount, amount)

    def decrement(self, thing_id, prop, amount):
        self._adjust(super().decrement, thing_id, prop, amount, -amount)


class AResumedRunHoldsTheBalancesTheFirstOneLeft(unittest.TestCase):
    @staticmethod
    def timeline(opening, *changes, at_setup=()):
        """A reservoir holding ``opening``, then one action a second: a positive change adds, a negative one takes."""
        def adjust(offset, seq, actor, change):
            return S.Action(float(offset), seq, actor, "increment" if change > 0 else "decrement",
                            {"thing_id": "reservoir", "prop": "storedM3", "amount": abs(change)}, f"change{seq}")

        setup = [S.Action(0, 0, "setup", "create_thing",
                          {"name": "Reservoir-A", "thing_id": "reservoir", "properties": {"storedM3": opening}}, "Reservoir-A"),
                 S.Action(0, 1, "setup", "ledger_set", {"thing_id": "reservoir", "amount": opening}, "Reservoir-A")]
        setup += [adjust(0, 2 + number, "setup", change) for number, change in enumerate(at_setup)]
        return setup + [adjust(1 + number, 100 + number, "worker", change) for number, change in enumerate(changes)]

    def resumed(self, actions, stop_at, applies_the_last=False):
        """Plays the timeline until it is stopped, and then again on the same platform with the same checkpoint."""
        platform = APlatformTheRunIsStoppedOn(stop_at, applies_the_last)
        with tempfile.TemporaryDirectory() as scratch:
            path = os.path.join(scratch, "run.ckpt")
            with self.assertRaises(Stopped):
                S.Simulator(platform, **_fast(checkpoint=path)).run(actions)
            platform.stop_at = None
            second = S.Simulator(platform, **_fast(checkpoint=path))
            second.run(actions)
        return platform, second

    def test_a_decrement_after_the_stop_takes_only_what_is_left(self):
        platform, second = self.resumed(self.timeline(100, -40, -40, -40), stop_at=3)

        self.assertEqual(platform.sent, [-40, -40, -20], "a counted action is not sent again")
        self.assertEqual(platform.balances["reservoir"], 0)
        self.assertEqual(second.stats["shortfalls"], 1)

    def test_an_increment_before_the_stop_is_there_to_take_from(self):
        platform, second = self.resumed(self.timeline(10, 50, -40), stop_at=2)

        self.assertEqual(platform.sent, [50, -40])
        self.assertEqual(second.stats["shortfalls"], 0)

    def test_a_decrement_cut_short_before_the_stop_counts_as_much_as_it_took(self):
        platform, second = self.resumed(self.timeline(100, -80, -80, 50, -40), stop_at=4)

        self.assertEqual(platform.sent, [-80, -20, 50, -40])
        self.assertEqual(second.ledger.balance("reservoir"), 10)
        self.assertEqual(platform.balances["reservoir"], 10)
        self.assertEqual(second.stats["shortfalls"], 0, "the first run recorded that shortfall")

    def test_a_quantity_changed_at_setup_is_counted(self):
        platform, second = self.resumed(self.timeline(10, -5, -30, at_setup=(30,)), stop_at=3)

        self.assertEqual(platform.sent, [30, -5, -30])
        self.assertEqual(second.ledger.balance("reservoir"), 5)

    def test_an_action_the_stop_left_unrecorded_is_counted_once(self):
        platform, second = self.resumed(self.timeline(200, -40, -40, -40), stop_at=2, applies_the_last=True)

        self.assertEqual(platform.sent, [-40, -40, -40, -40], "it is played again, because nothing says it arrived")
        self.assertEqual(second.ledger.balance("reservoir"), 80)

    def test_actions_skipped_by_offset_are_counted_on_a_reservoir_the_setup_does_not_create(self):
        platform = APlatformTheRunIsStoppedOn()
        platform.balances["reservoir"] = 20
        actions = [x for x in self.timeline(100, -40, -40, -40) if x.op != "create_thing"]

        second = S.Simulator(platform, **_fast(from_offset=2))
        second.run(actions)

        self.assertEqual(platform.sent, [-20])
        self.assertEqual(second.stats["shortfalls"], 1)

    def test_actions_skipped_by_offset_do_not_count_where_the_setup_states_the_opening_amount_again(self):
        for seed_first in (False, True):
            platform = APlatformTheRunIsStoppedOn()

            second = S.Simulator(platform, **_fast(from_offset=2, seed_first=seed_first))
            second.run(self.timeline(100, -40, -40, -40))

            self.assertEqual(platform.sent, [-40])
            self.assertEqual(second.ledger.balance("reservoir"), platform.balances["reservoir"])


class ReplayAgainstFakeMycelium(unittest.TestCase):
    def setUp(self):
        self.client = FakeMycelium()
        S.Simulator(self.client, **_fast()).run(_timeline())

    def test_no_decrement_ever_oversold(self):
        for balance in self.client.balances.values():
            self.assertGreaterEqual(balance, 0)
        self.assertEqual(self.client.balances["reservoir"], 0)    # 10 held, 12 requested → floored at 0

    def test_relationship_subjects_are_created_before_referenced(self):
        first_created = {}
        for position, entry in enumerate(self.client.order):
            if entry[0] == "thing":
                first_created.setdefault(entry[1], position)
        for position, entry in enumerate(self.client.order):
            if entry[0] == "rel" and entry[1] in first_created:
                self.assertLess(first_created[entry[1]], position)

    def test_seed_first_bulk_loads_setup(self):
        client = FakeMycelium()
        S.Simulator(client, **_fast(seed_first=True)).run(_timeline())
        self.assertIn("reservoir", client.things)                 # standing world loaded via load_model
        for balance in client.balances.values():
            self.assertGreaterEqual(balance, 0)


class TheChangeStreamIsRefusedNotFaked(unittest.TestCase):
    """`follow_until` subscribes, reads the event stream and unsubscribes, which a recording stand-in
    cannot imitate."""

    def test_each_watch_call_says_what_is_not_emulated(self):
        client = FakeMycelium()

        for call in (lambda: client.subscribe({"all": True}),
                     lambda: list(client.follow("any-subscription")),
                     lambda: client.unsubscribe("any-subscription")):
            with self.assertRaises(NotImplementedError) as raised:
                call()
            self.assertIn("change stream", str(raised.exception))

    def test_follow_until_against_the_double_refuses_rather_than_timing_out(self):
        with self.assertRaises(NotImplementedError):
            S.follow_until(FakeMycelium(), lambda kind, data: True, timeout=0.1)


class EveryOpIsApplied(unittest.TestCase):
    """Every op against the stand-in, including those no timeline here produces (set_observation,
    delete_thing), so each branch that applies an op is run."""

    def test_observation_and_delete_ops_reach_the_client(self):
        client = FakeMycelium()
        actions = [
            S.Action(0, 0, "setup", "create_thing",
                     {"name": "sensor", "thing_id": "s1", "properties": {"temp": 4}}, "sensor"),
            S.Action(1, 1, "telemetry", "set_observation",
                     {"thing_id": "s1", "prop": "temp", "value": 5, "observed_at": "2026-01-01T00:00:00Z"}, "t"),
            S.Action(2, 2, "cleanup", "delete_thing", {"thing_id": "s1"}, "gone"),
        ]
        S.Simulator(client, **_fast()).run(actions)
        self.assertEqual(client.observations, [("s1", "temp", 5, "2026-01-01T00:00:00Z")])
        self.assertEqual(client.deleted, ["s1"])
        self.assertNotIn("s1", client.things)

    def test_unknown_op_raises(self):
        with self.assertRaises(ValueError):
            S.Simulator(FakeMycelium(), **_fast()).run([S.Action(0, 0, "x", "frobnicate", {}, "k")])


class FragmentCarriesInheritorWithItsIsEdge(unittest.TestCase):
    """A Thing may not hold a property of its own under a name it inherits, so the simulator sends each
    ``create_thing`` with the ``create_rel`` actions at its offset whose subject it is as one
    ``apply_fragment`` (``POST /api/model/fragment``). The server then creates the Thing bare, adds the
    relationship, and stores any inherited value as an override. Setup becomes one fragment."""

    def _run(self, actions):
        client = FakeMycelium()
        S.Simulator(client, **_fast()).run(actions)
        return client

    def _instance(self, props):
        return [
            S.Action(0, 0, "setup", "create_thing", {"name": "A", "thing_id": "A"}, "A"),   # archetype
            S.Action(1, 1, "worker", "create_thing", {"name": "X", "thing_id": "X", "properties": props}, "X"),
            S.Action(1, 2, "worker", "create_rel",
                     {"subject_id": "X", "predicate_id": "GUID-is", "predicate": "is", "target_id": "A"}, "X|is|A"),
        ]

    def _fragment_with(self, client, thing_id):
        return next(f for f in client.fragments if any(t["Id"] == thing_id for t in f["things"]))

    def test_thing_and_its_is_edge_travel_in_one_fragment(self):
        client = self._run(self._instance({"code": "x"}))
        frag = self._fragment_with(client, "X")                          # the paced instance's fragment
        self.assertIn("X", {t["Id"] for t in frag["things"]})
        edges = [(r["Subject"], r["Predicate"], r["Target"]) for r in frag["relationships"]]
        self.assertIn(("X", "GUID-is", "A"), edges)                      # is-edge rides with the Thing
        x = next(t for t in frag["things"] if t["Id"] == "X")
        self.assertEqual(_unwrap(x["Properties"]["code"]), "x")          # X's own property carried too

    def test_decimal_property_is_carried_as_a_typed_envelope(self):
        client = self._run(self._instance({"weight": {"typeInfo": "vos.Decimal", "value": 2.5}}))
        x = next(t for t in self._fragment_with(client, "X")["things"] if t["Id"] == "X")
        self.assertEqual(x["Properties"]["weight"], {"typeInfo": "vos.Decimal", "value": 2.5})

    def test_a_later_offset_is_edge_stays_granular(self):
        # An `is` relationship at a later offset than its Thing is made to a Thing that already exists, so it
        # stays a separate create_rel.
        client = self._run([
            S.Action(0, 0, "setup", "create_thing", {"name": "A", "thing_id": "A"}, "A"),
            S.Action(1, 1, "worker", "create_thing",
                     {"name": "Y", "thing_id": "Y", "properties": {"code": "y"}}, "Y"),
            S.Action(5, 2, "worker", "create_rel",
                     {"subject_id": "Y", "predicate_id": "GUID-is", "predicate": "is", "target_id": "A"}, "Y|is|A"),
        ])
        self.assertEqual(self._fragment_with(client, "Y")["relationships"], [])
        self.assertIn(("Y", "GUID-is", "A"), client.rels)

    def test_setup_is_emitted_as_a_single_bulk_fragment(self):
        client = self._run(self._instance({"code": "x"}))
        setup_frags = [f for f in client.fragments if any(t["Id"] == "A" for t in f["things"])]
        self.assertEqual(len(setup_frags), 1)
        self.assertEqual({t["Id"] for t in setup_frags[0]["things"]}, {"A"})


class CliPlaysATimelineFile(unittest.TestCase):
    def test_dry_run_over_a_jsonl_timeline_makes_no_calls(self):
        with tempfile.NamedTemporaryFile(suffix=".jsonl", delete=False) as fh:
            path = fh.name
        try:
            S.write_timeline(path, _timeline())
            self.assertEqual(S.main(["--timeline", path, "--dry-run", "--speed", "1e9"]), 0)
        finally:
            os.unlink(path)


class CoalesceForwardReference(unittest.TestCase):
    """A create_rel whose target is created in a later fragment stays a separate action, because in its
    subject's fragment it would be applied before the target exists and refused with 400."""

    def test_forward_referencing_edge_stays_granular(self):
        sim = S.Simulator(FakeMycelium(), **_fast())
        A = S.Action
        actions = [
            A(1, 0, "w", "create_thing", {"thing_id": "W", "name": "W"}, "W"),
            A(1, 1, "w", "create_rel",
              {"subject_id": "W", "predicate_id": "contains", "target_id": "O"}, "WO"),
            A(1, 2, "w", "create_thing", {"thing_id": "O", "name": "O"}, "O"),
        ]
        out = sim._coalesce(actions)

        w_frag = next(a for a in out
                      if a.op == "apply_fragment" and a.args["things"][0]["Id"] == "W")
        self.assertEqual(w_frag.args["relationships"], [],
                         "the forward-referencing W->O edge must not fold into W's fragment")
        self.assertTrue(
            any(a.op == "create_rel" and a.args.get("target_id") == "O" for a in out),
            "the W->O edge must survive as a granular create_rel applied after O exists")


class SetupCarriesWhatTheBatchCannotHold(unittest.TestCase):
    """A setup batch — the combined fragment, or the ``--seed-first`` document — carries only Thing and
    relationship creations, so every other setup action must still be applied, or a run would do less
    than its timeline asks and still report success."""

    def test_a_fact_set_at_setup_reaches_the_client(self):
        client = FakeMycelium()
        S.Simulator(client, **_fast()).run([
            S.Action(0, 0, "setup", "set_fact",
                     {"thing_id": "already-in-the-model", "prop": "code", "value": "x"}, "code"),
        ])
        self.assertEqual(client.facts, [("already-in-the-model", "code", "x")])

    def test_every_op_the_batch_cannot_hold_reaches_the_client(self):
        client = FakeMycelium()
        S.Simulator(client, **_fast()).run([
            S.Action(0, 0, "setup", "create_thing",
                     {"name": "Reservoir-A", "thing_id": "reservoir", "properties": {"storedM3": 10}}, "Reservoir-A"),
            S.Action(0, 1, "setup", "ledger_set", {"thing_id": "reservoir", "amount": 10}, "Reservoir-A"),
            S.Action(0, 2, "setup", "set_fact", {"thing_id": "reservoir", "prop": "code", "value": "x"}, "code"),
            S.Action(0, 3, "setup", "set_observation",
                     {"thing_id": "reservoir", "prop": "temp", "value": 4,
                      "observed_at": "2026-01-01T00:00:00Z"}, "temp"),
            S.Action(0, 4, "setup", "increment",
                     {"thing_id": "reservoir", "prop": "storedM3", "amount": 5}, "in"),
            S.Action(0, 5, "setup", "decrement",
                     {"thing_id": "reservoir", "prop": "storedM3", "amount": 3}, "out"),
            S.Action(0, 6, "setup", "delete_thing", {"thing_id": "retired"}, "retired"),
        ])
        self.assertEqual(client.facts, [("reservoir", "code", "x")])
        self.assertEqual(client.observations, [("reservoir", "temp", 4, "2026-01-01T00:00:00Z")])
        self.assertEqual(client.deleted, ["retired"])
        self.assertEqual(client.balances["reservoir"], 12)     # 10 held, +5, -3 — and the batch ran first

    def test_a_carried_action_is_ordered_after_the_batch_that_creates_its_target(self):
        sim = S.Simulator(FakeMycelium(), **_fast())
        out = sim._coalesce([
            S.Action(0, 0, "setup", "set_fact", {"thing_id": "T", "prop": "code", "value": "x"}, "code"),
            S.Action(0, 1, "setup", "create_thing", {"name": "T", "thing_id": "T"}, "T"),
        ])
        ops = [a.op for a in out]
        self.assertLess(ops.index("apply_fragment"), ops.index("set_fact"),
                        "a Fact on a Thing the same batch creates must be posted once it exists")

    def test_seed_first_carries_them_too(self):
        client = FakeMycelium()
        S.Simulator(client, **_fast(seed_first=True)).run([
            S.Action(0, 0, "setup", "create_thing", {"name": "A", "thing_id": "A"}, "A"),
            S.Action(0, 1, "setup", "create_thing", {"name": "Reservoir-A", "thing_id": "reservoir"}, "Reservoir-A"),
            S.Action(0, 2, "setup", "create_rel",
                     {"subject_id": "reservoir", "predicate_id": "GUID-is", "predicate": "is",
                      "target_id": "A"}, "reservoir|is|A"),
            S.Action(0, 3, "setup", "set_fact", {"thing_id": "reservoir", "prop": "code", "value": "x"}, "code"),
        ])
        self.assertIn("reservoir", client.things)
        self.assertIn(("reservoir", "GUID-is", "A"), client.rels)   # the document still carries both kinds
        self.assertEqual(client.facts, [("reservoir", "code", "x")])

    def test_a_seed_document_refuses_an_op_it_cannot_carry(self):
        with self.assertRaises(ValueError):
            S.Simulator._as_seed_document([
                S.Action(0, 0, "setup", "set_fact",
                         {"thing_id": "T", "prop": "code", "value": "x"}, "code"),
            ])


class TheClientPostsBeyondTheWriteApi(unittest.TestCase):
    """`post` reaches any route on the client's own host or another's. The token is sent only to
    the client's own address: a service served beside the broker is never handed the broker's
    credential, and a timeline that needs one there puts it in the headers it carries."""

    def _post(self, client, **arguments):
        captured, fake = _capture_request({"ticket": "T-1"})
        with _urlopen_replaced_by(fake):
            answer = client.post("/submissions/ticket", {"code": "1234"}, **arguments)
        return captured, answer

    def test_a_post_to_the_client_own_address_carries_the_bearer(self):
        captured, answer = self._post(M.MyceliumClient("http://h", token="the-bearer", environment={}))

        self.assertEqual(captured["url"], "http://h/submissions/ticket")
        self.assertEqual(captured["headers"].get("authorization"), "Bearer the-bearer")
        self.assertEqual(json.loads(captured["body"]), {"code": "1234"})
        self.assertEqual(answer, {"ticket": "T-1"})

    def test_a_post_to_another_address_carries_no_bearer(self):
        captured, _ = self._post(M.MyceliumClient("http://h", token="the-bearer", environment={}),
                                 address="http://intake:5101/",
                                 headers={"X-Submission-Ticket": "T-0"})

        self.assertEqual(captured["url"], "http://intake:5101/submissions/ticket")
        self.assertNotIn("authorization", captured["headers"])
        self.assertEqual(captured["headers"].get("x-submission-ticket"), "T-0")

    def test_the_client_own_address_written_with_a_trailing_slash_is_still_its_own(self):
        captured, _ = self._post(M.MyceliumClient("http://h", token="the-bearer", environment={}),
                                 address="http://h/")

        self.assertEqual(captured["headers"].get("authorization"), "Bearer the-bearer")

    def test_a_401_on_the_client_own_address_is_reminted_and_tried_again(self):
        calls, fake = _scripted_requests([
            (None, _granted("first-jwt")),
            (401, None),
            (None, _granted("second-jwt")),
            (None, {"token": "scoped-jwt"}),
        ])
        with _urlopen_replaced_by(fake):
            client = M.MyceliumClient("http://h", api_key="KEY-123", environment={})
            answer = client.post("/api/auth/switch-model", {"modelId": "m-1"})

        self.assertEqual(answer, {"token": "scoped-jwt"})
        posts = [c for c in calls if "/api/auth/switch-model" in c["url"]]
        self.assertEqual([c["headers"].get("authorization") for c in posts],
                         ["Bearer first-jwt", "Bearer second-jwt"])


class AnHttpPostReachesItsRoute(unittest.TestCase):
    """An `http_post` action goes through the client like every other write, its answer is kept
    under the action's key, and a later action reads a value from it by declaring the read."""

    INTAKE = "http://intake:5101"

    def _intake_steps(self):
        return [
            S.Action(0, 0, "submitter", "http_post",
                     {"address": self.INTAKE, "path": "/submissions/verification",
                      "body": {"emailAddress": "a@example.test"}}, "verify a"),
            S.Action(1, 1, "submitter", "http_post",
                     {"address": self.INTAKE, "path": "/submissions/ticket",
                      "body": {"emailAddress": "a@example.test", "code": "1234"}}, "ticket a"),
            S.Action(2, 2, "submitter", "http_post",
                     {"address": self.INTAKE, "path": "/submissions",
                      "headers": {"X-Submission-Ticket": "{{ticket}}"},
                      "body": {"site": {"name": "site a"}},
                      "reads": {"ticket": {"from": "ticket a", "field": "ticket"}}}, "submit a"),
            S.Action(3, 3, "submitter", "http_post",
                     {"address": self.INTAKE, "path": "/submissions/{{reference}}/documents",
                      "body": {"note": "for {{reference}}", "ticket": "{{ticket}}",
                               "pages": [{"of": "{{reference}}"}, 2]},
                      "reads": {"reference": {"from": "submit a", "field": "reference"},
                                "ticket": {"from": "ticket a", "field": "ticket"}}}, "document a"),
        ]

    def _played(self, actions):
        client = FakeMycelium()
        client.answers["/submissions/ticket"] = {"ticket": "T-1", "validForSeconds": 900}
        client.answers["/submissions"] = {"reference": "R-7"}
        S.Simulator(client, **_fast()).run(actions)
        return client

    def test_the_post_reaches_the_client_with_its_address_path_body_and_headers(self):
        client = self._played(self._intake_steps()[:1])

        self.assertEqual(client.posts, [{"address": self.INTAKE, "path": "/submissions/verification",
                                         "body": {"emailAddress": "a@example.test"}, "headers": None}])

    def test_a_later_action_reads_a_field_of_the_answer_into_a_header_a_path_and_a_body(self):
        client = self._played(self._intake_steps())

        submission, document = client.posts[2], client.posts[3]
        self.assertEqual(submission["headers"], {"X-Submission-Ticket": "T-1"})
        self.assertEqual(document["path"], "/submissions/R-7/documents")
        self.assertEqual(document["body"], {"note": "for R-7", "ticket": "T-1",
                                            "pages": [{"of": "R-7"}, 2]})

    def test_the_answer_is_kept_under_the_action_key(self):
        client = FakeMycelium()
        client.answers["/submissions/ticket"] = {"ticket": "T-1"}
        simulator = S.Simulator(client, **_fast())
        simulator.run(self._intake_steps()[:2])

        self.assertEqual(simulator.answers["ticket a"], {"ticket": "T-1"})
        self.assertEqual(simulator.stats["http_post"], 2)

    def test_a_read_of_a_key_no_post_answered_is_refused_naming_the_key(self):
        submission = self._intake_steps()[2]

        with self.assertRaises(RuntimeError) as refused:
            S.Simulator(FakeMycelium(), **_fast()).run([submission])

        self.assertIn("ticket a", str(refused.exception))
        self.assertIn("action #0", str(refused.exception))

    def test_a_read_of_a_field_the_answer_does_not_hold_is_refused_naming_the_field(self):
        client = FakeMycelium()
        client.answers["/submissions/ticket"] = {"validForSeconds": 900}

        with self.assertRaises(RuntimeError) as refused:
            S.Simulator(client, **_fast()).run(self._intake_steps()[1:3])

        self.assertIn("ticket", str(refused.exception))

    def test_a_placeholder_naming_nothing_declared_is_refused(self):
        submission = self._intake_steps()[2]
        submission.args["reads"] = {}

        with self.assertRaises(RuntimeError) as refused:
            S.Simulator(FakeMycelium(), **_fast()).run([submission])

        self.assertIn("{{ticket}}", str(refused.exception))

    def test_a_refused_post_is_reported_by_index(self):
        class RefusingMycelium(FakeMycelium):
            def post(self, path, body=None, headers=None, address=None):
                raise RuntimeError(f"POST {path} -> 404 ")

        actions = self._intake_steps()[:2]
        actions.insert(0, S.Action(0, 0, "setup", "create_thing", {"name": "A", "thing_id": "A"}, "A"))

        with self.assertRaises(RuntimeError) as refused:
            S.Simulator(RefusingMycelium(), **_fast()).run(actions)

        self.assertIn("action #1 [0s] http_post verify a", str(refused.exception))
        self.assertIn("POST /submissions/verification -> 404", str(refused.exception))

    def test_a_dry_run_posts_nothing_and_counts_the_action(self):
        client = FakeMycelium()
        simulator = S.Simulator(client, **_fast(dry_run=True))
        simulator.run(self._intake_steps())

        self.assertEqual(client.posts, [])
        self.assertEqual(simulator.stats["dry_run"], 4)


if __name__ == "__main__":
    unittest.main()
