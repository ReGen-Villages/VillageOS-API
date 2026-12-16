# docs-to-wiki

Generates wiki pages, in the Azure DevOps wiki format, from a repository's own markdown. The
platform repository publishes them to its project wiki with `publish-wiki.js`; this repository's
build converts them for the GitHub wiki with [`tools/wiki-mirror`](../wiki-mirror/).

Every wiki page is produced from a file listed in a manifest, so a page always says what the
document it is built from says.

The manifest names the wiki to publish to, so a repository that keeps its own documentation
supplies a manifest and the path to it rather than carrying a copy of this tool. This repository's
manifest is [`wiki-map.json`](wiki-map.json).

**Do not edit pages in the wiki browser.** Edits are overwritten on the next `develop` build,
and each generated page says so at the top. Edit the document in `docs/` instead.

## What it does

`docs-to-wiki.js <repo-root> <manifest> <output-dir>` writes a complete wiki tree and, for each page:

- **Adds a banner** naming the source document, so a reader knows where to make a change.
- **Converts diagrams** — a fenced ` ```mermaid ` block becomes the `::: mermaid` block the
  DevOps wiki renders. Ordinary code fences are untouched.
- **Rewrites cross-document links** — `[Tributary](TRIBUTARY.md)` becomes
  `[Tributary](/Services/Tributary)` when the target is a mapped document, and a link to the
  file in the repository when it is not (a licence, a tool's README).
- **Relabels file-name links** — a documentation index that writes `[FIELD_GUIDE.md](FIELD_GUIDE.md)`
  reads as `[Field Guide](/Field Guide)` on the wiki.
- **Translates heading anchors** — the two systems turn a heading into an anchor differently: `1. Getting
  Started` is `#1-getting-started` in the repository and `#1.-getting-started` on the wiki.
  Anchors are translated from the target document's real headings, and an anchor that matches
  no heading is left alone rather than guessed at.
- **Copies images** into the wiki's `.attachments` folder and repoints them. Each image is copied
  under a name made of its stem, a short digest of its bytes and its extension, and every page links
  that name: the wiki's attachment API creates and never replaces, so a changed image has to arrive
  as a new attachment. Unchanged bytes keep their name; superseded attachments stay on the wiki,
  unlinked.

The output directory is emptied before anything is written, so it has to be outside the
repository. A path inside it is refused rather than obeyed.

## The manifest

A manifest has a `wiki` block and two lists: `pages` (document → wiki page, in the order they
should appear) and `excluded` (documents that deliberately have no page, each with a reason).

```json
{
  "wiki": {
    "organisation": "https://dev.azure.com/ReGenVillages",
    "project": "VillageOS-API",
    "repository": "VillageOS-API",
    "repositoryFileAddress": "https://github.com/ReGen-Villages/VillageOS-API/blob/develop/",
    "name": "VillageOS-API-Wiki",
    "removeUnlistedPages": true
  }
}
```

`organisation` and `project` say where the wiki lives; `repository` is the name the banner gives;
`repositoryFileAddress` is the address a repository-relative path is appended to, for the banner
and for links to files that have no wiki page; `name` is the wiki published to. Each of these is
required — a manifest missing one is refused rather than publishing a page whose banner names
nothing.

`removeUnlistedPages` decides what happens to a page the manifest does not produce. A wiki that is
entirely generated, like this one, removes it. A wiki that also holds pages written on it and
nowhere else sets `false`: there, an unlisted page is somebody's work rather than a leftover, and
the manifest cannot tell the two apart.

The generator refuses to run when a markdown file the repository carries is in neither list, and a
test asserts the same for this repository. That is the guard: a new document cannot be added
without someone deciding whether it belongs on the wiki.

Only material that originates in the repository is published.

## Tests

```bash
cd tools/docs-to-wiki
node --test
```

The transforms take input and return output, holding nothing, and are tested directly; the build runs these tests every time.

## How it is published

`publish-wiki.js <manifest> <generated-dir>` writes the tree to the wiki through its REST API: it
uploads the attachments, writes each page (parents before children), and — where the manifest asks
for it — removes pages no document produces (deepest first, so a parent never goes while a page
beneath it is still there). A page whose content already matches is left alone, so a build that changes no
documentation adds no revisions.

This repository's build runs the generator and `tools/wiki-mirror` on every build and never
`publish-wiki.js`: the step *Generate and convert the wiki pages, and prove the publishing token* in
[`azure-pipelines.yml`](../../azure-pipelines.yml) writes the GitHub pages, and on `develop` the
step *Publish the wiki to GitHub* pushes them. `publish-wiki.js` is what the platform repository's
build runs to publish its own project wiki.

### Why the API and not git

A project wiki *is* a git repository, so pushing to it needs a token with the **Code** scope —
which on a classic personal access token means write access to every repository in the
organisation, in order to publish one wiki. The REST API needs only **Wiki: Read & Write**,
which grants exactly what its name says. The platform build's `AZURE_DEVOPS_PAT` therefore needs
the Wiki scope; this repository's build carries no Azure DevOps token.

The cost is page ordering: the wiki keeps that in `.order` files that only the git path can
write, so the wiki orders pages itself and this tool does not generate them. Content, images
and removals are unaffected.

### When the token is refused

The run stops and says so, naming `AZURE_DEVOPS_PAT` rather than whatever it was sending at the
time. The refusals read differently because they need different fixes:

| What the run says | What to do |
| --- | --- |
| `AZURE_DEVOPS_PAT has no value` | The variable is not set on this pipeline. |
| `AZURE_DEVOPS_PAT was never substituted` | The variable is not defined, **or the run predates its definition** — a run resolves its variables when it is queued, so re-running a job cannot pick up a value saved since. Queue a new run. |
| `the wiki refused the token` / `answered with a sign-in page` | The token is wrong, expired, scoped without Wiki: Read & Write, or was created in another organisation. |

The last of these is why a write is checked for more than a success status. Azure answers a write it
will not accept with a redirect to sign-in; following it lands on an HTML page, and a page is a 200.
A run that asked only whether the response was ok would publish nothing and report that it had
published everything, so the wiki would stop changing while the build kept passing.

## Related

[`tools/wiki-mirror`](../wiki-mirror/) converts the generated pages for the GitHub wiki.
