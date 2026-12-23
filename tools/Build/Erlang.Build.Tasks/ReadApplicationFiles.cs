using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Erlang.Build.Tasks;

public sealed class ReadApplicationFiles : Microsoft.Build.Utilities.Task
{
    [Required] public string Manifest { get; set; } = "";
    [Output] public ITaskItem[] Files { get; private set; } = [];

    public override bool Execute()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Manifest));
        var results = new List<ITaskItem>();
        foreach (var row in document.RootElement.EnumerateArray())
        {
            var item = new TaskItem(row.GetProperty("Path").GetString()!);
            item.SetMetadata("RelativePath", row.GetProperty("RelativePath").GetString()!);
            item.SetMetadata("Scope", row.GetProperty("Scope").GetString()!);
            item.SetMetadata("NuGetPackageId", row.GetProperty("Package").GetString()!);
            results.Add(item);
        }
        Files = results.ToArray();

        return true;
    }
}
