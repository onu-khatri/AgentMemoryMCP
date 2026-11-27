using AgentSession.MCP.AspNetIntelligence.Catalog;
using AgentSession.MCP.AspNetIntelligence.Configuration;
using Microsoft.Extensions.Options;

namespace AgentSession.MCP.AspNetIntelligence.Tests;

public sealed class ControllerScannerTests
{
    [Fact]
    public void Scan_SubstitutesControllerToken()
    {
        var root = Path.Combine(Path.GetTempPath(), "aspnet-intel-tests", Guid.NewGuid().ToString("N"));
        var controllers = Path.Combine(root, "Controllers");
        Directory.CreateDirectory(controllers);

        try
        {
            File.WriteAllText(Path.Combine(controllers, "LoanController.cs"), """
                [Route("api/[controller]")]
                public class LoanController : ControllerBase
                {
                    [HttpGet("{id}")]
                    public IActionResult Get(int id) => Ok();
                }
                """);

            var scanner = new ControllerScanner(Options.Create(new TargetAppOptions
            {
                SolutionRoot = root,
                ControllersPath = "Controllers"
            }));

            var route = Assert.Single(scanner.Scan());
            Assert.Equal("GET", route.Method);
            Assert.Equal("api/Loan/{id}", route.Route);
            Assert.DoesNotContain("[controller]", route.Route);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
