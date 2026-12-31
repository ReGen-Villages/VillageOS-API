"""Routes, single ways in and dead ends in made-up villages, by NetworkX."""
import json
import math
import pathlib
import random

import networkx as nx

OUTPUT = pathlib.Path(__file__).resolve().parents[2] / "Tests/vos.Service.Ecotone.Tests/ReferenceCases/routes.json"

VILLAGES = 12
BLOCK_METRES = 100
SHIFT_METRES = 15
HOME_FROM_THE_STREET_METRES = 12
HOME_FROM_A_CORNER_METRES = 25
STATION_FROM_A_CORNER_METRES = 30
LONGEST_SHORT_DEAD_END_METRES = 80
OUTSIDE = "outside"


def distance(one, other):
    return math.hypot(one[0] - other[0], one[1] - other[1])


def nearest_on(line, point):
    (start, end), length = line, distance(*line)
    along = ((point[0] - start[0]) * (end[0] - start[0]) + (point[1] - start[1]) * (end[1] - start[1])) / length
    along = min(max(along, 0), length)
    foot = tuple(start[axis] + (end[axis] - start[axis]) * along / length for axis in (0, 1))
    return along, distance(foot, point)


def beside(line, along, side):
    (start, end), length = line, distance(*line)
    return (
        round(start[0] + ((end[0] - start[0]) * along - (end[1] - start[1]) * side) / length, 2),
        round(start[1] + ((end[1] - start[1]) * along + (end[0] - start[0]) * side) / length, 2),
    )


def nearest_street(lines, point):
    return min(range(len(lines)), key=lambda line: nearest_on(lines[line], point)[1])


