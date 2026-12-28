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
        if (modules[0].Profile == UtilityCheckNames.Run)
            UtilityReplay.AddHost(declared, options);
        if (modules[0].Profile == ServerCheckNames.Run)
            ServerReplay.AddHost(declared, options);
        if (modules[0].Profile == LibraryCheckNames.Run)
            LibraryReplay.AddHost(declared, options);
        if (modules[0].Profile is SharingCheckNames.Run or CallTypeCheckNames.Run)
            declared.ExceptWith(modules.Select(row => row.Base.Name));
        if (modules[0].Profile is AssemblerCheckNames.Run or SsaCheckNames.Run)
            AssemblerReplay.AddHost(modules, declared, options);
        if (modules[0].Profile is DataCheckNames.Run or XmlExportCheckNames.Run)
        {
            DataReplay.AddHost(declared, options);
            declared.ExceptWith(modules.Select(row => row.Base.Name));
        }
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
        Pid? server = null;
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
                if (module.Profile is DataCheckNames.Run or XmlExportCheckNames.Run)
                    await DataReplay.Configure(context, module.Base.Name);
                if (module.Profile == XmlExportCheckNames.Run && module.Base.Name == XmlExportCheckNames.Validator)
                    await XmlExportReplay.Configure(context);
                if (module.Profile == AssemblerCheckNames.Run && module.Base.Name == AssemblerCheckNames.Module)
                    await CapturedFunctionAdmission.Literals.Verify(context);
                if (module.Profile == TypeCheckNames.Run)
                    await TypeCaptureAdmission.Verify(context);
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
                if (module.Profile == UtilityCheckNames.Run && module.Base.Name == UtilityCheckNames.Names)
                    server = await UtilityReplay.Server(context);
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
        if (server is not null)
            await UtilityReplay.Terminated(runtime, server);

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
                    var remaining = module.Dependencies.Where(item => item != name);
                    if (module.Profile == AnnotationCheckNames.Run)
                    {
                        // The existing hand-written provider permits caller-chosen declarations.
                        // Its explicit graph must reject each missing provider at selection time.
                        _ = new RuntimeLibrarySelection([
                            module.Select(null),
                            .. remaining.Select(provider => RuntimeModuleSelection.Managed(provider))
                        ]);
                    }
                    else
                        RuntimeModuleSelection.Managed(module.Base.Name, remaining);
                    throw new InvalidDataException(Invalid);
                }
                catch (ArgumentException)
                {
                    refused++;
                }
            }
            LinkedCheckModule[] group = module.Profile is DataCheckNames.Run or XmlExportCheckNames.Run or AssemblerCheckNames.Run or SharingCheckNames.Run or SsaCheckNames.Run or CallTypeCheckNames.Run
                ? MarkupReplay.Reachable(module, modules)
                : [module];
            await using var one = await Start(group, null);
            foreach (var item in group)
                item.Base.Verify(one, false);
            bool logger = module.Dependencies.Contains(ServiceCheckNames.GenEvent, StringComparer.Ordinal);
            if (modules.Any(sibling => !group.Contains(sibling) && one.Modules.IsModuleLoaded(sibling.Base.Name)
                && !(logger && sibling.Base.Name == ServiceCheckNames.ConfigModule)))
                throw new InvalidDataException(WrongOwner + module.Base.Name);
            one.AssertManagedOnly();
        }

        return refused;
    }

    internal static async Task<int> Run(string[] args, bool ambientAtoms, byte[]? incoming)
    {
        string? root = args[2] == Original ? args[3] : null;
        byte[]? compiler = args[0] == CompilerCheckNames.Run ? File.ReadAllBytes(args[1]) : null;
        byte[]? types = args[0] == TypeCheckNames.Run ? File.ReadAllBytes(args[1]) : null;
        Term capture = args[0] switch
        {
            LibraryCheckNames.Run => TraversalCapture.Read(args[1], library: true),
            CompilerCheckNames.Run => CompilerCapture.Read(compiler!),
            TypeCheckNames.Run => TypeCaptureAdmission.Read(types!),
            SharingCheckNames.Run => SharingCaptureAdmission.Read(File.ReadAllBytes(args[1])),
            SsaCheckNames.Run => SsaCaptureAdmission.Read(File.ReadAllBytes(args[1])),
            CallTypeCheckNames.Run => CallTypeCaptureAdmission.Read(File.ReadAllBytes(args[1])),
            AssemblerCheckNames.Run => CapturedFunctionAdmission.Literals.ReadClosed(File.ReadAllBytes(args[1])),
            DataCheckNames.Run => CapturedFunctionAdmission.Characters.Read(File.ReadAllBytes(args[1])),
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
            TypeCheckNames.Run => (TypeCheckNames.Modules, TypeCheckNames.Entries, TypeCheckNames.Cases),
            SharingCheckNames.Run => (SharingCheckNames.Modules, SharingCheckNames.Entries, SharingCheckNames.Cases),
            SsaCheckNames.Run => (SsaCheckNames.Modules, SsaCheckNames.Entries, SsaCheckNames.Cases),
            CallTypeCheckNames.Run => (CallTypeCheckNames.Modules, CallTypeCheckNames.Entries, CallTypeCheckNames.Cases),
            UtilityCheckNames.Run => (UtilityCheckNames.Modules, UtilityCheckNames.Entries, UtilityCheckNames.Cases),
            AnnotationCheckNames.Run => (AnnotationCheckNames.Modules, AnnotationCheckNames.Entries, AnnotationCheckNames.Cases),
            AssemblerCheckNames.Run => (AssemblerCheckNames.Modules, AssemblerCheckNames.Entries, AssemblerCheckNames.Cases),
            XmlExportCheckNames.Run => (XmlExportCheckNames.Modules, XmlExportCheckNames.Entries, XmlExportCheckNames.Cases),
            DataCheckNames.Run => (DataCheckNames.Modules, DataCheckNames.Entries, DataCheckNames.Cases),
            _ => (Modules, Entries, Cases)
        };
        var modules = Cons.Items(capture).Cast<TupleTerm>().Select(row => new LinkedCheckModule(row, args[0])).ToArray();
        if (modules.Length != count || modules.Select(module => module.Base.Name).Distinct(StringComparer.Ordinal).Count() != count
            || modules.Sum(module => module.Base.Exports.Length) != entries
            || modules.Sum(module => module.Cases.Length) != cases)
            throw new InvalidDataException(Invalid);

        int refused = root is null ? await Selections(modules) : 0;
        await using var runtime = await Start(modules, root);
        if (args[0] == XmlExportCheckNames.Run)
            XmlExportReplay.Register(runtime.Modules);
        if (incoming is not null)
        {
            if (!ambientAtoms)
                throw new InvalidDataException(Invalid);
            var received = CaptureTransport.Decode(
                runtime,
                args[0],
                incoming,
                capture
            );
            if (received is null)
            {
                Console.Error.WriteLine(CaptureTransport.Changed);

                return CaptureTransport.Rejected;
            }
            modules = received;
        }
        else if (compiler is not null && !ambientAtoms)
            modules = CompilerCapture.InRuntime(runtime, compiler, capture);
        else if (types is not null && !ambientAtoms)
            modules = TypeCaptureAdmission.InRuntime(runtime, types, capture);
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
        int limit = args[0] is DataCheckNames.Run or XmlExportCheckNames.Run or TypeCheckNames.Run or AssemblerCheckNames.Run or SharingCheckNames.Run or SsaCheckNames.Run or CallTypeCheckNames.Run or AnnotationCheckNames.Run or UtilityCheckNames.Run ? results.Count : MaxDifferences;
        var mismatches = results.Where(item => !item.Match).Take(limit).Select(item => new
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
            typeAtomOrder = types is not null && !ambientAtoms ? TypeCheckNames.RecordAtoms : null,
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
        object output = incoming is null ? report : CaptureTransport.Report(incoming, report);
        Console.WriteLine(JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true }));

        return passed == cases && results.Count == cases ? 0 : 1;
    }
}
