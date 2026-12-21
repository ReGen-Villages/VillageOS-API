import logging
from unittest.mock import AsyncMock, patch

import pytest
from fastapi.testclient import TestClient

import vos_service
from host_sign_in import HostSignIn
from vos_service import Config, NodeService, Port, ServiceHost

ENVELOPE = {"runId": "6d2b0c1e-0000-4000-8000-000000000001", "nodeId": "6d2b0c1e-0000-4000-8000-000000000002", "params": {}, "inputs": {}}


class Clock:
    def __init__(self):
        self.now = 100.0

    def __call__(self):
        return self.now


def test_a_deadline_leaves_two_seconds_of_the_limit_for_the_answer_to_reach_the_platform():
    clock = Clock()
    deadline = vos_service.Deadline.start(10, clock)
    assert deadline.time_left() == 8
    clock.now += 3
    assert deadline.time_left() == 5


def test_a_deadline_that_has_passed_leaves_no_time_rather_than_less_than_none():
    clock = Clock()
    deadline = vos_service.Deadline.start(10, clock)
    clock.now += 30
    assert deadline.time_left() == 0


@pytest.mark.parametrize("limit", [1, 2])
def test_a_limit_of_two_seconds_or_less_is_given_in_full(limit):
    assert vos_service.Deadline.start(limit, Clock()).time_left() == limit


def test_no_limit_given_means_no_deadline():
    assert vos_service.Deadline.start(None, Clock()).time_left() is None


def mounted(limit, execute, sign_in=None):
    config = Config(port=5110, mycelium_url="https://mycelium.test", token="tok", passed_on_request_limit_seconds=limit)
    if sign_in is not None:
        sign_in.keyed(config)
    node = NodeService(execute, [Port.output("left", "number")])
    host = ServiceHost("Example", config, node.handle)
    node.mount(host)
    return host


def time_left_seen_by_a_run(limit):
    async def execute(context):
        return {"left": context.deadline.time_left()}

    sign_in = HostSignIn()
    host = mounted(limit, execute, sign_in)
    with patch.object(host.mycelium, "register", new=AsyncMock(return_value=True)):
        with TestClient(host.app, headers=sign_in.headers()) as client:
            return client.post("/handle", json=ENVELOPE).json()["outputs"]["left"]


def test_each_run_is_given_the_passed_on_request_limit_less_two_seconds_counted_from_when_the_request_arrived():
    assert 7 < time_left_seen_by_a_run(10) <= 8


def test_a_run_with_no_limit_given_has_no_deadline():
    assert time_left_seen_by_a_run(None) is None


def test_a_limit_of_two_seconds_or_less_is_warned_about_when_the_node_is_mounted(caplog):
    with caplog.at_level(logging.WARNING, logger="vos_service"):
        mounted(2, AsyncMock())
    warnings = [record.getMessage() for record in caplog.records]
    assert len(warnings) == 1
    assert "allows 2 seconds for a passed-on request" in warnings[0]
    assert "Example" in warnings[0]
    assert "DaemonLauncher:PassedOnRequestLimitSeconds above 2" in warnings[0]


@pytest.mark.parametrize("limit", [None, 3])
def test_a_limit_that_leaves_time_for_the_answer_or_no_limit_is_not_warned_about(caplog, limit):
    with caplog.at_level(logging.WARNING, logger="vos_service"):
        mounted(limit, AsyncMock())
    assert not caplog.records
