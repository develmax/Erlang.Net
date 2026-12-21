using System.Text.Json;

namespace Erlang.Tests;

internal static class StandardBootCollectorsChildMain
{
    internal static async Task<int> Run(string[] arguments)
    {
        if (arguments.Length != 3 || arguments[0] != StandardBootCollectorsNames.ChildSwitch
            || !Path.IsPathFullyQualified(arguments[1]) || !Path.IsPathFullyQualified(arguments[2]))
        {
            Console.Error.WriteLine(StandardBootOriginalNames.InvalidArguments);

            return StandardBootOriginalNames.ArgumentsExit;
        }
        try
        {
            await StandardBootOriginalChecks.Run(arguments[1], arguments[2], includeCollectors: true);

            return StandardBootOriginalNames.SuccessExit;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(arguments[1]);
            File.WriteAllText(
                Path.Combine(arguments[1], StandardBootOriginalNames.FailureFile),
                JsonSerializer.Serialize(new { Failure = error.ToString() })
            );

            return StandardBootOriginalNames.FailureExit;
        }
    }
}
