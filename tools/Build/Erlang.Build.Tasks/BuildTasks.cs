using Microsoft.Build.Framework;

namespace Erlang.Build.Tasks;

public sealed class ResolveVariants : Microsoft.Build.Utilities.Task
{
    [Required] public string Assets { get; set; } = "";
    [Required] public string Framework { get; set; } = "";
    [Required] public string Request { get; set; } = "";

    public override bool Execute()
    {
        try
        {
            VariantResolver.Resolve(Assets, Framework, Request);

            return true;
        }
        catch (Exception error)
        {
            Log.LogError("ERLVAR001: " + error.Message);

            return false;
        }
    }
}

public sealed class GeneratePublishReport : Microsoft.Build.Utilities.Task
{
    [Required] public string Request { get; set; } = "";

    public override bool Execute()
    {
        try
        {
            PublishReport.ReadRequest(Request);

            return true;
        }
        catch (Exception error)
        {
            Log.LogError("ERLRPT001: " + error.Message);

            return false;
        }
    }
}

public sealed class ValidatePackageLayout : Microsoft.Build.Utilities.Task
{
    public string Layout { get; set; } = "";
    public string Backend { get; set; } = "";
    [Required] public ITaskItem[] Sources { get; set; } = [];
    [Output] public string EffectiveLayout { get; private set; } = "";

    public override bool Execute()
    {
        var modes = Sources.Select(s => s.GetMetadata("Backend")).Distinct().ToArray();
        bool single = modes is ["Clr" or "Beam"];
        EffectiveLayout = Layout.Length == 0 ? single ? "Single" : "Unified" : Layout;
        string? error = EffectiveLayout switch
        {
            "Single" when !single => "Single requires the same Clr or Beam backend for every source.",
            "Unified" when single => "Unified requires both backends in one assembly. Use Both or a mix of Clr and Beam sources.",
            "Split" when Backend != "Both" || modes is not ["Both"] => "Split requires ErlangBackend=Both and both formats for every module.",
            "Single" or "Unified" or "Split" => null,
            _ => "Expected ErlangPackageLayout=Single, Unified or Split."
        };
        if (error != null)
            Log.LogError("ERLPACK001: " + error);

        return error == null;
    }
}

// Keep compiler and OTP tool dependencies outside the MSBuild process.
// ToolTask handles cancellation and passes each argument without a shell.
public sealed class RunSdkTool : Microsoft.Build.Utilities.ToolTask
{
    [Required] public string AssemblyPath { get; set; } = "";
    [Required] public string[] Arguments { get; set; } = [];

    protected override string ToolName => OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    protected override string GenerateFullPathToTool() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? ToolName;

    protected override string GenerateCommandLineCommands()
    {
        var command = new Microsoft.Build.Utilities.CommandLineBuilder();
        command.AppendFileNameIfNotNull(AssemblyPath);
        foreach (string argument in Arguments)
            command.AppendSwitchIfNotNull("", argument);

        return command.ToString();
    }
}
