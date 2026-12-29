using vos.Service.Phyllotaxis.Services;
using vos.Service.Shared.DagNode;

return DagNodeHost.Run<PhyllotaxisNode>(args, "Phyllotaxis", "phyllotaxis-.log",
    (httpClientFactory, logger, myceliumUrl, launchToken, apiKey) =>
        new PhyllotaxisNode(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey));

public partial class Program { }
