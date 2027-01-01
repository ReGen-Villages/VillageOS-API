using vos.Service.Shared.DagNode;
using vos.Service.Shared.Roles;

namespace vos.Service.Phloem.Model;

// Each role is a Thing the model declares, and it binds the one Thing playing it along `binds`. A role's identifier
// is the standard version 5 identifier of its word under RoleIdentity.Namespace, so every seed declares the same role
// and a model may call the Thing playing it whatever suits it.
public static class PipelineRoles
{
    public static readonly Role Pipeline = new("pipeline", new("f8bc9986-6eef-54d9-9940-4aca2497109b"));
    public static readonly Role PipelineNode = new("pipelineNode", new("f273f058-e3d6-5a20-aa37-34638ce64735"));
    public static readonly Role PipelineInput = new("pipelineInput", new("634f9ae3-2cca-5dd9-84aa-fec4dff07a6d"));
    public static readonly Role PipelineOutput = new("pipelineOutput", new("880d2158-25a8-5b2b-8b6a-923f21ca153d"));
    public static readonly Role Port = new("port", new("318d6995-e07b-5c83-acb5-86cd935ba4c6"));
    public static readonly Role PipelineWire = new("pipelineWire", new("adfe0071-bbaf-5e7f-abc3-255c08d8735a"));
    public static readonly Role InputConnector = new("inputConnector", new("1f13d260-b2cc-5757-a475-7eb9b7d2323f"));
    public static readonly Role OutputConnector = new("outputConnector", new("7788a338-5eb6-5733-a208-0cf90b4269dd"));
    // A wire reaches the result or decision its node's answer must name for the wire to carry.
    public static readonly Role TakenOn = new("takenOn", new("840892f9-2d05-5e98-b573-0699851760c9"));
    public static readonly Role Success = new("success", new("ffb97ba6-4853-5257-92e4-b71a87b79691"));
    public static readonly Role Fail = new("fail", new("661cb599-dbca-56ca-a0dc-f9f162e587c3"));
    // An out port every service node has without declaring it, holding the error a failing node answered.
    public static readonly Role ErrorPort = new("errorPort", new("9aa04638-d93e-5375-ba25-3f81ae1a25a4"));
    // A choice a node holds of where its run goes next; it reaches the Things its rule compares with along comparesWith.
    public static readonly Role DecisionPath = new("decisionPath", new("75c2351b-0e8d-5c97-a20d-18e4d5c46363"));
    public static readonly Role ComparesWith = new("comparesWith", new("9bb384be-5a61-5fff-9ed9-c423a2c74c37"));
    public static readonly Role PipelineRun = new("pipelineRun", new("b682b68f-0101-5ab4-a7a9-13c3e43df873"));
    public static readonly Role NodeRun = new("nodeRun", new("ca731d14-5acb-5236-b0da-fe8b0836d0d7"));
    public static readonly Role Connection = new("connection", new("d5a3c29f-67c1-55a5-b0e4-9241378bd08d"));
    public static readonly Role Service = new("service", new("768bb2e8-e738-5345-9126-c23ad1513197"));
    // A connection reaches the one service it runs on, whatever other Services it has.
    public static readonly Role RunsOn = new("runsOn", new("8d474436-c6b3-565d-901f-5ef043ee6fb5"));
    // An end node standing for an external system sends that system what reached it, as a sent message.
    public static readonly Role ExternalSystem = new("externalSystem", new("03164f47-30c0-5984-9215-a81317000ec5"));
    public static readonly Role MessageKind = new("messageKind", new("0b2082d2-eec5-5eec-85dd-66431d776731"));
    public static readonly Role SentMessage = new("sentMessage", new("8807f1eb-543b-5098-93ff-9ce70eb85308"));

