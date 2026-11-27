using System.Collections.Frozen;
using AgentSession.MCP.Core.Execution;

namespace AgentSession.MCP.Protocol.Filters;

public interface ICapabilityCatalog
{
    bool TryGet(string operationId, out CapabilityDescriptor descriptor);

    IReadOnlyCollection<CapabilityDescriptor> Descriptors { get; }
}

/// <summary>
/// Mutable capability registry populated by each composition root from its own module's
/// registration descriptor. Keeps <see cref="AgentSession.MCP.Protocol"/> module-agnostic:
/// it depends only on Core's <see cref="Core.Execution"/> types, never on a module contract.
/// </summary>
public sealed class CapabilityCatalog : ICapabilityCatalog
{
    private FrozenDictionary<string, CapabilityDescriptor> _descriptors =
        new Dictionary<string, CapabilityDescriptor>(StringComparer.Ordinal).ToFrozenDictionary();

    public IReadOnlyCollection<CapabilityDescriptor> Descriptors => _descriptors.Values;

    public void Register(IReadOnlyList<CapabilityDescriptor> capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        _descriptors = capabilities
            .ToFrozenDictionary(item => item.OperationId, StringComparer.Ordinal);
    }

    public bool TryGet(string operationId, out CapabilityDescriptor descriptor) =>
        _descriptors.TryGetValue(operationId, out descriptor!);
}