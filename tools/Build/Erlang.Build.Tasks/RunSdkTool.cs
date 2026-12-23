using Microsoft.Build.Framework;

namespace Erlang.Build.Tasks;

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
