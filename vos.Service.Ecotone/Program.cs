using vos.Service.Ecotone.Services;
using vos.Service.Shared.DagNode;

return DagNodeHost.Run<EcotoneNode>(args, "Ecotone", "ecotone-.log",
    (httpClientFactory, logger, myceliumUrl, launchToken, apiKey) =>
        new EcotoneNode(httpClientFactory, logger, myceliumUrl, launchToken, apiKey: apiKey));

public partial class Program { }
