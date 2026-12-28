using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using static Erlang.Tests.EtsTraversalOrderNames;

namespace Erlang.Tests;

internal static class EtsTraversalOrderChecks
{
    internal static async Task Run()
    {
        var assembly = typeof(EtsTraversalOrderChecks).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(name => name.EndsWith(Resource, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(resource)!;
        using var buffer = new MemoryStream();
        input.CopyTo(buffer);
        byte[] data = buffer.ToArray();
        if (Convert.ToHexString(SHA256.HashData(data)) != Digest)
            throw new InvalidDataException(Failure);

        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(Module)]);
        await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(selection,
            new RuntimeLibraryStartupOptions { ManagedOnly = true }, CancellationToken.None);
        Exception? failure = null;
        int tables = 0;
        int observations = 0;
        var worker = runtime.Spawn(async context =>
        {
            ValueTask<Term> Ets(string function, params Term[] arguments)
                => runtime.Modules.Call(
                    context,
                    Module,
                    function,
                    arguments
                );

            try
            {
                foreach (TupleTerm test in Cons.Items(ExternalTermFormat.Decode(data)))
                {
                    var table = await Ets(New, Term.A(Table), Term.List(test.Items[0]));
                    tables++;
                    if (test.Items[1] is Atom { Name: Batch })
                        await Ets(Insert, table, test.Items[2]);
                    else
                    {
                        foreach (var row in Cons.Items(test.Items[2]))
                            await Ets(Insert, table, row);
                    }

                    foreach (TupleTerm query in Cons.Items(test.Items[3]))
                    {
                        string function = ((Atom)query.Items[0]).Name;
                        Term[] arguments = [table, .. Cons.Items(query.Items[1])];
                        Term value = await Ets(function, arguments);
                        observations++;
                        if (!value.Equals(query.Items[2]))
                            throw new InvalidDataException($"{Failure} {tables}/{observations} {function} {query.Items[2]} {value}");
                    }
                    await Ets(Delete, table);
                }
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var status = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(60));
        if (failure is not null)
            ExceptionDispatchInfo.Capture(failure).Throw();
        runtime.AssertManagedOnly();
        if (status is not Atom { Name: Normal } || tables != TableCount || observations != ObservationCount)
            throw new InvalidDataException(Failure);
    }
}