    // A boundary node stands for the Thing a run comes from or is left with: a connection, a state, an external
    // system, a kind of message.
    public static readonly Role StandsFor = new("standsFor", new("4277647a-93f8-5860-8717-da2a12673dbf"));
    // A connection reaches the pipeline its trigger starts, kept so a model that relates the connection to its
    // pipeline directly runs here unchanged.
    public static readonly Role PipelineStart = new("pipelineStart", new("871174ab-c8e4-5712-81e1-b95accaea5ce"));
    public static readonly Role RunSubject = new("runSubject", new("b0ca501e-b643-5197-aa2f-ea26b02ebce4"));
    // A state connection reaches the range it watches: a state row on the page stands for the range, since several
    // connections may watch one state, and the broker calls the connection, so the two meet through this edge.
    public static readonly Role StateWatch = new("stateWatch", new("03590900-eb28-55bf-9731-e9a0c03dce82"));
    // An external system reaches the predicate it is told through.
    public static readonly Role ToldThrough = new("toldThrough", new("d94c1844-76e6-56fa-ae38-d10405d52826"));
    // An in port reaches the Things it offers, and a node reaches the one it chose, along the same predicate.
    public static readonly Role Choice = new("choice", new("043b23a9-d2e8-5a8a-b81c-1a56bf0f525a"));
    public static readonly Role ProducedThing = new("producedThing", new("ea6e3988-2f5c-557e-818d-408bb7a2edd5"));

    // A node that waits reaches the state it waits for along completionRange, and the in port whose Thing must
    // enter that state along awaitsThrough.
    public static readonly Role CompletionRange = new("completionRange", new("8855f3e8-6717-542a-9d49-2d91880d2751"));
    public static readonly Role AwaitsThrough = new("awaitsThrough", new("4dd13e97-1305-566e-a922-7333e514aa64"));
    // A node reaches its rule for a kind of failure along holdsFailureRule. The rule, and an attempt that failed, reach
    // the kind along ofFailureKind.
    public static readonly Role HoldsFailureRule = new("holdsFailureRule", new("322b93eb-6dac-5e3c-802e-feecb38a3bca"));
    public static readonly Role OfFailureKind = new("ofFailureKind", new("ba359165-cdba-5925-927f-b9d53fd3f8be"));
    public static readonly Role SomethingChanged = new(FailureKinds.SomethingChanged, new("96a4ba5b-3b89-5918-8ed4-eafba90017ba"));
    public static readonly Role NotReached = new(FailureKinds.NotReached, new("d8452c2b-2833-5375-8bd1-455cab920ed7"));
    public static readonly Role RefusedByARule = new(FailureKinds.RefusedByARule, new("0f289625-9fff-55c3-828e-a0b1fd9dc912"));
    public static readonly Role NoRight = new(FailureKinds.NoRight, new("92b0705d-224d-53d3-b9bf-1f467f5456d5"));
    public static readonly IReadOnlyList<Role> KindsOfFailure = [SomethingChanged, NotReached, RefusedByARule, NoRight];

    // A waiting node run reaches the Thing it waits for along awaitedThing and the range it waits for along stateWatch,
    // and the platform answers it through the connection its archetype notifies.
    public static readonly Role AwaitedThing = new("awaitedThing", new("6548fbdd-3474-5043-9864-abb665bb2d4b"));
    // A run started by another run's end reaches the run that started it.
    public static readonly Role StartingRun = new("startingRun", new("9dd7221e-f438-5ccc-b89d-25c9cd56f45c"));
    // A run a person started again reaches the run it repeats.
    public static readonly Role RepeatedRun = new("repeatedRun", new("7a0975c1-510c-5585-b39e-31995807083f"));
    // One call of a node's service, held by the node run that made it; and the pipeline a node hands its subject
    // to when its trying ends without an answer.
    public static readonly Role Attempt = new("attempt", new("d3014b77-c8f2-51d8-bb74-098c26296944"));
    public static readonly Role PipelineTell = new("pipelineTell", new("7fed4d74-0cb1-547d-85d8-bbcfc5992667"));
    public static readonly Role PipelineFollowOn = new("pipelineFollowOn", new("0ed6e1fc-cbac-5d4e-b3f0-ef83f4a09e43"));
    public static readonly Role PipelineStop = new("pipelineStop", new("a5f12016-a3f9-505c-95c7-d211fd84b8f2"));
    // A wait node calls no service. Along reachedAlong it names the predicate to follow from the Thing it waited for,
    // and it hands on the Things that predicate reaches.
    public static readonly Role PipelineWait = new("pipelineWait", new("b5023bc8-1030-596b-8aa1-0b2f876a786a"));
    public static readonly Role ReachedAlong = new("reachedAlong", new("ff5b3754-1bf3-5be9-8515-349c20d8192b"));
    public static readonly Role PipelineRelate = new("pipelineRelate", new("a1066623-6cef-5404-80fc-cc222fceee59"));
    // A predicate reaches the connection the platform calls for a relationship along it.
    public static readonly Role NotifiedConnection = new("notifiedConnection", new("8ac302e3-3de9-51db-8960-65f33396838e"));
    public static readonly Role Cadence = new("cadence", new("f3883eaf-4e52-5c0c-887b-1bc696578812"));
    // Holds each run along holdsRun from its first write until its finish, so a restart reads the runs under way rather
    // than every run ever recorded.
    public static readonly Role Orchestrator = new("orchestrator", new("da0ee18e-c157-5f94-b2f8-cca2d7337929"));
    // A stop request reaches a run, or any Thing whose runs it stops, along the orchestrator's own runStopping
    // connection; each run stopped reaches the request along stoppedBy.
    public static readonly Role StopRequest = new("stopRequest", new("159ef90f-8089-5055-b5a9-8839d5e28e7a"));
    public static readonly Role RunStopping = new("runStopping", new("7acbab6c-58f3-5145-a9c0-18a907197131"));
    public static readonly Role StoppedBy = new("stoppedBy", new("65242d23-fbb9-5110-b014-0facdbe50b3f"));
    public static readonly Role RequestedBy = new("requestedBy", new("f0511a24-8925-5ac0-8f8e-971202c1741a"));

