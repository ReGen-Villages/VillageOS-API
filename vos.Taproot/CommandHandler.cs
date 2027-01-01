namespace vos.Taproot
{
    public class CommandHandler
    {
        private readonly TextReader _reader;
        private readonly TextWriter _writer;
        private readonly MyceliumClient _mycelium;
        private readonly string _myceliumUrl;
        private readonly bool _interactiveMode;
        private readonly Dictionary<string, Func<string, string, Task>> _commandHandlers;

        public CommandHandler(TextReader reader, TextWriter writer, MyceliumClient mycelium, string myceliumUrl, bool interactiveMode = false)
        {
            _reader = reader;
            _writer = writer;
            _mycelium = mycelium;
            _myceliumUrl = myceliumUrl;
            _interactiveMode = interactiveMode;
            _commandHandlers = BuildCommandHandlers();
        }

        public void ShowHelp()
        {
            _writer.WriteLine("Available commands:");
            _writer.WriteLine();
            _writer.WriteLine("Basic Operations:");
            _writer.WriteLine("  create thing <name> [--archetype]           - Create a new thing, as a type with --archetype");
            _writer.WriteLine("  create property <thing> <name> <type> <val> - Add a property to a thing");
            _writer.WriteLine("  create rel-property <relId> <name> <type> <val> - Add a property to a relationship");
            _writer.WriteLine("  create relation <subj> <pred> <target>      - Add a relationship");
            _writer.WriteLine("  retype <thing> <new-archetype>              - Repoint a Thing's is-edge to a different archetype");
            _writer.WriteLine("  rename <thing> <new-name>                   - Rename a Thing in place, keeping its Id and edges");
            _writer.WriteLine("  delete thing <thing>                        - Delete a thing");
            _writer.WriteLine("  delete relationship <id>                    - Delete a relationship by ID");
            _writer.WriteLine("  delete property <thing> <name>              - Delete a property from a thing");
            _writer.WriteLine("  delete rel-property <relId> <name>          - Delete a property from a relationship");
            _writer.WriteLine("  set <thing> <name> <value>                  - Set a property value");
            _writer.WriteLine();
            _writer.WriteLine("Querying:");
            _writer.WriteLine("  get thing <thing>                           - Get a thing");
            _writer.WriteLine("  get relationship <id>                       - Get a relationship, with its properties");
            _writer.WriteLine("  find thing <pattern>                        - Find things by name pattern");
            _writer.WriteLine("  find relationships <thing>                  - Find all relationships for a thing");
            _writer.WriteLine("  list things [--type=<kind>] [--within=<thing>] [--limit=N] [--properties=a,b] [--name=x,y]");
            _writer.WriteLine("                                              - List things, narrowed as the options say");
            _writer.WriteLine("  list relations                              - List all relationships");
            _writer.WriteLine("  list predicates                             - List all predicates");
            _writer.WriteLine("  list services                               - List all registered services (with daemon state)");
            _writer.WriteLine();
            _writer.WriteLine("Advanced Queries:");
            _writer.WriteLine("  query property <name> <value>               - Find things with a property value");
            _writer.WriteLine("  query predicate <name>                      - Find relationships by predicate");
            _writer.WriteLine("  query stats                                 - Show model statistics");
            _writer.WriteLine();
            _writer.WriteLine("Temporal Queries:");
            _writer.WriteLine("  temporal snapshot [timestamp]               - Get model snapshot at a point in time");
            _writer.WriteLine("  temporal at <thing> <timestamp>             - Get thing state at a specific time");
            _writer.WriteLine("                                                --inherited --deleted");
            _writer.WriteLine("  temporal history <thing> <prop> [start] [end] - Show property change history");
            _writer.WriteLine("                                                --limit=N, or --by=<period> --function=<function>");
            _writer.WriteLine("  temporal changes <since> --things=a,b       - Show what changed on several things; or --kind=<kind>");
            _writer.WriteLine("                                                [--within=<thing>] [--properties=a,b] [--predicates=a,b] [--limit=N]");
            _writer.WriteLine("  temporal mutations [target] [start] [end]   - Show property mutations");
            _writer.WriteLine("    - mutations                               Show all mutations across the model");
            _writer.WriteLine("    - mutations model                         Same as above");
            _writer.WriteLine("    - mutations <name>                        Show mutations for a thing by name or ID");
            _writer.WriteLine("    - mutations thing <name>                  Show mutations for a thing");
            _writer.WriteLine("    - mutations rel <id>                      Show mutations for a relationship");
            _writer.WriteLine();
            _writer.WriteLine("Expected Ranges & States:");
            _writer.WriteLine("  range create <thing> <name> <criteria>      - Create an expected range");
            _writer.WriteLine("  range list <thing>                          - List all ranges for a thing");
            _writer.WriteLine("  range list relationship <id>                - List the ranges a relationship carries");
            _writer.WriteLine("  range get <thing> <name>                    - Get a specific range");
            _writer.WriteLine("  range delete <thing> <name>                 - Delete a range");
            _writer.WriteLine("  range validate <criteria>                   - Validate criteria syntax");
            _writer.WriteLine("  state <thing>                               - Get current states for a thing");
            _writer.WriteLine("  state relationship <id>                     - Get current states for a relationship");
            _writer.WriteLine("  state history <thing> [start] [end]         - Each recorded change of state, and what caused it");
            _writer.WriteLine("  state occurrences <thing> <state> [start] [end] - Each recorded spell spent in a state");
            _writer.WriteLine("  engines [ranges|derived]                    -Reactive-engine totals; drill in to per-reactor detail");
            _writer.WriteLine("  snapshots                                   - What snapshot reads cost against the writers");
            _writer.WriteLine("  state query <state-name> [options]          - Find things in a state; narrows like list things, plus");
            _writer.WriteLine("                                                --also-in=a,b --not-in=c --include-archetypes --count");
            _writer.WriteLine();
            _writer.WriteLine("File Operations:");
            _writer.WriteLine("  serialize [file]                            - Serialize model to JSON");
            _writer.WriteLine("  seed [file]                                 - Alias for serialize");
            _writer.WriteLine("  deserialize <file>                          - Deserialize model from JSON file");
            _writer.WriteLine("  plant <file> [mode] [options]               - Load seed and set property modes");
            _writer.WriteLine("    Modes: FullHistory, RingBuffer, SampledByObservations, SampledByTime, CurrentOnly");
            _writer.WriteLine("    Options: --ringbuffer=N, --samplerate=N, --sampleseconds=N");
            _writer.WriteLine("  apply <file.json>                           - Upsert a fragment (Things + Relationships) into the live model");
            _writer.WriteLine("  ingest <file.ifc> [--new] [--url=<url>]     - Upload an IFC to the Xylem service to build/merge the model");
            _writer.WriteLine("  pwd                                         - Show current directory");
            _writer.WriteLine("  cd <path>                                   - Change current directory");
            _writer.WriteLine();
            _writer.WriteLine("Microservices:");
            _writer.WriteLine("  start service <handler>                     - Start a registered microservice");
            _writer.WriteLine("  stop service <handler>                      - Stop a running microservice");
            _writer.WriteLine("  call endpoint <subdomain> <json>            - Post a body to an endpoint service and print its answer");
            _writer.WriteLine("  call service <handler> <json>               - Post a body to a handler's daemon, starting it if needed");
            _writer.WriteLine("  retry call <recordId> [reason]              - Send a failed or blocked service call again");
            _writer.WriteLine();
            _writer.WriteLine("Configuration:");
            _writer.WriteLine("  config mode                                 - Show property mode configuration");
            _writer.WriteLine("  config mode <ModeName>                      - Set default property mode");
            _writer.WriteLine("  config mode get <thing> <prop>              - Get property mode");
            _writer.WriteLine("  config mode set <thing> <prop> <ModeName>   - Set property mode");
            _writer.WriteLine();
            _writer.WriteLine("Seed Management:");
            _writer.WriteLine("  seeds status                                - Show seed loading status");
            _writer.WriteLine("  seeds list                                  - List available library seeds");
            _writer.WriteLine("  seeds load <name>                           - Load a library seed by name");
            _writer.WriteLine("  seeds save <name>                           - Save current model as a library seed");
            _writer.WriteLine("  seeds reload                                - Reload seeds from disk");
            _writer.WriteLine();
            _writer.WriteLine("Model Management:");
            _writer.WriteLine("  model list                                  - List available models");
            _writer.WriteLine("  model switch <id|name>                      - Switch to a different model");
            _writer.WriteLine("  clear model                                 - Clear all things and relationships");
            _writer.WriteLine();
            _writer.WriteLine("Pipelines:");
            _writer.WriteLine("  pipeline list                               - Every pipeline the model holds");
            _writer.WriteLine("  pipeline run <pipeline> [json parameters] [--wait] - Start a run; --wait prints the per-node result");
            _writer.WriteLine("  pipeline cancel <run-id> [reason]           - Ask a running, waiting or trying pipeline to stop");
            _writer.WriteLine("  pipeline history <pipeline>                 - The runs of a pipeline, newest first");
            _writer.WriteLine();
            _writer.WriteLine("Mycelium:");
            _writer.WriteLine("  mycelium status                               - Show Mycelium seed status");
            _writer.WriteLine("  mycelium endpoints                            - List registered endpoint services");
            _writer.WriteLine();
            _writer.WriteLine("Logs:");
            _writer.WriteLine("  logs tail [--lines=N] [--service=<name>]    - The last lines of the Mycelium log, or a service daemon's");
            _writer.WriteLine("  logs follow [--for=SECONDS] [--service=<name>] - Print lines as they are appended, then return (default 30 s)");
            _writer.WriteLine("  logs download [--service=<name>] [file]     - Save the whole current log file");
            _writer.WriteLine("  events watch [--for=SECONDS]                - Print each model event as it arrives, then return (default 30 s)");
            _writer.WriteLine("  requests latest [--limit=N] [--connection=<connection>] - The newest requests the broker passed to services");
            _writer.WriteLine("  requests follow [--for=SECONDS] [--connection=<connection>] - Print requests as they are recorded, then return");
            _writer.WriteLine("  requests download [--hour=yyyyMMddHH] [file] - Save one hour's requests, this hour's by default");
            _writer.WriteLine("  requests show <request-id>                  - One request in full; a pipeline run names the one it started from");
            _writer.WriteLine();
            _writer.WriteLine("Submissions:");
            _writer.WriteLine("  submissions list                            - What has arrived, and its state");
            _writer.WriteLine("  submissions reject <submission>             - Move one to a disposable state");
            _writer.WriteLine("  submissions promote <submission> <template> <predicates> <project name>");
            _writer.WriteLine("                                              - Copy one into a project model of its own");
            _writer.WriteLine();
            _writer.WriteLine("User Management:");
            _writer.WriteLine("  user list                                   - Every account, its role and the models it may enter");
            _writer.WriteLine("  user active                                 - How many accounts are active now, and which");
            _writer.WriteLine("  user create <username> <role> [<model name>] - Add an account; prompts for its first password");
            _writer.WriteLine("  user grant|revoke <username> <model name>   - Let an account enter a model, or take one off it");
            _writer.WriteLine("  user role <username> <admin|editor|viewer>  - Change an account's role");
            _writer.WriteLine("  user reset-password <username>              - Set a password the person must then change");
            _writer.WriteLine("  user delete <username>                      - Remove an account");
            _writer.WriteLine("  user change-password <userId>               - Change your own password");
            _writer.WriteLine();
            _writer.WriteLine("Other:");
            _writer.WriteLine("  shutdown                                    - Shut down Mycelium");
            _writer.WriteLine("  help                                        - Show this help");
            _writer.WriteLine("  exit                                        - Exit the console");
            _writer.WriteLine();
            _writer.WriteLine("Note: <thing>, <subj>, <pred>, <target>, <handler> can be a GUID or a unique name.");
            _writer.WriteLine("Put double quotation marks around text that holds a space: \"Site Study\", --type=\"Site Study\".");
            _writer.WriteLine();
            _writer.WriteLine("Output Options (can be added to most commands):");
            _writer.WriteLine("  --showguids, -g                             - Show GUIDs in addition to names");
        }

        public async Task HandleCommandAsync(string cmd, string? arg)
        {
            if (_commandHandlers.TryGetValue(cmd, out var handler))
                await handler(cmd, arg ?? string.Empty);
            else
                throw new CommandRefusedException("Unknown command; type help for list of commands.");
        }

        private async Task ShutdownMyceliumAsync()
        {
            try
            {
                await _mycelium.ShutdownMyceliumAsync();
                _writer.WriteLine("Mycelium shutdown initiated.");
            }
            // A platform that stops while answering drops the connection, and that failure carries no
            // status. A refusal carries one.
            catch (HttpRequestException dropped) when (dropped.StatusCode is null)
            {
                _writer.WriteLine("Mycelium shutdown initiated (connection closed).");
            }
            catch (HttpRequestException refused)
            {
                throw new CommandRefusedException($"Failed to initiate Mycelium shutdown: {OperatorMessage.For(refused)}");
            }
        }

        private async Task ClearModelAsync(string arg)
        {
            var parts = CommandWords.Split(arg);
            if (parts.Length == 0 || parts[0].ToLowerInvariant() != "model")
                throw new CommandRefusedException("Usage: clear model");

            await _mycelium.ClearModelAsync();
            _writer.WriteLine("Model cleared. All things and relationships have been removed.");
        }

        private Dictionary<string, Func<string, string, Task>> BuildCommandHandlers() => new()
        {
            ["cd"] = async (c, a) => await new FileSystemCommandHandler(c, a, _writer, _mycelium).ExecuteAsync(),
            ["pwd"] = async (c, a) => await new FileSystemCommandHandler(c, a, _writer, _mycelium).ExecuteAsync(),
            ["deserialize"] = async (c, a) => await new FileSystemCommandHandler(c, a, _writer, _mycelium).ExecuteAsync(),
            ["plant"] = async (_, a) => await new PlantCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["apply"] = async (_, a) => await new ApplyCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["ingest"] = async (_, a) => await new IngestCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["serialize"] = async (c, a) => await new FileSystemCommandHandler(c, a, _writer, _mycelium).ExecuteAsync(),
            ["seed"] = async (_, a) => await new FileSystemCommandHandler("serialize", a, _writer, _mycelium).ExecuteAsync(),
            ["create"] = async (_, a) => await new CreateCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["retype"] = async (_, a) => await new RetypeCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["rename"] = async (_, a) => await new RenameCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["delete"] = async (_, a) => await new DeleteCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["find"] = async (_, a) => await new FindCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["get"] = async (_, a) => await new GetCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["list"] = async (_, a) => await new ListCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["set"] = async (_, a) => await new SetCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["temporal"] = async (_, a) => await new TemporalCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["query"] = async (_, a) => await new QueryCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["start"] = async (_, a) => await new StartCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["stop"] = async (_, a) => await new StopCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["config"] = async (_, a) => await new ConfigCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["range"] = async (_, a) => await new RangeCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["state"] = async (_, a) => await new StateCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["engines"] = async (_, a) => await new EnginesCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["snapshots"] = async (_, a) => await new SnapshotsCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["shutdown"] = async (_, _) => await ShutdownMyceliumAsync(),
            ["clear"] = async (_, a) => await ClearModelAsync(a),
            ["seeds"] = async (_, a) => await new SeedCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["mycelium"] = async (_, a) => await new MyceliumStatusCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["model"] = async (_, a) => await new ModelCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["user"] = async (_, a) => await new UserCommandHandler(a, _reader, _writer, _mycelium).ExecuteAsync(),
            ["submissions"] = async (_, a) => await new SubmissionsCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["logs"] = async (_, a) => await new LogsCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["events"] = async (_, a) => await new EventsCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["requests"] = async (_, a) => await new RequestsCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["call"] = async (_, a) => await new CallCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["retry"] = async (_, a) => await new RetryCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
            ["pipeline"] = async (_, a) => await new PipelineCommandHandler(a, _writer, _mycelium).ExecuteAsync(),
        };

        public async Task RunAsync()
        {
            _writer.WriteLine($"VillageOS CLI - Connected to Mycelium at {_myceliumUrl}");
            _writer.WriteLine("Type 'help' to see available commands.");

            try
            {
                await _mycelium.GetTokenAsync();
                _writer.WriteLine("Successfully authenticated with Mycelium.");
                await ReportAsync(OperatorActivityRoles.SignInActivity);
            }
            catch (Exception ex)
            {
                _writer.WriteLine($"Warning: Could not connect to Mycelium: {OperatorMessage.For(ex)}");
                _writer.WriteLine("Commands will fail until Mycelium is available.");
            }

            _writer.WriteLine();

            while (true)
            {
                string? input;
                if (_interactiveMode)
                {
                    input = ReadLine.Read("> ");
                    if (!string.IsNullOrWhiteSpace(input))
                        ReadLine.AddHistory(input);
                }
                else
                {
                    _writer.Write("> ");
                    input = _reader.ReadLine();
                }

                if (string.IsNullOrWhiteSpace(input))
                    continue;

                var parts = input.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
                var cmd = parts[0].ToLowerInvariant();
                string? arg = parts.Length > 1 ? parts[1] : null;

                if (cmd == "exit")
                {
                    await ReportAsync(OperatorActivityRoles.SignOutActivity);
                    break;
                }

                if (cmd == "help")
                {
                    ShowHelp();
                    continue;
                }

                var succeeded = await RunAsync(() => HandleCommandAsync(cmd, arg), _writer);
                await ReportAsync(OperatorActivityRoles.ActionActivity, ReportedCommandLine.For(input), succeeded);
            }
        }

        public static async Task<bool> RunAsync(Func<Task> command, TextWriter writer)
        {
            try
            {
                await command();
                return true;
            }
            catch (Exception exception)
            {
                writer.WriteLine("Error: " + OperatorMessage.For(exception));
                return false;
            }
        }

        // A report that cannot be made is written to the log file and nowhere else: the person asked for the
        // command, not for the report, and its output is what they are reading.
        private async Task ReportAsync(Guid kindRole, string? description = null, bool? succeeded = null)
        {
            try
            {
                await _mycelium.ReportActivityAsync(kindRole, description, succeeded);
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning(
                    "Could not report the activity of role {KindRole} to Mycelium: {Reason}", kindRole, OperatorMessage.For(ex));
            }
        }
    }
}
