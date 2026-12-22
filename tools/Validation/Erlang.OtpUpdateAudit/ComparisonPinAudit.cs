using Erlang;

internal static class ComparisonPinAudit
{
    internal static async Task<int> Run(string path, bool extended)
    {
        const string module = "erts_internal";
        const string function = "cmp_term";
        foreach (bool original in new[] { false, true })
        {
            var choice = original
                ? RuntimeModuleSelection.BeamWithRegistryImports(module, File.ReadAllBytes(path), [])
                : RuntimeModuleSelection.Managed(module);
            await using var runtime = await ProcessRuntime.CreateAsync(
                new RuntimeLibrarySelection([choice]),
                RuntimeNativePrimitives.InternalScalars413,
                CancellationToken.None
            );
            var registry = runtime.Modules;
            if (!registry.HasExport(module, function, 2) || registry.HasExport(module, function, 4) != extended)
                return 1;

            bool matched = false;
            var check = runtime.Spawn(async caller =>
            {
                foreach (int arity in new[] { 2, 4 })
                {
                    var result = await registry.Call(
                        caller,
                        "erlang",
                        "is_builtin",
                        Term.A(module),
                        Term.A(function),
                        Term.I(arity)
                    );
                    if (result is not Atom flag || flag.Name != ((arity == 4) == extended ? "true" : "false"))
                        return Term.A("error");
                }

                var comparison = await registry.Call(
                    caller,
                    module,
                    function,
                    Term.I(1),
                    new FloatTerm(1.0)
                );

                matched = comparison is Integer value && value.Value == -1;

                return Term.A("ok");
            });
            var reason = await check.Completion.WaitAsync(TimeSpan.FromSeconds(30));
            if (reason is not Atom { Name: "normal" } || !matched)
            {
                Console.Error.WriteLine(reason);

                return 1;
            }

            Console.WriteLine(choice.Backend);
        }

        return 0;
    }
}