    // Each of these binds a predicate rather than a kind: the one a pipeline's parts or a run's records are joined along.
    public static readonly Role HoldsBox = new("holdsBox", new("0051aae1-0884-5838-af9b-cae7451261d8"));
    public static readonly Role HoldsPort = new("holdsPort", new("b0efc52b-ee5a-5192-9069-250423ad14d2"));
    public static readonly Role CallsThrough = new("callsThrough", new("edf50757-fad6-5410-8c87-9f1462a720f6"));
    public static readonly Role HoldsWire = new("holdsWire", new("241800f1-71f5-5362-807a-cd34516d4c85"));
    public static readonly Role HoldsPath = new("holdsPath", new("21e54e9b-9943-5415-9168-d0d426a0e4f2"));
    public static readonly Role HoldsRun = new("holdsRun", new("922b3231-0e45-5d03-b28e-8c2f3a127af8"));
    public static readonly Role HoldsNodeRun = new("holdsNodeRun", new("c49135c3-826c-5b9a-9ec6-916d303000fd"));
    public static readonly Role HoldsAttempt = new("holdsAttempt", new("a6c367fb-a84a-52af-b1f6-8363cd49f54a"));
    public static readonly Role HoldsMessage = new("holdsMessage", new("5cd64796-d9ba-5f73-a871-529cc48fa1a8"));
    public static readonly Role RunOf = new("runOf", new("ac3bb71f-b074-554a-a694-4b89dc0cd9e9"));
    public static readonly Role NodeRunOf = new("nodeRunOf", new("74f6a9ce-bd9d-5395-a857-679e0224e2ff"));

    // The roles a DAG is resolved from. The run roles are not among them: a run Thing is written before the
    // pipeline is loaded, so its archetype is looked up at the point of writing.
    public static readonly IReadOnlyList<Role> DagRoles =
        [Connection, Service, RunsOn, Pipeline, PipelineNode, PipelineInput, PipelineOutput, Port, PipelineWire, InputConnector, OutputConnector,
            TakenOn, Success, Fail, ErrorPort, DecisionPath, ComparesWith, HoldsBox, HoldsPort, CallsThrough, HoldsWire, HoldsPath];

    // Left unbound, every question this orchestrator asks of the drawing answers "no", and a pipeline fully
    // described in the model would read as one with nothing in it.
    public static void RequireRolesAreBound(PipelineGraph graph)
    {
        var unbound = DagRoles.Where(role => graph.Bound(role) is null).Select(role => role.Word).ToList();
        if (unbound.Count == 0) return;

        throw new PipelineModelException(
            "The model binds no Thing to the role" + (unbound.Count == 1 ? " " : "s ") + string.Join(", ", unbound)
            + ". Each role is a Thing the model declares, binding the Thing that plays it along `binds`; this "
            + "orchestrator finds every role that way rather than by name.");
    }
}
