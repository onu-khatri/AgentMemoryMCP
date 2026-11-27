namespace AgentSession.MCP.AspNetIntelligence.Contracts.Service;

public sealed record DockerContainerDto(string Service, string ContainerName, string State);