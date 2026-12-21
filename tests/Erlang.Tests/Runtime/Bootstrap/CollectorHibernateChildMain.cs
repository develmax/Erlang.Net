using System.Text.Json;

namespace Erlang.Tests;

internal static class CollectorHibernateChildMain
{
    internal static async Task<int> Run(string[] arguments)
    {
        if (arguments.Length != 2 || arguments[0] != CollectorHibernateNames.ChildSwitch
            || !Path.IsPathFullyQualified(arguments[1]))
        {
            Console.Error.WriteLine(CollectorHibernateNames.InvalidArguments);

            return CollectorHibernateNames.ArgumentsExit;
        }
        try
        {
            await CollectorHibernateChecks.Run(arguments[1]);

            return CollectorHibernateNames.SuccessExit;
        }
        catch (Exception error)
        {
            Directory.CreateDirectory(arguments[1]);
            File.WriteAllText(
                Path.Combine(arguments[1], CollectorHibernateNames.FailureFile),
                JsonSerializer.Serialize(new { Failure = error.ToString() })
            );

            return CollectorHibernateNames.FailureExit;
        }
    }
}
