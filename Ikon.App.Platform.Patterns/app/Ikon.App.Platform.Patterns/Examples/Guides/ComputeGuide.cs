using Ikon.Agentic;
using Ikon.Agentic.Compute;

namespace Ikon.App.Platform.Patterns.Examples;

// The compute guide, as code that compiles.

file sealed class ComputeGuideExamples
{
    public void GiveTheTool(EmergePass<string> pass)
    {
        #region example:compute-tool
        var compute = new ComputeHost();
        var tool = compute.ComputeTool();   // the tool "compute": program and input, read-only

        pass.AddTool(tool);
        #endregion
    }

    public async Task RunYourself(ComputeHost compute, string program)
    {
        #region example:compute-run
        var result = await compute.RunJsonAsync(program, """{"orders": []}""");

        if (!result.Succeeded)
        {
            Log.Instance.Warning($"The program failed: {result.Failure} {result.Message}");
        }
        #endregion
    }

    public async Task CallRegisteredFunctions(ComputeHost compute, string program)
    {
        #region example:compute-registry
        IEnumerable<string> allowed = ["notes.archive", "notes.list"];
        var calls = ComputeCalls.FromRegistry(allowed);
        var result = await compute.RunJsonAsync(program, null, calls: calls);
        #endregion
    }

    public async Task WithFiles(ComputeHost compute, string program, Stream csvStream)
    {
        #region example:compute-files
        var report = new MemoryStream();
        var files = new ComputeFiles().Input("orders.csv", csvStream).Output("report.csv", report);
        var result = await compute.RunJsonAsync(program, null, files);
        #endregion
    }
}
