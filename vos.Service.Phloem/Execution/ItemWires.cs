using vos.Service.Phloem.Model;

namespace vos.Service.Phloem.Execution;

// Items meet on a wire with a list transform, because it sees the whole list, and at an input that takes each item once,
// because the first of two equal items is known only from the whole list.
public static class ItemWires
{
    public static bool Carries(PipelineDag dag, DagWire wire) =>
        wire.From.Node is { Kind: DagNodeKind.Service, CollectionInput: not null }
        && !wire.From.Port.Collection
        && wire.To.Node is { Kind: DagNodeKind.Service, CollectionInput: { } input }
        && input.Id == wire.To.Port.Id
        && !input.EachItemOnce
        && string.IsNullOrEmpty(wire.ListTransform)
        && !wire.To.Node.Choices.ContainsKey(input.PortName)
        && !wire.To.Node.ParameterBindings.ContainsKey(input.PortName)
        && dag.WiresInto(wire.To.Node.NodeId).Count(other => other.To.Port.Id == input.Id) == 1;
}
