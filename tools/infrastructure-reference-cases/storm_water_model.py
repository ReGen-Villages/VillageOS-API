"""Runs EPA SWMM on a model and gives one result of one object after each step."""
import importlib.metadata
import pathlib

from swmm.toolkit import solver
from swmm.toolkit.shared_enum import LinkResult, NodeResult, ObjectType

MADE_WITH = f"EPA SWMM, swmm-toolkit {importlib.metadata.version('swmm-toolkit')}"


def _each_step(folder, model, read):
    files = [str(pathlib.Path(folder) / f"model.{ending}") for ending in ("inp", "rpt", "out")]
    pathlib.Path(files[0]).write_text(model, encoding="utf-8")
    solver.swmm_open(*files)
    try:
        solver.swmm_start(0)
        result = read()
        while solver.swmm_step() > 0:
            yield result()
        solver.swmm_end()
    finally:
        solver.swmm_close()


def depths_in_pipe(folder, model, name):
    def read():
        pipe = solver.project_get_index(ObjectType.LINK, name)
        return lambda: solver.link_get_result(pipe, LinkResult.DEPTH)

    return _each_step(folder, model, read)


def volumes_in_basin(folder, model, name):
    def read():
        basin = solver.project_get_index(ObjectType.NODE, name)
        return lambda: solver.node_get_result(basin, NodeResult.VOLUME)

    return _each_step(folder, model, read)
