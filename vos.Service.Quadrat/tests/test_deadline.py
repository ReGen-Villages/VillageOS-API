import asyncio
import os
import time
import uuid

import pytest

import app as appmod
import vos_service
from quadrat import Limits, Refusal, Sources, describe
from quadrat.operations import run_operation


def run_with_deadline(params, inputs, limit):
    context = vos_service.NodeContext(
        uuid.uuid4(), uuid.uuid4(), None, False, params, inputs, deadline=vos_service.Deadline.start(limit))
    return asyncio.run(appmod.execute(context))


@pytest.fixture
def a_started_worker_process(monkeypatch):
    """A read left running past its deadline changes the environment of its own process only, as in the service."""
    from quadrat.pool import ReadPool
    pool = ReadPool(workers=1)
    asyncio.run(pool.run(abs, -1))
    monkeypatch.setattr(appmod, "pool", pool)
    yield
    pool.close()


@pytest.mark.usefixtures("a_started_worker_process")
def test_a_raster_host_slow_across_several_reads_gets_quadrats_own_answer_before_the_deadline_naming_the_raster(big_cog, web_host, monkeypatch):
    monkeypatch.setattr(appmod, "sources", Sources(urls=[f"{web_host.base}/"]))
    raster = f"{web_host.base}/__pause/big.tif"
    started = time.monotonic()
    with pytest.raises(Refusal) as refused:
        run_with_deadline({"operation": "point"}, {"raster": raster, "lon": 5.5, "lat": 5.5}, 4)
    assert time.monotonic() - started < 3
    assert refused.value.code == "not_read_in_time"
    assert raster in refused.value.reason
    assert "2 seconds" in refused.value.reason


@pytest.mark.usefixtures("reads_in_this_process")
def test_a_read_with_no_limit_given_has_no_deadline(degrees_grid, tmp_path, monkeypatch):
    monkeypatch.setattr(appmod, "sources", Sources(directories=[str(tmp_path)]))
    answer = run_with_deadline({"operation": "point"}, {"raster": degrees_grid, "lon": 0.5, "lat": 9.5}, None)
    assert answer["result"]["value"] == 0


def test_the_reachability_check_waits_for_the_host_no_longer_than_the_time_left(big_cog, web_host):
    started = time.monotonic()
    with pytest.raises(Refusal) as refused:
        run_operation(
            {"operation": "metadata"}, {"raster": f"{web_host.base}/__slow/big.tif"}, Sources(urls=[f"{web_host.base}/"]), Limits(), 1)
    assert refused.value.code == "unreadable_raster"
    assert time.monotonic() - started < 2.5


def test_the_raster_library_waits_for_the_host_no_longer_than_the_time_left(big_cog, web_host):
    from quadrat.remote import reads_within
    started = time.monotonic()
    with reads_within(1), pytest.raises(Refusal):
        describe(f"{web_host.base}/__slow/big.tif")
    assert time.monotonic() - started < 2.5


def test_the_time_left_never_lengthens_the_configured_wait_and_the_configured_wait_comes_back_after_the_read(monkeypatch):
    from quadrat.remote import reads_within
    monkeypatch.setenv("GDAL_HTTP_TIMEOUT", "5")
    with reads_within(60):
        assert os.environ["GDAL_HTTP_TIMEOUT"] == "5"
    with reads_within(None):
        assert os.environ["GDAL_HTTP_TIMEOUT"] == "5"
    with reads_within(1.5):
        assert os.environ["GDAL_HTTP_TIMEOUT"] == "2"
    assert os.environ["GDAL_HTTP_TIMEOUT"] == "5"


def test_no_time_left_is_never_read_as_no_limit_on_the_wait(monkeypatch):
    from quadrat.remote import reads_within
    monkeypatch.setenv("GDAL_HTTP_TIMEOUT", "5")
    with reads_within(0):
        assert os.environ["GDAL_HTTP_TIMEOUT"] == "1"
