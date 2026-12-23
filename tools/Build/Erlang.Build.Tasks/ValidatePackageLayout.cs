using Microsoft.Build.Framework;

namespace Erlang.Build.Tasks;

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
