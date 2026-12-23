using Microsoft.Build.Framework;

namespace Erlang.Build.Tasks;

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
