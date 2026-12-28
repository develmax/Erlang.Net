using Erlang;
using System.Text.Json;
using static CoreCheckNames;

internal static class CoreCheckSuite
{
    // The test module executes as BEAM. The module under test is selected as
    // Managed before publishing any helpers and its owner is checked again
    // after execution. This lane never counts towards the managed-only gate.
    internal static async Task<int> Execute(string path)
    {
        var fixture = (TupleTerm)ExternalTermFormat.Decode(File.ReadAllBytes(path));
        string module = ((Atom)fixture.Items[0]).Name;
        if (module is not (Trees or Clauses))
            throw new InvalidDataException(UnsupportedCorpus);
        string target = module == Trees ? CompileSuite : FoldHelper;
        int expected = module == Trees ? SuiteCases : FoldCases;
        var selection = new RuntimeLibrarySelection(ManagedSelection(module));
        await using var runtime = await ProcessRuntime.CreateAsync(selection);
        var selected = runtime.LibrarySelection.Modules.Single(row => row.Module == module);
        var helpers = new List<string>();
        foreach (TupleTerm helper in Cons.Items(fixture.Items[1]))
        {
            string name = ((Atom)helper.Items[0]).Name;
            var imports = Cons.Items(helper.Items[2]).Cast<Atom>().Select(atom => atom.Name);
            var image = runtime.Modules.PrepareBeam(((BitString)helper.Items[1]).ToArray(), new BeamDependencySelection(imports));
            if (image.Name != name || name != target || runtime.Modules.PublishPreparedBeam(image).Status != BeamPublicationStatus.Published)
                throw new InvalidDataException(SuiteFailed);
            helpers.Add(name);
        }

        int passed = 0;
        var rows = Cons.Items(fixture.Items[2]).Cast<TupleTerm>().ToArray();
        var failures = new List<object>();
        var cases = new List<object>();
        var deadline = Deadline;
        foreach (TupleTerm row in rows)
        {
            string label = row.Items[1].ToString()!;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            var done = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
            ProcessHandle worker = runtime.Spawn(async context =>
            {
                try
                {
                    Term value = await runtime.Modules.Call(
                        context,
                        ((Atom)row.Items[0]).Name,
                        ((Atom)row.Items[1]).Name,
                        Cons.Items(row.Items[2]).ToArray()
                    );
                    done.TrySetResult(Term.Tuple(Term.A(Value), value));
                }
                catch (ErlangException error)
                {
                    done.TrySetResult(Term.Tuple(
                        Term.A(ExceptionTag),
                        Term.A(error.ExceptionClass),
                        error.Reason,
                        error.StackTraceTerm
                    ));
                }
                catch (Exception error)
                {
                    done.TrySetException(error);
                }

                return Nil.Value;
            });
            Term actual;
            try
            {
                actual = await done.Task.WaitAsync(deadline);
                await worker.Completion.WaitAsync(deadline);
            }
            catch (TimeoutException timeout)
            {
                throw new TimeoutException(SuiteTimeout + label, timeout);
            }
            bool ok = actual.Equals(row.Items[3]);
            cases.Add(new
            {
                name = label,
                group = row.Items[0].ToString(),
                passed = ok,
                milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds
            });
            if (ok)
                passed++;
            else
            {
                string detail = actual.ToString()!;
                failures.Add(new
                {
                    group = row.Items[0].ToString(),
                    name = row.Items[1].ToString(),
                    actual = detail.Length > DiagnosticLength ? detail[..DiagnosticLength] : detail
                });
            }
        }
        if (!helpers.SequenceEqual([target]) || rows.Length != expected || selected.Backend != RuntimeModuleBackend.Managed
            || !ReferenceEquals(runtime.Modules.CurrentCodeImage(module), selected.Image)
            || selected.Exports.Any(e => runtime.Modules.SourceOwner(module, e.Name, e.Arity) is PreparedBeamImage))
            throw new InvalidDataException(UnsupportedCorpus);
        Console.WriteLine(JsonSerializer.Serialize(
            new
            {
                module,
                backend = selected.Backend.ToString(),
                runtime.ManagedOnly,
                helpers,
                total = rows.Length,
                passed,
                cases,
                failures
            },
            new JsonSerializerOptions { WriteIndented = true }
        ));

        return passed == rows.Length ? 0 : 1;
    }
}
