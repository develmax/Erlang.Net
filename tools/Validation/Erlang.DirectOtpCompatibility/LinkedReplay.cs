using Erlang;
using System.Text.Json;
using static DirectCheckNames;
using static LinkedCheckNames;

internal static class LinkedReplay
{
    private static Task<ProcessRuntime> Start(LinkedCheckModule[] modules, string? root)
    {
        var options = modules.Select(module => module.Select(root)).ToList();
        var declared = options.SelectMany(entry => entry.Dependencies).ToHashSet(StringComparer.Ordinal);
        if (modules[0].Profile == ServerCheckNames.Run)
            ServerReplay.AddHost(declared, options);
        if (modules[0].Profile == LibraryCheckNames.Run)
            LibraryReplay.AddHost(declared, options);
        if (modules[0].Profile == ManagerCheckNames.Run)
            ManagerReplay.AddHost(declared, options);
        if (declared.Contains(ServiceCheckNames.GenEvent) && modules[0].Profile is not (ServerCheckNames.Run or ManagerCheckNames.Run or LibraryCheckNames.Run))
        {
            declared.Add(ServiceCheckNames.CommonTest);
            declared.Add(ServiceCheckNames.Logger);
            declared.UnionWith(ServiceCheckNames.ConfigLibrary);
            if (options.All(entry => entry.Module != ServiceCheckNames.ConfigModule))
                options.Add(RuntimeModuleSelection.Managed(ServiceCheckNames.ConfigModule, ServiceCheckNames.ConfigLibrary));
            declared.UnionWith(ServiceModules);
        }
        if (declared.Contains(Supervisor) || declared.Contains(ControlCheckNames.FtpSupervisor))
            declared.UnionWith(ServiceModules);
        if (root is not null)
            declared.Add(ErlangModule);
        foreach (string name in declared.Order(StringComparer.Ordinal))
            options.Add(name is ControlCheckNames.FtpSupervisor or ServiceCheckNames.TransportSupervisor
                ? RuntimeModuleSelection.Managed(name, [Supervisor])
                : RuntimeModuleSelection.Managed(name));

        return ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(options),
            new RuntimeLibraryStartupOptions { ManagedOnly = root is null },
            CancellationToken.None
        );
    }

    private static async Task<DirectObservation[]> Exercise(ProcessRuntime runtime, LinkedCheckModule module)
    {
        var done = new TaskCompletionSource<DirectObservation[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = runtime.Spawn(async context =>
        {
            try
            {
                if (module.Profile == ServiceCheckNames.Run)
                {
                    context.TrapExits = true;
                    await ServiceReplay.Configure(context);
                }
                if (module.Profile == LibraryCheckNames.Run)
                    await LibraryReplay.Configure(context, module.Base.Name);
                if (module.Profile == CompilerCheckNames.Run && module.Base.Name == CompilerCheckNames.Pretty)
                    await CompilerCapture.Verify(context);
                if (module.Profile is ServerCheckNames.Run or ManagerCheckNames.Run)
                    await ServerReplay.Configure(context, module.Base.Name);
                if (module.Base.Name == ControlCheckNames.Snmp)
                    ControlReporter.Register(context.Runtime.Modules);
                var observations = new List<DirectObservation>();
                foreach (var test in module.Cases)
                    observations.Add(await LinkedSupervisor.Observe(context, test));
                if (module.Profile == ServerCheckNames.Run)
                    await ServerReplay.Close(context, module.Base.Name);
                done.TrySetResult(observations.ToArray());
            }
            catch (Exception error)
            {
                done.TrySetException(error);
            }

            return Nil.Value;
        });
        var first = await Task.WhenAny(done.Task, worker.Completion).WaitAsync(DirectCheckNames.Timeout);
        if (!done.Task.IsCompleted)
        {
            await first;
            throw new InvalidDataException(Mismatch + module.Base.Name);
        }
        var result = await done.Task;
        await worker.Completion.WaitAsync(Deadline);

        return result;
    }

    private static async Task<int> Selections(LinkedCheckModule[] modules)
    {
        int refused = 0;
        foreach (var module in modules)
        {
            foreach (string name in module.Dependencies)
            {
                try
                {
                    RuntimeModuleSelection.Managed(module.Base.Name, module.Dependencies.Where(item => item != name));
                    throw new InvalidDataException(Invalid);
                }
                catch (ArgumentException)
                {
                    refused++;
                }
            }
            await using var one = await Start([module], null);
            module.Base.Verify(one, false);
            bool logger = module.Dependencies.Contains(ServiceCheckNames.GenEvent, StringComparer.Ordinal);
            if (modules.Any(sibling => sibling != module && one.Modules.IsModuleLoaded(sibling.Base.Name)
                && !(logger && sibling.Base.Name == ServiceCheckNames.ConfigModule)))
                throw new InvalidDataException(WrongOwner + module.Base.Name);
            one.AssertManagedOnly();
        }

        return refused;
    }

    internal static async Task<int> Run(string[] args, bool ambientAtoms)
    {
        string? root = args[2] == Original ? args[3] : null;
        byte[]? compiler = args[0] == CompilerCheckNames.Run ? File.ReadAllBytes(args[1]) : null;
        Term capture = args[0] switch
        {
            LibraryCheckNames.Run => TraversalCapture.Read(args[1], library: true),
            CompilerCheckNames.Run => CompilerCapture.Read(compiler!),
            _ => ExternalTermFormat.Decode(File.ReadAllBytes(args[1]))
        };
        var (count, entries, cases) = args[0] switch
        {
            ControlCheckNames.Run => (ControlCheckNames.Modules, ControlCheckNames.Entries, ControlCheckNames.Cases),
            ServiceCheckNames.Run => (ServiceCheckNames.Modules, ServiceCheckNames.Entries, ServiceCheckNames.Cases),
            ServerCheckNames.Run => (ServerCheckNames.Modules, ServerCheckNames.Entries, ServerCheckNames.Cases),
            ManagerCheckNames.Run => (ManagerCheckNames.Modules, ManagerCheckNames.Entries, ManagerCheckNames.Cases),
            LibraryCheckNames.Run => (LibraryCheckNames.Modules, LibraryCheckNames.Entries, LibraryCheckNames.Cases),
            CompilerCheckNames.Run => (CompilerCheckNames.Modules, CompilerCheckNames.Entries, CompilerCheckNames.Cases),
            _ => (Modules, Entries, Cases)
        };
        var modules = Cons.Items(capture).Cast<TupleTerm>().Select(row => new LinkedCheckModule(row, args[0])).ToArray();
        if (modules.Length != count || modules.Select(module => module.Base.Name).Distinct(StringComparer.Ordinal).Count() != count
            || modules.Sum(module => module.Base.Exports.Length) != entries
            || modules.Sum(module => module.Cases.Length) != cases)
            throw new InvalidDataException(Invalid);

        int refused = root is null ? await Selections(modules) : 0;
        await using var runtime = await Start(modules, root);
        if (compiler is not null && !ambientAtoms)
            modules = CompilerCapture.InRuntime(runtime, compiler, capture);
        var results = new List<DirectObservation>();
        long before = GC.GetTotalAllocatedBytes();
        foreach (var module in modules)
        {
            module.Base.Verify(runtime, root is not null, module.SelectedDependencies(root is not null));
            var rows = await Exercise(runtime, module);
            results.AddRange(rows);
            module.Base.Verify(runtime, root is not null, module.SelectedDependencies(root is not null));
        }
        long allocated = GC.GetTotalAllocatedBytes() - before;
        if (root is null)
            runtime.AssertManagedOnly();

        var byEntry = results.GroupBy(item => item.Probe.Key).Select(group => new
        {
            module = group.Key.Item1,
            function = group.Key.Item2,
            arity = group.Key.Item3,
            total = group.Count(),
            passed = group.Count(item => item.Match),
            results = group.Count(item => item.SameResult),
            exceptions = group.Count(item => item.Probe.Exception),
            traces = group.Count(item => item.SameTrace)
        });
        var mismatches = results.Where(item => !item.Match).Take(MaxDifferences).Select(item => new
        {
            item.Probe.Module,
            item.Probe.Function,
            args = Cons.From(item.Probe.Arguments).ToString(),
            expected = item.Probe.Expected.ToString(),
            actual = item.Actual.ToString()
        });
        int passed = results.Count(item => item.Match);
        var report = new
        {
            mode = args[2],
            graphAtomOrder = compiler is not null && !ambientAtoms ? CompilerCheckNames.GraphAtoms : null,
            runtime.ManagedOnly,
            moduleCount = modules.Length,
            individuallySelected = root is null ? modules.Length : 0,
            refused,
            kinds = modules.SelectMany(module => module.Cases).GroupBy(test => test.Kind).ToDictionary(group => group.Key, group => group.Count()),
            total = results.Count,
            passed,
            results = results.Count(item => item.SameResult),
            exceptions = results.Count(item => item.Probe.Exception),
            traces = results.Count(item => item.SameTrace),
            entries = byEntry,
            owners = runtime.LibrarySelection.Modules.Select(m => new
            {
                m.Module,
                backend = m.Backend.ToString(),
                m.InputSha256,
                assemblies = m.ManagedAssemblies
            }),
            allocatedProcessBytes = allocated,
            peakWorkingSetBytes = System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64,
            failures = mismatches
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));

        return passed == cases && results.Count == cases ? 0 : 1;
    }
}
