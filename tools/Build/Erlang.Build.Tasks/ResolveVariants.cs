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
