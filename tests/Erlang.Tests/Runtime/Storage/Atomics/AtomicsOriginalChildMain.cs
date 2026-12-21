using System.Text.Json;
namespace Erlang.Tests;

internal static class AtomicsOriginalChildMain
{
    internal static async Task<int> Run(string[] arguments)
    {
        if (arguments.Length != 2 || arguments[0] != AtomicsOriginalNames.ChildSwitch || !Path.IsPathFullyQualified(arguments[1]))
        {
            Console.Error.WriteLine(AtomicsOriginalNames.InvalidArguments);

            return 2;
        }
        try
        {
            await AtomicsOriginalChecks.Run(arguments[1]);

            return 0;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(arguments[1]);
            File.WriteAllText(Path.Combine(arguments[1], AtomicsOriginalNames.FailureFile), JsonSerializer.Serialize(new { Failure = error.ToString() }));

            return 1;
        }
    }
}
