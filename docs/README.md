# VillageOS API — Documentation

Guides and references for the client-facing side of VillageOS. New here? Start with the
[repository README](../README.md) for what this project is and how to build it, then use the
map below.

## Start here

| Doc | For | What it covers |
|-----|-----|----------------|
| [FIELD_GUIDE.md](FIELD_GUIDE.md) | Everyone | The whole platform in one document: what it is and why, the model, how every change is judged, services, pipelines, the web console and the command line page by page and command by command, installing and running it, and the inside of the console with the page-authoring contract. Written in plain language for a technical or a lay reader. |

## Client tools

| Doc | For | What it covers |
|-----|-----|----------------|
| [PIPELINE_PLAYGROUND.md](PIPELINE_PLAYGROUND.md) | Anyone exploring the Pipelines page | How to load and use the ready-made example pipelines and services that exercise the Trellis Pipelines page. |
| [../vos.Hypha/README.md](../vos.Hypha/README.md) | Anyone giving an assistant in a chat application a model to work with | How to run the MCP server on one machine or for many people, how a person connects their chat application, the tools it offers, and how to add one. |
| [../vos.MyceliumClient/README.md](../vos.MyceliumClient/README.md) | Engineers writing a program that calls the Mycelium | The shared client library Taproot and Hypha reach the Mycelium through. |

## Platform concepts

Approachable for a general reader as well as an engineer.

| Doc | What it covers |
|-----|----------------|
| [RELATIONSHIP_SERVICES.md](RELATIONSHIP_SERVICES.md) | How a relationship written along a predicate that names a connection calls a microservice ("handled predicates"), and the built-in `is` inheritance. |
| [METABOLISM.md](METABOLISM.md) | The consume/produce simulation service behind the `consumes` / `produces` predicates. |
| [TRIBUTARY.md](TRIBUTARY.md) | Pulling data in from external HTTP APIs (with JSONata response transforms) as configuration, not code. |
| [DELTA.md](DELTA.md) | The endpoint-registration service that checks data-source registrations against the model's template tree. |
| [MODELBRIDGE.md](MODELBRIDGE.md) | The generic bridge between a pipeline and the model (read a property, or write a computed result back). |
| [TEMPORAL_READS.md](TEMPORAL_READS.md) | How "what is true now" and "what was true at a past moment" are served from different places, and why current-state reads stay fast however long the history grows. |
| [LAND_INTAKE.md](LAND_INTAKE.md) | Taking in a piece of land and analysing it — the intake wizard, the public pages, open-data discovery, the site analysis with its calculations worked through, and what guards a route a stranger may post to. Written for a general reader; render to a print-ready PDF with [tools/docs-pdf](../tools/docs-pdf/). |
| [FORAGE.md](FORAGE.md) | The discovery service: how a site is matched to the data sources that cover it, how each source's calls are planned for the discovery drawing, and how what came back is recorded. |

## Authoring microservices

Reference material for engineers building or hosting services. Denser by design.

| Doc | What it covers |
|-----|----------------|
| [SERVICE_AUTHORING.md](SERVICE_AUTHORING.md) | The contract for writing your own handler in any language (HTTP and one JSON Web Token signed on the P-256 elliptic curve), with a reference implementation in each of C#, Go, Node, Python and Rust. |
| [SERVICE_CONTRACT.md](SERVICE_CONTRACT.md) | The exact wire contract: endpoints, subscribing to the model's event stream, and the kinds of write a service sends back. |
| [SERVICES.md](SERVICES.md) | The reference for the shared C# service host and the services built on it. |
| [../deploy/README.md](../deploy/README.md) | How a deployment routes requests: the reverse proxy that splits the hostnames, what each service must bind, and the origin the public form posts from. |
| [../deploy/TUNNEL.md](../deploy/TUNNEL.md) | Reaching a deployment on a machine with no public address: what the Cloudflare account holder sets up, written for someone with no prior Cloudflare knowledge. |

> These files are also published to the
> [VillageOS API Wiki](https://github.com/ReGen-Villages/VillageOS-API/wiki), which is
> generated from them on every build of `develop`. Edit the file here; a page edited in the wiki
> browser is overwritten by the next build. See [tools/docs-to-wiki](../tools/docs-to-wiki/).
