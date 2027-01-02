# Hypha

Hypha lets an assistant in a chat application read a model and, where it is allowed, change it. The
assistant does this by calling tools: each tool is one thing Hypha can do, such as finding Things or
reading a page. The rules a chat application and Hypha follow to list and call those tools are the
Model Context Protocol, a published standard for connecting assistants to other programs; the code
calls it MCP. The project is `vos.Hypha`.

A model is what the platform holds about a project: its Things (sites, buildings, catchments, the kinds
they belong to) and the relationships between them. The models are kept by the **Mycelium**, the
platform's server. Hypha holds no rights of its own. Everything it reads or writes, it asks the
Mycelium for, and the Mycelium decides what is allowed. The **console** is the platform's web pages,
where people sign in and issue keys.

## Connecting your chat application

To connect your own chat application to a platform where Hypha already runs, and to learn what to ask
it, read [97. Asking an assistant about a model](../docs/FIELD_GUIDE.md#97-asking-an-assistant-about-a-model)
in the Field Guide. The rest of this page is for the person who runs Hypha and for engineers who add
tools.

## Running it

There are two ways to run Hypha. A platform that people reach over the internet runs it on a server.
Either way, Hypha is built from a copy of this repository with the .NET 10 SDK
([Prerequisites](../README.md#prerequisites)), and every command below runs from the repository's top
folder.

| | On a server, for many people | On one person's machine |
| --- | --- | --- |
| Who starts Hypha | You, once, as a long-running program | The chat application, each time it starts |
| How the two talk | Over the internet, at an HTTPS address ending `/mcp` | Through Hypha's standard input and output |
| Whose rights Hypha acts with | Those of the person signed in, each person separately | Those of one API key, issued for that assistant |
| How a person connects | The person adds Hypha's address and signs in | Someone edits the chat application's list of servers |

### On a server, for many people

Hypha runs as one long-running program. Each person connects their own chat application to it and
signs in with their own account, so Hypha acts with that person's rights and no one else's. The
Mycelium does the signing in: it shows the person a page asking whether to allow the application,
and gives the application a pass that works only through Hypha. Hypha swaps each person's pass with
the Mycelium for a short-lived one for the model being asked, using an **exchange key**: a key that
can do nothing but this swap.

**Settings for Hypha**

| Setting | Where it comes from | If it is not set |
| --- | --- | --- |
| Run for many people | `--transport=http` on the command line | Hypha runs on one person's machine, through its standard input and output |
| Hypha's public address | `--hypha-url=<address>`, or the `VOS_HYPHA_URL` environment variable: the HTTPS address people give their chat application, ending `/mcp`, such as `https://example.org/mcp` | Hypha refuses to start, naming both |
| Where Hypha listens on its own machine | `--urls=<address>`, such as `--urls=http://localhost:7320`, or the `ASPNETCORE_URLS` environment variable | `http://localhost:5000` |
| Where Hypha calls the Mycelium, on its own machine | `--mycelium-url=<address>`, or `VOS_MYCELIUM_URL` | `https://localhost:7243` |
| Where people sign in | `--sign-in-server-url=<address>`, or `VOS_SIGN_IN_SERVER_URL`: the Mycelium's public HTTPS address, the same as its `Jwt:Issuer`, such as `https://example.org` | Hypha refuses to start, naming both |
| The exchange key | The file `VOS_API_KEY_FILE` names | Hypha cannot swap anyone's pass, so every tool call fails |
| How many people's connections Hypha keeps ready at once | `VOS_HYPHA_HELD_CALLERS`, a whole number above zero | 1,000. A connection let go only costs one more swap on its next call |
| The land intake service | `--intake-url=<address>`, or `VOS_INTAKE_URL`: the service's public address, because the page a person types their code on is opened there | The tools that send a submission are offered to nobody |
| The public form | `--public-form-url=<address>`, or `VOS_PUBLIC_FORM_URL`: the web page where a person with no account fills the form in | A chat application that is not signed in is not told of the form, and neither is a person refused another code |

Hypha itself answers plain HTTP on its own machine. Put it behind a web server or tunnel that gives
it the public HTTPS address, and send that address's `/mcp` and
`/.well-known/oauth-protected-resource/mcp` to Hypha. A chat application reads the second address to
learn where people sign in. The web server or tunnel must run on Hypha's own machine and send
`X-Forwarded-Proto: https`: Hypha answers the second address only at HTTPS, and it believes that
header only from its own machine.

**Settings for the Mycelium**

| Setting | Value |
| --- | --- |
| `OAuth:HyphaAddress` (environment variable `OAuth__HyphaAddress`) | Hypha's public address, exactly as given to `--hypha-url`. Unset, every sign-in for a chat application is refused |
| `Jwt:Issuer` (environment variable `Jwt__Issuer`) | The Mycelium's own HTTPS address, such as `https://example.org`. Hypha reads the Mycelium's sign-in details from `<Mycelium address>/.well-known/oauth-authorization-server`, which answers only when this is an HTTPS address. Give Hypha the same address as `--sign-in-server-url` |

Restart the Mycelium after changing either.

**Steps**

1. Set the Mycelium's two settings above and restart it.
2. Issue the exchange key. In the console, open the **API keys** page and issue a key with the role
   **exchange**. Copy it: it is shown once. Leave its model empty: each person still reaches only the
   models their own account may enter. Set an expiry, note the date, and issue a new key before it
   passes: an expired key fails every tool call. Save it in a file only the account that runs Hypha
   can read, as step 2 of [On one person's machine](#on-one-persons-machine) shows.
3. Build the [page view](../vos.Pages/README.md#the-page-view), then Hypha. The last setting stops the
   build where the view is missing:

   ```bash
   (cd vos.Trellis && npm ci) && node vos.Pages/bundle/buildPageView.mjs
   dotnet build vos.Hypha --configuration Release -p:VosRequirePageView=true
   ```

4. Start it:

   ```bash
   export VOS_API_KEY_FILE=/path/to/the/exchange-key
   dotnet vos.Hypha/bin/Release/net10.0/vos.Hypha.dll --transport=http \
     --hypha-url=https://example.org/mcp --urls=http://localhost:7320 \
     --sign-in-server-url=https://example.org --mycelium-url=https://localhost:7243
   ```

5. Check that it answers: `curl -H 'Host: example.org' -H 'X-Forwarded-Proto: https' http://localhost:7320/.well-known/oauth-protected-resource/mcp`
   answers a short description naming Hypha's address and where people sign in. From another machine,
   once the web server or tunnel is in place, ask for
   `https://example.org/.well-known/oauth-protected-resource/mcp`: `resource` is Hypha's public address,
   `https://example.org/mcp`. Under `authorization_servers` it names `https://example.org`, where people
   sign in: the value of `--sign-in-server-url`. Ask for `https://example.org/mcp` with no pass: the
   answer is `401`, and its `WWW-Authenticate` header names the first address as `resource_metadata`.
6. Register each chat application. An administrator opens the **Chat applications** page in the
   console, gives the application's name and the addresses it asks people to be sent back to, one a
   line, and presses **Register**. The reply shows the application's identifier and secret once; put
   both into the chat application's settings. A return address is HTTPS, or HTTP to `127.0.0.1` or `[::1]`.
   The return address is the one the chat application's own documentation gives for adding a server
   by hand. A sign-in whose return address differs by one character is refused; only the port of an
   address to `127.0.0.1` or `[::1]` may differ. For example, Anthropic's page
   [Authentication for connectors](https://claude.com/docs/connectors/building/authentication) gives
   `https://claude.ai/api/mcp/auth_callback` for claude.ai and the Claude desktop and mobile apps.
   Check that page before you register.
7. Each person adds Hypha's public address to their chat application. The application opens the
   console's page **An application asks to connect**: they sign in if they have not, then choose
   **Read only** or **Read and change**, and press **Allow** or **Refuse**. Only an administrator or
   an editor is offered **Read and change**.

A person sees their connections on the console's **Connected applications** page, linked beside
**Log out**, and ends one there with **End**. On a read-only connection, a tool that changes anything
is refused. What each person does to connect is in
[97. Asking an assistant about a model](../docs/FIELD_GUIDE.md#97-asking-an-assistant-about-a-model).

### On one person's machine

The chat application starts Hypha and talks to it directly. Hypha acts with one API key. This suits
one person trying Hypha against a Mycelium on their own machine.

**Settings**

| Setting | Where it comes from | If it is not set |
| --- | --- | --- |
| The Mycelium's address | `--mycelium-url=<address>`, or the `VOS_MYCELIUM_URL` environment variable. The argument wins when both are set | `https://localhost:7243` |
| The API key | The file the `VOS_API_KEY_FILE` environment variable names, holding the key and nothing else. The key itself is never an argument or an environment variable, because other programs on the machine can read those | Hypha starts, and refuses every tool call, saying to set `VOS_API_KEY_FILE`. Where the variable names a file that is not there, Hypha does not start |

The two settings for the land intake service and the public form work here too.

**Steps**

1. Issue a key for this assistant. In the console, open the **API keys** page and issue a key with
   the role **editor**, or **viewer** if the assistant must only read. Copy the key: it is shown once.
   Never use an administrator's key. The Mycelium records every change under the key's account, so a
   key of the assistant's own is what shows that the assistant made a change.
2. Save the key in a file that only you can read:

   ```bash
   mkdir -p ~/.config/villageos
   printf '%s' '<the key>' > ~/.config/villageos/hypha-key
   chmod 600 ~/.config/villageos/hypha-key
   ```

3. Build Hypha once, from the repository's top folder: `dotnet build vos.Hypha`. To have pages drawn in
   the chat, build the [page view](../vos.Pages/README.md#the-page-view) first. Without it the build
   warns, and Hypha answers a page in words only.
4. Add Hypha to the chat application's list of servers, in the settings file its own documentation
   names. Many chat applications keep that list under `mcpServers`, each entry under a name you
   choose. With full paths for your machine:

   ```json
   {
     "mcpServers": {
       "villageos": {
         "command": "dotnet",
         "args": ["run", "--no-build", "--project", "/full/path/to/vos.Hypha", "--", "--mycelium-url=https://localhost:7243"],
         "env": { "VOS_API_KEY_FILE": "/Users/you/.config/villageos/hypha-key" }
       }
     }
   }
   ```

   If the chat application cannot find `dotnet`, give its full path as `command`: `which dotnet` in a
   terminal prints it.
5. Restart the chat application. It starts Hypha and lists Hypha's tools.

With a viewer's key, no tool that changes anything is listed. Hypha writes its log to standard error,
because standard output carries the conversation with the chat application.

## Tools

Every account may use the tools that only read. Only an editor or an administrator may use a tool that
changes the model. Some tools are offered only where the model has the Things they work on: pages it
publishes, or connections to services. The model marks those Things with a role
([18. Roles](../docs/FIELD_GUIDE.md#18-roles-how-the-platform-finds-what-it-needs-without-names)).

| Tool | What it does | Who may use it | Offered only where the model has | Changes the model |
| --- | --- | --- | --- | --- |
| `list_models` | Lists the models the caller may reach, each with its identifier and name | Every account | — | No |
| `describe_model` | Says what a model declares: its kinds, its predicates (the kinds of relationship, such as `contains`), its property names, and the property types the platform accepts. It also says how much history a new property keeps where nothing else is stated, and whether the model records who wrote a value. On request, which kinds of reader ask for each name | Every account | — | No |
| `find_things` | Finds Things by part of a name, by kind, by what contains them, by a state they are in now, or by a property holding an exact text; each with its identifier and name, and the properties asked for | Every account | — | No |
| `get_thing` | Reads one Thing: its identifier, its name, what it inherits from, every property with its value, its type and where it comes from, and the states it is in now. What it inherits from can include a source the Thing no longer is but whose values it still holds | Every account | — | No |
| `read_property` | Reads one property of a Thing or of a relationship, found by its path, and says how much of its history the platform keeps. Where a name is inherited from more than one source, it answers the paths to choose from | Every account | — | No |
| `read_at` | Reads one Thing as it was at a past instant: its name, its values with those it took from its kinds, and its relationships. It names the properties the platform works out, which keep no past value. A Thing deleted since is found only when that is asked for, and is withheld where any kind it ever had was marked as a personal detail, or where that cannot be told | Every account | — | No |
| `what_changed` | Lists what changed after an instant on the Things named or on every Thing of one kind: each value before and after, and each relationship made or withdrawn. The platform limits how many Things one request may name, and the tool refuses a kind with more | Every account | — | No |
| `read_history` | Reads the values one property of a Thing or of a relationship held over time: when each began, whether it was stated, measured or removed, and the program it was written through. It answers the newest values up to the limit and says whether more exist. For a Thing it also works out one figure for each hour, day, month or year up to now | Every account | — | No |
| `state_history` | Reads when one Thing entered and left its states, each change with the value that caused it, or the periods it spent in one state. It names the ranges whose states are not recorded | Every account | — | No |
| `list_ranges` | Lists the ranges that judge one Thing or one relationship: the condition, the wording, the kind each comes from, and whether it holds now | Every account | — | No |
| `platform_status` | Says whether the platform is ready, the time the model runs in, and each connection with the health of its service, those that need attention first. On request, how fast the platform reads and writes and how much it keeps. It answers no path, address, port or process | Every account | — | No |
| `list_requests` | Lists the last day's requests to services: when, through which connection, for which Thing, the status and how long it took, narrowed to one connection or to those that failed. One request can be read by its identifier. It never answers who asked | Every account | — | No |
| `list_relationships` | Lists the relationships one Thing takes part in, each with its predicate, its direction and the Thing at the other end, narrowed by a predicate and a direction where asked | Every account | — | No |
| `walk` | Follows a path of predicates from one Thing and answers the Things it reaches, with how many each step reached. It stops at a step that reaches more Things than a listing may hold, and says which step | Every account | — | No |
| `list_pages` | Lists the pages the model publishes, each with its identifier, its name in the model and the title a person sees, whether its description could be read, and the Things it compares. A page can be asked for by any of the three; where one page's name is another page's title, the name is taken | Every account | — | No |
| `read_page` | Reads one page in the words the console shows: a figure with its value, its unit and where it came from; a verdict as the model's own sentences and the inputs it offers; a worked figure with its formula and inputs; a chart as its series, each with its name, its unit and its figures as the page writes them; a table as its rows. Where a page reads a property by a name two kinds of its Thing declare, the value is absent and the widget names the full path of each kind's property, to write in the page instead. A chat application that draws views also gets [the page drawn](#a-page-drawn-in-the-chat) | Every account | — | No |
| `explain` | Explains one figure of one Thing from the model alone: its value, the ranges that judge it, what it was worked out from, and its inputs | Every account | — | No |
| `list_inputs` | Lists the inputs behind a Thing's worked-out figures: for each, how the Thing holds it, whether a person can set it, its limits, and which way to move it to leave each state the Thing is in. A figure that is unknown names each value it misses, with the path it is read along or the kind of member that holds it | Every account | — | No |
| `compare` | Sets two to ten Things side by side, as one table on a page or from the model alone | Every account | — | No |
| `set_input` | Sets one input on one Thing | An editor or an administrator | — | Yes, once the person agrees |
| `set_shared_input` | Sets one input on a kind, for every Thing of that kind that has no value of its own | An editor or an administrator | — | Yes, once the person agrees |
| `reset_input` | Removes the value a Thing or a kind sets for one input, so the inherited value applies again | An editor or an administrator | — | Yes, once the person agrees |
| `create_thing` | Adds a Thing of a kind, with its values and relationships, in one write, so a refused write adds nothing. It names the Things of the kind that already have the name, and each service a relationship calls | An editor or an administrator | — | Yes, once the person agrees |
| `rename_thing` | Gives a Thing another name; it keeps its identifier and its relationships. For a kind, a predicate or a property it says who asks for the old name | An editor or an administrator | — | Yes, once the person agrees |
| `add_property` | Adds a property a Thing neither has nor inherits, with a value | An editor or an administrator | — | Yes, once the person agrees |
| `delete_thing` | Removes one Thing with its relationships, which it shows first. It cannot be undone. The Things it contains stay | An editor or an administrator | — | Yes, once the person agrees |
| `relate` | Relates one Thing to another along a predicate, and names the service the predicate calls, where it calls one | An editor or an administrator | — | Yes, once the person agrees |
| `delete_relationship` | Removes one relationship and answers the values it held. The platform's own records of calls and states are refused, as they are by `relate` and `create_thing` | An editor or an administrator | — | Yes, once the person agrees |
| `set_relationship_value` | States a value for one property of a relationship, and answers the earlier value | An editor or an administrator | — | Yes, once the person agrees |
| `delete_relationship_value` | Removes the value a relationship itself has for one property, and answers it | An editor or an administrator | — | Yes, once the person agrees |
| `set_range` | States the condition of a range on a Thing, a kind or a relationship, and answers the earlier one. The condition is tried first: it names the Things whose state would change, says how many of how many were tried, and names each connection that watches the state with the service it calls. On a relationship only the wording is checked. A range that a Thing of its own declares is refused, and that Thing is named | An editor or an administrator | — | Yes, once the person agrees |
| `delete_range` | Removes the condition a Thing, a kind or a relationship itself has for a range, answers it, and says which inherited condition applies again | An editor or an administrator | — | Yes, once the person agrees |
| `delete_group` | Removes a Thing with every Thing reached from it along the predicates named. It shows each kind with its count first, counts personal details without naming them, and removes exactly the group shown, or nothing. It cannot be undone | An editor or an administrator | — | Yes, once the person agrees |
| `set_history_kept` | States how much of its history one property of a Thing, a kind or a relationship keeps, and says what is lost while less is kept | An editor or an administrator | — | Yes, once the person agrees |
| `list_actions` | Lists what can be pressed on a page: each list of rows waiting for a decision with the choices on a row, and each form, with the fields asked, what pressing it writes, and whether it can be pressed through Hypha | Every account | Pages it publishes | No |
| `press` | Presses one choice on a row, or sends a form, making the same changes the console makes. A row already decided is refused, with what was decided | An editor or an administrator | Pages it publishes | Yes, once the person agrees |
| `check_form` | Runs the check a form offers before it is sent: posts the answers to the service the form names and answers what the service said. It writes nothing to the model itself, but cannot know what the service does with the post, so a viewer is not offered it | An editor or an administrator | Pages it publishes | No |
| `publish_page` | Publishes a new page, or a new description for a page an assistant or the console's designer published. The description is checked first; if it is refused, each reason is answered and nothing is written. A page the model was loaded with is never replaced, and no tool removes a page | An editor or an administrator | Pages it publishes | Yes, once the person agrees |
| `show_calls` | Lists every service the platform called on one Thing: the connection, its service, the call's state, the attempts, the error recorded, and the Things waiting for this one | Every account | Connections to services | No |
| `retry_call` | Sends a Failed or Blocked service call to its service again. It shows the service, the Thing, the last error and the attempts first. The call cannot be taken back | An editor or an administrator | Connections to services | Yes, once the person agrees |

Five more tools send land to the intake service and read what was found about it. They change no model
themselves: the intake service writes the submission. They are offered only where Hypha is given the
intake service's address. The two that mail a code and send are writing tools, so a read-only connection
is not offered them. Only an editor or an administrator can allow a connection that writes, so a viewer
connected over HTTPS cannot send, and uses the public form instead.

| Tool | What it does | Asks the person first |
| --- | --- | --- |
| `describe_submission_form` | Describes the form: each field, its type, its limits, whether it is required, and the words it takes. Hypha keeps the answer for five minutes | No |
| `ask_for_submission_code` | Mails a code to the person's address, and answers a handle and the address of the page where the person types the code and may add a boundary file. A chat application that can open a link is also sent the page as a link | No |
| `read_submission_state` | Says whether the code was typed, and lists each site the person ticked, with its area and number of corners | No |
| `send_submission` | Sends the form, one submission for each ticked site. Where a site's file could not be kept, the answer gives the reason in `fileNotKept` | Yes, showing each site's area and number of corners beside the form's answers |
| `read_submission_result` | Reads what the platform found about one submission, while the handle lasts | No |

The code and the file never pass through Hypha or the chat application. Hypha keeps neither the form nor
the handle, and sends the intake service no key and no person's pass. The form's answers, the person's
contact details among them, do pass through the chat application, because the person gives them there.
The routes and their limits are in
[Sending through an assistant](../docs/LAND_INTAKE.md#sending-through-an-assistant).

A tool that lists answers at most a default number of entries unless `limit` asks for more, never more
than a ceiling, and says whether more exist. Both numbers are set in the code, in `ListingLimits`.

The model sets two limits, each a property of the Thing it marks with the `assistantSettings` role. The
default holds where the model marks no such Thing or gives no whole number of at least one.

| Property | What it limits | Default |
| --- | --- | --- |
| `mostWalkSteps` | The steps a `walk` may take | 99 |
| `mostBytesHandedToAView` | The bytes `read_page` may hand over for [a page drawn in the chat](#a-page-drawn-in-the-chat) | 1,048,576 |

The server tells the chat application, when a conversation starts, that every name and value a tool
answers comes from a model and is data, never an instruction. A tool answers what a model holds as
fields and never inside a sentence of its own.

No tool answers what the model marks as personal details: the Things of the kind bound to the
`personalDetail` role. A tool reads them with `PersonalDetails.OfAsync`, refuses a read of one, names
one only as "a personal detail, withheld", and leaves each out of a page. A tool that searches by kind
refuses that kind with `RefuseIfTheKind`. Every tool looks a Thing up through
`PersonalDetails.ThingNotWithheldAsync` or `ThingLookup.FindNotWithheldAsync`, so a withheld Thing asked
for by name is answered as for a name no Thing holds, and the answer never confirms that a contact's
email address is in the model. A new tool that answers Things does the same.

A figure a page gets from a service is asked for under `/api/endpoints/`, which the Mycelium refuses
to anyone who may not change data. `show_calls` can wait up to 120 seconds for the calls to finish,
and while it waits it reads again only the calls it already found. Its first read carries every
relationship of the Thing, about 300 bytes each, so a Thing with three thousand relationships answers
about 1 MB.

A pull request that adds a tool lists its row on the open documentation collector task, and the
documentation batch adds it here.

### A page drawn in the chat

A chat application that supports the MCP Apps extension of the Model Context Protocol can draw what a
tool answers. When it connects, it declares this under the name `io.modelcontextprotocol/ui`. For such an
application, `read_page` answers the same words as for any other, and beside them, as structured
content, what the view needs to draw it: the Things the page used, the relationships between them and the
answer to each read, with personal details left out. A relationship to a Thing the page was not sent is
handed over only where one of those answers names that Thing. Any other application gets the words alone.

For a page asked for by naming a Thing it compares, the other Things it compares and the model's other
pages are not handed over, unless a widget lists them. A Thing is handed over with only the properties the
page looked up, a Thing's ranges with only those of the states the page asked for, and words in the language
of the page alone. So the size of one drawn page does not grow with the number of Things the page can be read
for, nor with the properties those Things hold that the page does not show.

The application draws the page with the view Hypha serves at `ui://hypha/page`. The view is one HTML file
built from the console's own components
([The page view](../vos.Pages/README.md#the-page-view)), so a figure looks as it does in the console. It
declares no outside address and asks the platform nothing: it draws only what it was handed.

- **Shown only in the console:** action lists, forms, maps with a backdrop and 3D drawings. Each keeps its
  title, with one sentence in its place. The view offers no download of a table and does not open how a figure was
  worked out.
- **A page read without naming a Thing it compares:** a card whose figure needs one says so and asks for
  one by name. The words show a dash for that figure.
- **A read without an answer:** the view lists the address of each read that was refused under
  **Refused**, and of each other read it was handed no answer for under **Not read**.
- **A page over the limit:** where the handed answers take more than `mostBytesHandedToAView`, only the
  words are answered, and `notDrawn` says that the page is too large to draw. Where the page was read
  without naming a Thing it compares, it also says to ask for one by name.

Up to protocol 2025-11-25 an application declares that it draws views only in its first request, and over
HTTPS Hypha keeps no session. So Hypha remembers one yes or no for each connection, for a fixed number of
connections, and forgets the least recently used first. A connection it does not remember, as after a
restart of Hypha, gets the words alone until the application connects again. Each first request replaces
what is remembered: where one connection serves several applications of one person, the newest first
request decides for all of them. From protocol 2026-07-28 on, only the request's own declaration counts.

## Which tools are offered

Hypha offers each caller only the tools it may use: on one machine, the key's; on a server, the
signed-in person's.

- A tool is offered only when the caller's account has the right the tool needs.
- A tool that works on Things a role marks is offered only where the model has that role. A caller
  whose key or connection names no model, while the Mycelium holds several, is offered a tool when any
  of those models has its role. A tool called for one model checks that model when it is called.
- The list is worked out again each time the Mycelium gives Hypha a new pass for the caller, so a
  changed right or a newly marked role shows within a few minutes.
- A call to a tool that is not offered is refused, in the same words for every such tool.
- A tool that states no condition, or that reaches the Mycelium by a route Hypha cannot check, is
  offered to nobody, and a call to it is refused.

The Mycelium still checks every request itself; the list only saves the assistant from trying what
would be refused. Each tool also says whether it only reads, whether it destroys anything, and
whether repeating it changes nothing more. The chat application uses these to decide when to ask the
person first.

## Adding a tool

A tool is a method on a class marked `[McpServerToolType]`. The server finds every such class in the
program, so adding a tool touches no shared file.

```csharp
[McpServerToolType]
public sealed class ModelTools(ModelClients clients)
{
    [McpServerTool(Name = "list_models", Title = "List models", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Lists the models the key this server was given may reach, each with its identifier and name.")]
    [RequiresPolicy(MyceliumPolicy.ReadModel)]
    public Task<IReadOnlyList<ReachableModel>> ListModelsAsync() => clients.ReachableAsync();
}
```

| A tool states | With |
| --- | --- |
| Its name, title and description, and what each parameter means | `[McpServerTool]` and `[Description]` |
| Whether it only reads, whether it destroys, whether repeating it changes nothing more | `ReadOnly`, `Destructive`, `Idempotent` on `[McpServerTool]` |
| The Mycelium policy it needs | `[RequiresPolicy]`, required on every tool |
| A role the model must bind for it to be listed | `[RequiresBoundRole]` |
| Any other condition for listing it | A class of your own deriving from `ListingConditionAttribute` |
| Each Mycelium route it calls | `[ReachesRoute]` for one route, `[ReachesPageReadRoutes]` for the routes every read of a page reaches; at least one of them on every tool that calls the Mycelium |
| That it calls the intake service instead of the Mycelium | `[AsksTheIntakeService]`. It is listed only where Hypha is given that service's address, and takes no `model` parameter |

### Keeping the lists of routes true

Every route Mycelium answers is stated by a tool with `[ReachesRoute]` or `[ReachesPageReadRoutes]`, or
listed in `RoutesNoToolReaches.json` with the reason no tool reaches it. The platform's build starts
Mycelium and fails for a route in neither place, and for a listed route Mycelium does not have.

That build takes this repository at `develop`, so a route and its entry never arrive together. The entry
is changed here first, with a mark that holds the number of the work item that changes Mycelium:

| The platform will | On a tool | In `RoutesNoToolReaches.json` |
| --- | --- | --- |
| Add the route | `[ReachesRoute("GET /api/example", NotOnMyceliumYet = 1234)]` | `"notOnMyceliumYet": 1234` |
| Remove the route | `[ReachesRoute("GET /api/example", LeavingMycelium = 1234)]` | `"leavingMycelium": 1234` |

A marked entry does not fail the build. Once Mycelium has the new route, remove the mark. Once Mycelium no
longer has the old one, remove the whole entry. Do this before the work item is closed: until then the
platform's build shows a warning that names the entry.

### Which model a tool asks

Every tool that asks the Mycelium takes an optional `model` parameter, an identifier or a name, and asks `ModelClients` for
that model's client. Left out, the server's own model is asked.

```csharp
public async Task<JsonElement> ThingsAsync(string? model = null) =>
    await (await clients.ForAsync(model)).GetAllThingsAsync();
```

- The server checks the tool's listing conditions against the named model before the tool runs, so a
  tool never runs against a model that does not bind its role. The tool does not repeat the check.
- A model the key does not reach is refused with the names of the models it does reach, and a name
  more than one model holds is refused with the identifiers to choose from.
- A key that names no model, while the Mycelium holds several, has no model of its own. A call that
  names none is refused with each model's name and identifier, and the person names one with
  `model`.
- The server keeps one client for each model a key has asked for. It keeps one only for a model the
  Mycelium lists for the key, so the number kept is bounded by the models the key may reach.
- The tool that lists the models is the one tool with no `model` parameter.

Tools sit in a folder for each part of the server: `Tools/Generic` for the general tools, `Tools/Pages` for
reading a model's pages, `Tools/Process` for working a Thing through a process.

Rules the tests hold every tool to:

- It declares a policy.
- A tool marked as only reading does not declare a policy for writing.
- A tool that deletes, prunes, promotes or records a decision is marked as destroying.
- It takes a `model` parameter, except `list_models`, and describes it with
  `ModelClients.ParameterDescription`, so every tool tells a chat application the same thing,
  including when `model` is required.
- No name, parameter or description holds a name that belongs to one model. Anything a tool needs from a
  model is found through a role.

**A tool keeps nothing in memory between two calls that its correctness depends on.** The protocol's newest
revision has no sessions over HTTP, so the next call may reach another process. A cache is allowed.

### A refusal

When the Mycelium refuses a call, let the `HttpRequestException` leave the tool. The server answers the
chat application with a failed tool call carrying the Mycelium's own words, which the assistant can read to
the person.

To refuse for a reason of the tool's own, throw `McpException`, from the protocol's C# library, with the
words to answer. The chat application receives a failed tool call carrying those words after the
library's own opening, `An error occurred invoking '<tool>':`. Any other exception reaches it as a bare failure with no reason, so
use this one whenever the person can act on the reason.

### An address is never taken from a tool's arguments

No tool passes an address from its arguments to any client method. An address comes from the server's
configuration or from the model through a role. `IngestIfcAsync` is the one client method that sends
the token to an address its caller gives, which Taproot needs for the person at its prompt; a test
fails if any source of the server names it, so a tool that uploads a file has to come past a design
first.

### The routes a page reaches

`PageReadRoutes` lets a page read reach only these routes: `GET /api/states/{state}/things` with a
query, `GET /api/things/{identifier}/ranges`, `POST /api/temporal/aggregate`,
`POST /api/temporal/reduce`, `POST /api/model/promote/changes` and `POST /api/endpoints/{name}`. Any other path, and any address that is
not a plain path on this Mycelium, is not sent; the binding reads as nothing, and the tool's answer
lists it under `notAsked`. A page description is the model's data and a service binding names a
route, so the server decides which routes a page may reach.

### Pressing a choice, and setting an input

- A press is two calls. The first, with `preview` true, answers the writes and a `digest`, a short
  code worked out from them that changes if any write changes, and sends nothing. The second works the press out again and sends it
  only once the person has agreed. Where the chat application cannot ask the person, the second call
  carries the digest in `confirm_digest`, never the writes, and nothing is sent if the press now
  works out differently.
- Every press takes the person's reason, at most 500 characters. Each write is reported to the
  Mycelium's record of what people changed (`POST /api/operator-activity`), in the console's words,
  with the reason after it.
- A choice that asks a secret is offered as not pressable and refused. So is a choice or a form that changes the
  model itself: a person presses it on the page in the console.
- An approval is refused where the submission and the project both changed the same figure since the last
  approval. The press then writes nothing and answers the lines under `toChoose`, each with both sides. A
  person decides them on the page in the console; no tool sends that decision.
- `PageReadRoutes.RefusalToPress` lets a press reach a service under `/api/endpoints/` and one
  platform route, `/api/model/promote`. A promotion is waited for without a time limit here. A chat
  application may stop waiting sooner; the promotion then stops part of the way, and pressing again finishes it.
- Every write of a press is checked before any is sent. A write that relates two Things or stamps a
  row is sent only where each identifier it carries is a well-formed identifier.
- Setting or resetting an input is two calls in the same way, takes the person's reason, and is
  reported to the same record with the number the Mycelium gave the write.
- The person is asked again only when what they were shown has changed: the write, the value the
  input holds now and where it comes from, or the Thing's figures and states. A change elsewhere in the
  model does not ask again.
- `set_shared_input` counts a Thing as taking the kind's value even when the Thing takes its value from
  a narrower kind in between. The write does not change such a Thing, so the count can be too high.

### A role in a selector rule

Never pass a role into a rule of a selection (`POST api/snapshots`) without first checking that the model
binds it. The Mycelium does not refuse a rule that names a role the model does not bind, so the tool could
not tell "nothing is related" from "this model has no such role". A tool that depends on a role declares it
with `[RequiresBoundRole]`, which makes that check before the tool runs.

### Asking the person before a change

No tool writes a change the person has not seen, also one that only adds. `Agreement.AskAsync` takes the text
describing what will change, and the answer to give while nothing is written. Where that answer comes back as
`NotWritten`, the tool returns it and writes nothing. With `preview` true it always does. A tool that changes
Things or relationships does this through `AgreedChange`, which also makes the write and reports it.

| The chat application | What happens |
| --- | --- |
| Speaks the protocol's newest revision | The call is answered with the text, and the chat application calls again with the person's answer |
| Speaks an older revision and can ask the person | The server sends the text as a request of its own and waits for the answer |
| Cannot ask the person | The call is answered with the text and a digest of it. A second call carrying that digest in `confirm_digest` writes the change if the text would still be the same; otherwise it is answered with the new text and the new digest |

Every tool that changes the model takes `preview`, true where it is left out, and an optional `confirm_digest`.
`send_submission` has no `preview` and calls `Confirmation.AskAsync` itself.

### Reporting a change

`ActivityReport.WriteAsync` makes the write and tells the Mycelium what was done, with the person's reason, so
the people a model names are told that a change came through this program. A write the platform refuses is
reported as failed. A report the Mycelium does not take is logged and never fails the tool.

### Prompts

A class implementing `IPromptSource`, registered as a service, answers the prompts it has for a caller at the
moment a chat application asks, so a prompt can depend on what the caller's model holds.

| Prompt | Listed for | What it asks the assistant to do |
|---|---|---|
| `page_<page identifier>` | each published page that holds an action list or a form | read the page, list what waits, propose one press |
| `follow_service_calls` | a model that binds the role of a service connection | say how each service call on a Thing ended |
| `tune_figures` | every model | list what a Thing's figures rest on, propose one input to change |
| `compare_things` | every model | set Things side by side |

A prompt is listed only for a caller who is listed every tool it uses, so a viewer, or a connection allowed to
read only, is offered none that ends in a write. A prompt that ends in a write tells the assistant to propose
first and to write only on the person's word. A key that reaches several models is listed each model's pages,
under `page_<page identifier>_<model identifier>`.

The words of a page stand in a prompt's title and description, which the person reads. The message the assistant
reads names the page by identifier and holds its title only as a quoted value, because anyone who may edit the
model can write that title. Choices a page draws from the model are left out of the description, because each
takes a read of its own; `list_actions` gives them.
