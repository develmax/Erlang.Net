using Erlang;

namespace Erlang.Tests;

internal static class BootstrapOwnershipChecks
{
    internal static async Task Run()
    {
        await using (var canonical = new ProcessRuntime())
            await canonical.InitializeModulesAsync(registry =>
            {
                RuntimeBootstrapFileSystem.Register(canonical, registry);
                RuntimeBootstrapFileSystem.Register(canonical, registry);
            });
        foreach (bool sourceOwned in new[] { false, true })
        {
            await using var runtime = new ProcessRuntime();
            object owner = new();
            int calls = 0;
            await runtime.InitializeModulesAsync(registry =>
            {
                ErlangFunction substitute = (_, _) =>
                {
                    calls++;

                    return ValueTask.FromResult<Term>(Term.A(BootstrapOwnershipNames.Unexpected));
                };
                foreach ((string function, int arity) in new[]
                {
                    (KernelBootOriginalNames.SpawnSystem, 3), (BootstrapOwnershipNames.IsSystem, 1)
                })
                {
                    if (sourceOwned)
                        registry.RegisterSource(
                            KernelBootOriginalNames.Internal,
                            function,
                            arity,
                            substitute,
                            owner
                        );
                    else
                        registry.Register(
                            KernelBootOriginalNames.Internal,
                            function,
                            arity,
                            substitute
                        );
                }
                bool refused = false;
                try
                {
                    RuntimeBootstrapFileSystem.Register(runtime, registry);
                }
                catch (InvalidOperationException error) when (error.Message == BootstrapOwnershipNames.Conflict)
                {
                    refused = true;
                }
                KernelBootOriginalAccess.Require(refused && calls == 0);
                foreach ((string function, int arity) in new[]
                {
                    (KernelBootOriginalNames.SpawnSystem, 3), (BootstrapOwnershipNames.IsSystem, 1)
                })
                    KernelBootOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(
                        KernelBootOriginalNames.Internal, function, arity), sourceOwned ? owner : null));
            });
        }
    }
}
