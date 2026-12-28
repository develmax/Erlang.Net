using System.Text;
using System.Text.Json;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;

internal static class DirectOtpProgram
{
    internal static int Run(string[] args)
    {
        if (args is [N.Inspect, var sourceRoot, var inspection])
            return DirectOtpInspection.Run(sourceRoot, inspection);
        if (args is not ([N.Generate, _, _] or [N.Check or N.Reject or N.RejectLinked or N.RejectTraversal or N.RejectControl or N.RejectService or N.RejectServer or N.RejectManager or N.RejectLibrary or N.RejectCompiler or N.RejectData, _]))
        {
            Console.Error.WriteLine(D.Usage);

            return 2;
        }

        string root = Path.GetFullPath(args[1]);
        var plans = Enum.GetValues<DirectOtpProfile>().ToDictionary(profile => profile, profile => DirectOtpPlan.Load(root, profile));
        var plan = plans[DirectOtpProfile.Standalone];
        switch (args[0])
        {
            case N.Reject:
                return DirectOtpRejectChecks.Run(root, plan);
            case N.RejectLinked:
                return DirectOtpLinkedChecks.Run(root, plans[DirectOtpProfile.Linked]);
            case N.RejectTraversal:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Traversal], DirectOtpProfile.Traversal);
            case N.RejectData:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Data], DirectOtpProfile.Data);
            case N.RejectCompiler:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Compiler], DirectOtpProfile.Compiler);
            case N.RejectLibrary:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Library], DirectOtpProfile.Library);
            case N.RejectManager:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Manager], DirectOtpProfile.Manager);
            case N.RejectServer:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Traversal], DirectOtpProfile.Server);
            case N.RejectService:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Traversal], DirectOtpProfile.Service);
            case N.RejectControl:
                return DirectOtpTraversalChecks.Run(root, plans[DirectOtpProfile.Traversal], DirectOtpProfile.Control);
        }

        var emitter = new DirectOtpEmitter();
        foreach (var profile in Enum.GetValues<DirectOtpProfile>())
        {
            foreach (var input in plans[profile].Modules)
            {
                var source = new DirectOtpSource(input, profile);
                source.Read(root);
                emitter.Emit(source);
            }
        }
        emitter.EmitShared();
        emitter.Files.Add(N.Manifest, Manifest(root, plan, emitter));
        if (args[0] == N.Check)
            Compare(root, emitter.Files);
        else
            Write(Path.GetFullPath(args[2]), emitter.Files);

        return 0;
    }

    private static byte[] Manifest(string root, DirectOtpPlan plan, DirectOtpEmitter emitter)
    {
        var dependencies = Directory.EnumerateFiles(Path.Combine(root, N.CompilerGenerator), "*" + N.GeneratedExtension)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Concat(Enum.GetValues<DirectOtpProfile>().Select(DirectOtpPlan.InputFile))
            .Concat([N.RuntimeCompilerBinary, N.RuntimeBinary, N.RuntimeBinaryLayout, N.RuntimeFrame, N.RuntimeLibrary, N.RuntimeManager, N.RuntimeServer, N.RuntimeControl, N.RecordPass, N.RecordSource, N.RuntimeTraversal, N.RuntimeClosure, N.CompilerEntry, N.CompilerParser, N.CompilerPredefined, N.CompilerPredefinedSource, N.RuntimeFailure])
            .Order(StringComparer.Ordinal)
            .Select(path => new
            {
                Path = path,
                Sha256 = DirectOtpPlan.Hash(File.ReadAllBytes(Path.Combine(root, path)))
            });
        var report = new
        {
            Format = 10,
            plan.Otp,
            plan.Commit,
            GeneratorInputs = dependencies,
            Outputs = emitter.Files.Select(file => new { Path = file.Key, Sha256 = DirectOtpPlan.Hash(file.Value) }),
            ModuleCount = emitter.Modules.Count,
            FunctionCount = emitter.Modules.Sum(module => module.Functions.Length),
            emitter.Modules,
            LinkedModuleCount = emitter.LinkedModules.Count,
            LinkedFunctionCount = emitter.LinkedModules.Sum(module => module.Functions.Length),
            LinkedHelperCount = emitter.LinkedModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.LinkedModules,
            TraversalModuleCount = emitter.TraversalModules.Count,
            TraversalFunctionCount = emitter.TraversalModules.Sum(module => module.Functions.Length),
            TraversalHelperCount = emitter.TraversalModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.TraversalModules,
            ControlModuleCount = emitter.ControlModules.Count,
            ControlFunctionCount = emitter.ControlModules.Sum(module => module.Functions.Length),
            ControlHelperCount = emitter.ControlModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.ControlModules,
            ServiceModuleCount = emitter.ServiceModules.Count,
            ServiceFunctionCount = emitter.ServiceModules.Sum(module => module.Functions.Length),
            ServiceHelperCount = emitter.ServiceModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.ServiceModules,
            ServerModuleCount = emitter.ServerModules.Count,
            ServerFunctionCount = emitter.ServerModules.Sum(module => module.Functions.Length),
            ServerHelperCount = emitter.ServerModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.ServerModules,
            ManagerModuleCount = emitter.ManagerModules.Count,
            ManagerFunctionCount = emitter.ManagerModules.Sum(module => module.Functions.Length),
            ManagerHelperCount = emitter.ManagerModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.ManagerModules,
            LibraryModuleCount = emitter.LibraryModules.Count,
            LibraryFunctionCount = emitter.LibraryModules.Sum(module => module.Functions.Length),
            LibraryHelperCount = emitter.LibraryModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.LibraryModules,
            CompilerModuleCount = emitter.CompilerModules.Count,
            CompilerFunctionCount = emitter.CompilerModules.Sum(module => module.Functions.Length),
            CompilerHelperCount = emitter.CompilerModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.CompilerModules,
            DataModuleCount = emitter.DataModules.Count,
            DataFunctionCount = emitter.DataModules.Sum(module => module.Functions.Length),
            DataHelperCount = emitter.DataModules.Sum(module => module.Closure!.PrivateFunctions.Length),
            emitter.DataModules
        };
        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });

        return Encoding.UTF8.GetBytes(json.ReplaceLineEndings("\n") + "\n");
    }

    private static void Compare(string root, IReadOnlyDictionary<string, byte[]> outputs)
    {
        foreach (var pair in outputs)
        {
            string path = Path.Combine(root, pair.Key);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(pair.Value))
                throw new InvalidDataException(D.Regeneration + pair.Key);
        }
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root, N.OutputDirectory), "*" + N.GeneratedExtension, SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!outputs.ContainsKey(relative))
                throw new InvalidDataException(D.Regeneration + relative);
        }
    }

    private static void Write(string destination, IReadOnlyDictionary<string, byte[]> outputs)
    {
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new InvalidOperationException(D.Output + destination);
        foreach (var pair in outputs)
        {
            string path = Path.Combine(destination, pair.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var file = new FileStream(path, FileMode.CreateNew);
            file.Write(pair.Value);
        }
    }
}
