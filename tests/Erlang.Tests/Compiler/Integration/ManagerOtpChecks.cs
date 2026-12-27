using M = Erlang.DirectOtpModuleNames;
using G = Erlang.Tests.GenContractNames;
using S = Erlang.Tests.LinkedOtpTestNames;
using D = Erlang.Tests.DirectOtpTestNames;
using V = Erlang.Tests.ServiceOtpTestNames;
using C = Erlang.Tests.ControlOtpTestNames;
using static Erlang.Tests.ManagerOtpTestNames;
using static Erlang.Term;
using static Erlang.ErlangBooleanAtoms;

namespace Erlang.Tests;

internal static partial class ManagerOtpChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Owners, VerifyOwners);
        test(Demand, VerifyClosure);
        test(ManagerOtpTestNames.Random, () => Run(Draw));
        test(Isolation, Independent);
        test(Nested, () => Run(Delete));
        test(Missing, () => Run(TableFailure));
        test(Counters, () => Run(CountAndReset));
        test(Mnesia, () => Run(Checkpoint));
        test(Diameter, () => Run(WorkerSpecs));
        test(Network, () => Run(Application));
        test(Distribution, () => Run(Options));
        test(Behaviour, () => Run(Declarations));
        test(Subscriber, () => Run(Notifications));
        test(ParentType, () => Run(UnconditionalError));
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static Task<ProcessRuntime> Create()
    {
        string[] selected = [.. M.Manager, M.Name_logger_config, M.Name_ssl_admin_sup, M.Name_mnesia_kernel_sup, M.Name_tftp_sup];
        var options = selected.Select(name => RuntimeModuleSelection.Managed(name, M.Required(name))).ToList();
        var dependencies = options.SelectMany(item => item.Dependencies).ToHashSet(StringComparer.Ordinal);
        dependencies.UnionWith(G.Dependencies);
        dependencies.UnionWith([V.GenEvent, V.Logger]);
        dependencies.ExceptWith(selected);
        foreach (string name in dependencies.Order(StringComparer.Ordinal))
            options.Add(RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(options),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );
    }

    private static async Task Run(Func<ProcessContext, Task> test)
    {
        await using var runtime = await Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await caller.InvokeAsync(async context =>
        {
            context.TrapExits = true;
            await test(context);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static ValueTask<Term> Call(
        ProcessContext context,
        string module,
        string function,
        params Term[] args
    ) => context.Runtime.Modules.Call(
        context,
        module,
        function,
        args
    );

    private static async Task VerifyOwners()
    {
        Require(M.Manager.Length == Count);
        int refused = 0;
        foreach (string module in M.Manager)
        {
            var names = M.Required(module);
            foreach (string missing in names)
            {
                try
                {
                    RuntimeModuleSelection.Managed(module, names.Where(name => name != missing));
                    throw new InvalidOperationException(Failure);
                }
                catch (ArgumentException)
                {
                    refused++;
                }
            }
        }
        Require(refused == Required);
        await using var runtime = await Create();
        var rows = runtime.LibrarySelection.Modules.Where(row => M.Manager.Contains(row.Module, StringComparer.Ordinal)).ToArray();
        Require(rows.Length == Count && rows.Sum(row => row.Exports.Count) == Exports);
        Require(rows.All(row => row.Backend == RuntimeModuleBackend.Managed && row.ManagedAssemblies.Count > 0));
        foreach (var (module, function, arity) in Private)
            Require(!runtime.Modules.HasExport(module, function, arity));
        runtime.AssertManagedOnly();
    }

    private static async Task VerifyClosure()
    {
        var modules = new[] { M.Name_tftp_app, M.Name_mnesia_checkpoint_sup, M.Name_ssl_dist_admin_sup };
        foreach (string name in modules)
        {
            string[] required = M.Required(name);
            string child = required.Single(item => M.Server.Contains(item, StringComparer.Ordinal));
            var chosen = new List<RuntimeModuleSelection>
            {
                RuntimeModuleSelection.Managed(name, required)
            };
            chosen.AddRange(required.Where(item => item != child).Select(item => RuntimeModuleSelection.Managed(item)));
            try
            {
                await using var unexpected = await ProcessRuntime.CreateWithOptionsAsync(
                    new RuntimeLibrarySelection(chosen),
                    new RuntimeLibraryStartupOptions { ManagedOnly = true },
                    CancellationToken.None
                );
                throw new InvalidOperationException(Failure);
            }
            catch (ArgumentException error)
            {
                Require(error.ParamName == nameof(modules) && chosen.All(item => item.Module != child));
            }
        }
    }

    private static async Task Draw(ProcessContext context)
    {
        var original = await Call(
            context,
            M.Name_random,
            Seed,
            I(12)
        );
        Require(original.Equals(A(ServerOtpTestNames.Undefined)));
        int[] expected = [85, 609, 873, 913, 582, 287, 971, 864, 497, 76];
        foreach (int number in expected)
            Require((await Call(
                context,
                M.Name_random,
                Uniform,
                I(999)
            )).Equals(I(number)));
        var state = await Call(
            context,
            M.Name_random,
            UniformState,
            I(99),
            Tuple(I(1), I(2), I(3))
        );
        Require(state.Equals(Tuple(I(4), Tuple(I(171), I(344), I(510)))));
        var prior = await Call(context, M.Name_random, Seed);
        Require(prior.Equals(Tuple(I(18240), I(15913), I(28753))));
    }

    private static async Task Independent()
    {
        await using var runtime = await Create();

        async Task Exercise()
        {
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                await Draw(context);

                return true;
            });
        }

        await Task.WhenAll(Exercise(), Exercise(), Exercise());
        runtime.AssertManagedOnly();
    }
}
