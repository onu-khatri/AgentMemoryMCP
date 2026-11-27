using System.Text;

namespace AgentSession.MCP.Core.Tooling;

public static class ExceptionDetails
{
    private const int MaxDepth = 10;

    public static string Format(Exception exception)
    {
        var sb = new StringBuilder();
        var current = exception;
        var depth = 0;
        while (current is not null && depth < MaxDepth)
        {
            if (depth > 0)
            {
                sb.Append(" -> ");
            }

            sb.Append(current.GetType().Name).Append(": ").Append(current.Message);
            current = current.InnerException;
            depth++;
        }

        return sb.ToString();
    }
}