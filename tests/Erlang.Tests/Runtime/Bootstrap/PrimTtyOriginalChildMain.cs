using System.Text.Json;

namespace Erlang.Tests;

internal static class PrimTtyOriginalChildMain
{
    internal static async Task<int> Run(string[] arguments)
    {
        if (arguments.Length != 3 || arguments[0] != PrimTtyOriginalNames.ChildSwitch
            || !Path.IsPathFullyQualified(arguments[1]) || !Path.IsPathFullyQualified(arguments[2]))
        {
            Console.Error.WriteLine(PrimTtyOriginalNames.InvalidArguments);

            return PrimTtyOriginalNames.ArgumentsExit;
        }
        try
        {
            await PrimTtyOriginalChecks.Run(arguments[1], arguments[2]);

            return PrimTtyOriginalNames.SuccessExit;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(arguments[1]);
            File.WriteAllText(
                Path.Combine(arguments[1], PrimTtyOriginalNames.ChildFailure),
                JsonSerializer.Serialize(new { Failure = error.ToString() })
            );

            return PrimTtyOriginalNames.FailureExit;
        }
    }
}
