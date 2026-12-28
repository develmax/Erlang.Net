using Erlang;

internal static class EntryProbe
{
    internal static async Task Compare(string beam, string rows, string entry)
    {
        await using var vm = new ProcessRuntime(2);
        BeamModule? module = null;
        string stem = Path.GetFileNameWithoutExtension(beam);
        if (stem == "info_identity")
        {
            using var debug = vm.Modules.PrepareBeam(File.ReadAllBytes("tests/Erlang.Tests/Fixtures/DebugSame420/erts_debug.beam"),
                new BeamDependencySelection(["erlang"]));
            using var test = vm.Modules.PrepareBeam(File.ReadAllBytes(beam),
                new BeamDependencySelection(["erlang","erts_debug"]));
            if (vm.Modules.PublishPreparedBeam([debug,test]).Status != BeamPublicationStatus.Published) throw new Exception("identity");
        }
        else if (stem == "callback_roots")
        {
            using var test = vm.Modules.PrepareBeam(File.ReadAllBytes(beam),new BeamDependencySelection(["erlang","lists"]));
            if (vm.Modules.PublishPreparedBeam(test).Status != BeamPublicationStatus.Published)
                throw new Exception(stem);
        }
        else if (stem is "spawn_cost" or "red_case" or "receive_cost" or "gc_cost" or "slice_cost" or "entry_roots" or "stack_case" or "exception_heap" or "exception_values")
        {
            using var test = vm.Modules.PrepareBeam(File.ReadAllBytes(beam),new BeamDependencySelection(["erlang",stem]));
            if (vm.Modules.PublishPreparedBeam(test).Status != BeamPublicationStatus.Published)
                throw new Exception(stem);
        }
        else if (beam.EndsWith("magic_case.beam"))
        {
            const string path = "src/Otp/Original/Foundation/Erlang.Otp.Erts.Beam/Otp/ebin/";
            PreparedBeamImage Prepare(string file) => vm.Modules.PrepareBeam(File.ReadAllBytes(file),
                new BeamDependencySelection(["erlang","erts_internal","counters","atomics","binary","maps","lists"]));
            using var face = Prepare("tests/Erlang.Tests/Fixtures/CountersOriginal421/erts_internal.beam");
            await vm.InitializeModulesAsync(r =>
            {
                if (r.PublishPreparedBeam(face).Status != BeamPublicationStatus.Published) throw new Exception("face");
                RuntimeBootstrapAtomics.Register(vm,r);
            });
            using var atomics = Prepare(path+"atomics.beam");
            using var counters = Prepare(path+"counters.beam");
            using var test = Prepare(beam);
            if (vm.Modules.PublishPreparedBeam([atomics,counters,test]).Status != BeamPublicationStatus.Published) throw new Exception("set");
        }
        else module = BeamModule.Prepare(File.ReadAllBytes(beam));
        var reference = vm.ImportExternalTerm(File.ReadAllBytes(rows)).Term;
        int failures = 0;
        var observed = new HashSet<Term>();
        var required = new HashSet<Term>();
        foreach (TupleTerm r in Cons.Items(reference))
        {
            var name = r.Items[0];
            if (!required.Add(name)) throw new InvalidDataException("Duplicate oracle row");
            var actor = vm.Spawn(async c =>
            {
                try
                {
                    TupleTerm result;
                    try
                    {
                        result = (TupleTerm)(module is not null ? await module.Invoke(c, entry, name)
                            : await vm.Modules.Call(c, stem, entry, name));
                    }
                    catch (ErlangException failure) when(stem == "magic_case")
                    {
                        result = Term.Tuple(Term.A(failure.ExceptionClass), failure.Reason);
                    }
                    if(stem == "magic_case" && name.Equals(Term.A("all")))
                    {
                        Console.WriteLine("indices "+string.Join(",",Enumerable.Range(97,6).Select(i=>AtomNameRegistry.IndexOf(((char)i).ToString()))));
                        Console.WriteLine("all "+result);
                    }
                    var expected = (TupleTerm)r.Items[1];
                    if (stem == "spawn_cost")
                    {
                        Console.WriteLine($"heap {name} {expected} {result}");
                        if (name.Equals(Term.A("tags")))
                            Console.WriteLine("indices " + AtomNameRegistry.IndexOf("key") + "," + AtomNameRegistry.IndexOf("$process_label"));
                    }
                    if (!result.Equals(expected))
                    {
                        if(result.Items.Count != expected.Items.Count) Console.WriteLine($"{name} expected {expected} actual {result}");
                        for (int i = 0; i < Math.Min(expected.Items.Count, result.Items.Count); i++)
                        {
                            if (result.Items[i].Equals(expected.Items[i])) continue;
                            var first = expected.Items[i].ToString()!;
                            var second = result.Items[i].ToString()!;
                            int pos = 0;
                            while (pos < Math.Min(first.Length, second.Length) && first[pos] == second[pos]) pos++;
                            Console.WriteLine($"{name} field {i} offset {pos} OTP {first.Substring(pos,Math.Min(72,first.Length-pos))} CLR {second.Substring(pos,Math.Min(72,second.Length-pos))}");
                        }
                        Console.WriteLine($"mismatch {name}");
                        failures++;
                    }
                    else Console.WriteLine($"matched {name}");
                    observed.Add(name);
                }
                catch (Exception ex)
                {
                    failures++;
                    Console.WriteLine(ex);
                }
                return Term.A("ok");
            });
            await actor.Completion.WaitAsync(TimeSpan.FromSeconds(45));
        }
        if (observed.Count == 0 || !observed.SetEquals(required))
            throw new InvalidOperationException("Incomplete process observations");
        if (failures != 0)
        {
            Console.WriteLine($"mismatches {failures}");
            Environment.ExitCode = 1;
        }
    }
}