def village(chance):
    size = chance.randint(4, 7)
    corners = {
        (column, row): tuple(round(BLOCK_METRES * at + chance.uniform(-SHIFT_METRES, SHIFT_METRES), 2) for at in (column, row))
        for column in range(size)
        for row in range(size)
    }
    kept_share = chance.uniform(0.5, 0.75)
    streets = [
        (one, other)
        for one in corners
        for other in ((one[0] + 1, one[1]), (one[0], one[1] + 1))
        if other in corners and chance.random() < kept_share
    ]
    lines = [(corners[one], corners[other]) for one, other in streets]

    plots = []
    for street, line in enumerate(lines):
        places = range(HOME_FROM_A_CORNER_METRES, int(distance(*line)) - HOME_FROM_A_CORNER_METRES, 10)
        for along in chance.sample(places, min(len(places), chance.randint(0, 2))):
            point = beside(line, along, chance.choice((-1, 1)) * HOME_FROM_THE_STREET_METRES)
            if nearest_street(lines, point) == street:
                plots.append({"street": street, "point": point, "homes": chance.randint(1, 6)})

    joined = sorted({corner for street in streets for corner in street})
    entrances = chance.sample(joined, chance.randint(1, 3))
    wet = sorted(chance.sample(range(len(streets)), len(streets) // 6))
    return corners, streets, lines, plots, entrances, wet


# Halfway between the places a home can have, so that the station never shares its point on the street.
def station_in(chance, lines):
    return chance.choice([
        {"street": street, "point": point}
        for street, line in enumerate(lines)
        for along in range(STATION_FROM_A_CORNER_METRES, int(distance(*line)) - STATION_FROM_A_CORNER_METRES, 10)
        for point in (beside(line, along, HOME_FROM_THE_STREET_METRES),)
        if nearest_street(lines, point) == street
    ])


def network_of(streets, lines, plots):
    network = nx.Graph()
    for street, (one, other) in enumerate(streets):
        stops = [(0, one), (distance(*lines[street]), other)]
        stops += [(nearest_on(lines[street], plot["point"])[0], ("plot", at)) for at, plot in enumerate(plots) if plot["street"] == street]
        stops.sort(key=lambda stop: stop[0])
        for (metres, here), (next_metres, there) in zip(stops, stops[1:]):
            network.add_edge(here, there, metres=next_metres - metres, street=street)
    return network


def reached_from(network, starts):
    return nx.multi_source_dijkstra_path_length(network, set(starts), weight="metres") if starts else {}


def longest_drive(streets, lines, plots, entrances, station):
    network = network_of(streets, lines, [*plots, station])
    from_entrances = reached_from(network, entrances)
    from_station = reached_from(network, [("plot", len(plots))])
    drives = [from_station.get(("plot", at)) for at in range(len(plots)) if ("plot", at) in from_entrances]
    return None if None in drives else max(drives)


def expected(streets, lines, plots, entrances, wet, station):
    network = network_of(streets, lines, plots)
    routes = reached_from(network, entrances)
    reached = {("plot", at): plot["homes"] for at, plot in enumerate(plots) if ("plot", at) in routes}
    homes_reached = sum(reached.values())

    def homes_lost(ways):
        return sum(homes for plot, homes in reached.items() if plot not in ways)

    from_outside = network.copy()
    from_outside.add_edges_from((OUTSIDE, entrance) for entrance in entrances)
    from_outside = from_outside.subgraph(nx.node_connected_component(from_outside, OUTSIDE)).copy()
    behind, dead_ends = set(), []
    for one, other in list(nx.bridges(from_outside)):
        if OUTSIDE in (one, other):
            continue
        cut = from_outside.copy()
        cut.remove_edge(one, other)
        inner = other if nx.has_path(cut, OUTSIDE, one) else one
        lost = cut.subgraph(nx.node_connected_component(cut, inner))
        homes_there = [plot for plot in reached if plot in lost]
        if homes_there and sum(reached[plot] for plot in homes_there) < homes_reached:
            behind.update(homes_there)
        if homes_there and nx.is_tree(lost):
            inside = nx.single_source_dijkstra_path_length(lost, inner, weight="metres")
            metres = from_outside[one][other]["metres"] + max(inside[plot] for plot in homes_there)
            dead_ends.append((metres, set(homes_there)))

    in_a_short_dead_end = set()
    for plot in behind:
        around = [metres for metres, homes_there in dead_ends if plot in homes_there]
        if around and max(around) <= LONGEST_SHORT_DEAD_END_METRES:
            in_a_short_dead_end.add(plot)

    dry = network.copy()
    dry.remove_edges_from([(one, other) for one, other, street in network.edges(data="street") if street in wet])
    return {
        "plotsNotReached": [at for at in range(len(plots)) if ("plot", at) not in routes],
        "homesReached": homes_reached,
        "meanRouteMetres": sum(routes[plot] * homes for plot, homes in reached.items()) / homes_reached,
        "longestRouteMetres": max(routes[plot] for plot in reached),
        "longestDriveFromTheStationMetres": longest_drive(streets, lines, plots, entrances, station),
        "homesBehindOneStreet": sum(reached[plot] for plot in behind - in_a_short_dead_end),
        "homesInAShortDeadEnd": sum(reached[plot] for plot in in_a_short_dead_end),
        "homesThatDependOnOneEntrance": max(
            homes_lost(reached_from(network, [entrance for entrance in entrances if entrance != blocked])) for blocked in entrances
        ),
        "longestDeadEndMetres": max((metres for metres, _ in dead_ends), default=0),
        "homesCutOffByTheStorm": homes_lost(reached_from(dry, entrances)),
    }


def main():
    cases = []
    chance, chance_of_the_station = random.Random(8673), random.Random(8674)
    while len(cases) < VILLAGES:
        corners, streets, lines, plots, entrances, wet = village(chance)
        network = network_of(streets, lines, plots)
        if not any(("plot", at) in reached_from(network, entrances) for at in range(len(plots))):
            continue
        station = station_in(chance_of_the_station, lines)
        cases.append({
            "streets": lines,
            "entrances": [corners[entrance] for entrance in entrances],
            "plots": [{"point": plot["point"], "homes": plot["homes"]} for plot in plots],
            "station": station["point"],
            "streetsUnderWater": wet,
            "longestShortDeadEndMetres": LONGEST_SHORT_DEAD_END_METRES,
            "expected": expected(streets, lines, plots, entrances, wet, station),
        })
    OUTPUT.parent.mkdir(exist_ok=True)
    made_with = json.dumps(f"NetworkX {nx.__version__}")
    villages = ",\n".join(json.dumps(case) for case in cases)
    OUTPUT.write_text(f'{{"madeWith": {made_with}, "villages": [\n{villages}\n]}}\n', encoding="utf-8")
    print(f"{len(cases)} cases written to {OUTPUT}")


if __name__ == "__main__":
    main()
