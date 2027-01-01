# Ecotone

**Checks the village drawn on a site, as a pipeline step: ways for fire engines, fire water and hydrants, the sewer, the sensor network, the sky seen from the streets and the wildfire ring.**

A pipeline hands Ecotone a SiteStudy on its `subject` input. Ecotone reads the study, the streets, plots, entrances and
places drawn on it, its site's height and storm grids, and the tables that apply where the site lies. Every kind and
predicate is found through the role that binds it, and a model that does not declare one of them fails the run with its name.

**It works out only what needs shapes or routes.** Whatever is plain arithmetic on its figures is a derived figure in the
model, so it follows a changed assumption at once: the drive in minutes, the volume of fire water, the length of the sewer.

**A missing input leaves the figures of its own check unknown,** and the other checks are still worked out.

**The study names each table the checks read** along `usesTable`, so a page can show how far that table is sourced. A table
that does not apply, or that leaves out a figure it needs, is not named.

| Check | What is worked out | Unknown without |
|---|---|---|
| Ways for fire engines | The homes reached, and each way from an entrance and from the fire station, along streets at least as wide as the lane; homes behind one street, homes that depend on one entrance, homes the storm cuts off, and a length of street to raise that is enough to join every home | an entrance; a lane, from the rule or stated. The storm figures need the site's storm grids, and the homes behind one street need the limit on dead ends |
| Fire water and hydrants | The flow and hours of the building that needs most, and hydrants along the streets so that no building is too far from one | a fire flow table and a hydrant spacing table that apply where the site lies |
| Sewer | Pipes under the streets that fall towards the end point, with size, fall, depth and peak flow, where a pump is needed, and whether the largest size carries the flow | heights, people in a home, a table of pipe sizes, an end point |
| Sensor network | Places for the devices, gateways within radio range, and a cable along the streets. The study states how many soil sensors, valves, pump controllers and turbine monitors it needs; the monitors stand on the first turbine places shown | one of these numbers, the choice of climate or water sensors, the food land, the village's size |
| Sky | The share of the sky seen from the streets between the homes | the footprint or the levels of a kind of home |
| Wildfire ring | The ring round the plots kept free of fuel, its area, and the area outside the site | the width of the ring |

**The lane** is the greater of the width a person stated and the narrowest lane the rule allows, so a stated width never
opens a street the rule closes. Hydrants keep off streets too narrow for the wider lane beside them.

**The sewer ends** on the street nearest to the village's own plant where one is drawn, else at the lowest entrance when the
public sewer connection is included.

**Homes are taken as rectangles** in the middle of their plot, because only plots are drawn. The sky figure compares
layouts and is no forecast.

**Writes.** Hydrants, pipes, gateways and devices are Things the study holds. Each is found again by its kind and number,
also in a promoted project where identifiers differ. A run writes only what differs, in one request, and one that is no
longer needed loses its `has`. `infrastructureCheckedAt` is the model's time read before the study, so a village drawn
during a run starts one more. Without a drawn village every figure and the time are taken back.

**Failures.** A model or a clock that cannot be read, and a model that cannot take the writes, can be tried again, and
nothing is written. A refusal fails the run.

**Compared with other programs.** The tests hold recorded cases from two published programs, made by the scripts in
[tools/infrastructure-reference-cases](../tools/infrastructure-reference-cases/README.md):

- NetworkX, for the ways from the entrances, the longest drive from the station, the homes behind one street, dead ends, the
  dependence on one entrance and the homes the storm cuts off.
- EPA SWMM, for the flow a pipe carries and the steepest fall it may have. It takes the depths of the pipes as given, so it cannot
  judge them.

The depths are held by hand calculations, and by rules checked on whole sewers in the villages recorded for NetworkX: cover wherever
the height of the ground is read along a pipe, no pipe above or narrower than one that arrives, none deeper than these two ask for,
and the sewage of every joined home at the end point.
