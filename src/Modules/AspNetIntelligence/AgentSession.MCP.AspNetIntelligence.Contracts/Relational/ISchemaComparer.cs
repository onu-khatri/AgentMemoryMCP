using AgentSession.MCP.Core.Relational;

namespace AgentSession.MCP.AspNetIntelligence.Contracts.Relational;

public interface ISchemaComparer
{
    IReadOnlyList<DifferenceDto> Compare(IReadOnlyList<RelationalTableDto> left,
        IReadOnlyList<RelationalTableDto> right, string leftLabel, string rightLabel);
}