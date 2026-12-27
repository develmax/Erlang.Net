using Erlang;
using System.Diagnostics;
using System.Security.Cryptography;

const string calendar = "calendar";
const string suite = "calendar_SUITE";
string[] dependencies = ["erlang", "lists", "proplists"];
var otp = Path.GetFullPath(args[0]);
var work = Path.GetFullPath(args[1]);
if (!string.Equals(Path.GetDirectoryName(typeof(ProcessRuntime).Assembly.Location),
        Path.GetFullPath(args[2]), StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Loaded an unexpected runtime assembly");
var bytes = File.ReadAllBytes(Path.Combine(otp, "Erlang.Otp.Stdlib.Beam/Otp/calendar.beam"));
var os = File.ReadAllBytes(Path.Combine(otp, "Erlang.Otp.Kernel.Beam/Otp/ebin/os.beam"));
var suiteImage = File.ReadAllBytes(Path.Combine(work, "calendar_SUITE.beam"));
var expected = File.ReadAllBytes(Path.Combine(work, "suite.etf"));
var rows = Cons.Items(ExternalTermFormat.Decode(expected)).Cast<TupleTerm>().ToArray();
if (rows.Length != 17 || rows.Any(row => row.Items[1] is not TupleTerm { Items: [Atom { Name: "ok" }, _] }))
    throw new InvalidOperationException("The oracle must complete all 17 calendar_SUITE cases successfully");

bool failed = false;
foreach (var managed in new[] { true, false })
{
    var selected = managed
        ? RuntimeModuleSelection.Managed(calendar, dependencies)
        : RuntimeModuleSelection.Beam(calendar, bytes, dependencies);
    var osModule = RuntimeModuleSelection.BeamWithRegistryImports("os", os, dependencies.Append(calendar));
    var testModule = RuntimeModuleSelection.Beam(suite, suiteImage, ["calendar", "erlang", "lists", "os"]);
    var choices = new RuntimeLibrarySelection(dependencies.Select(RuntimeModuleSelection.Managed)
        .Append(selected).Append(osModule).Append(testModule));
    await using var engine = await ProcessRuntime.CreateAsync(choices);
    var receipt = engine.LibrarySelection.Modules.Single(s => s.Module == calendar);
    var backend = receipt.Backend.ToString();
    if (managed != (receipt.Backend == RuntimeModuleBackend.Managed))
        throw new InvalidOperationException("Unexpected backend");
    Console.WriteLine($"{backend} calendar, original calendar_SUITE and OTP os:type/0");
    var init = await Call("init_per_suite", Nil.Value);
    if (init is not TupleTerm { Items: [Atom { Name: "ok" }, Nil] })
        throw new InvalidOperationException($"Unexpected suite setup {init}");
    var observations = new List<Term>();
    foreach (TupleTerm row in rows)
    {
        var name = ((Atom)row.Items[0]).Name;
        var watch = Stopwatch.StartNew();
        Term actual = await Call(name, Nil.Value);
        observations.Add(Term.Tuple(row.Items[0], actual));
        bool matches = actual.Equals(row.Items[1]);
        failed |= !matches;
        Console.WriteLine($"{backend} {name} {(matches ? "pass" : "FAIL")} {watch.ElapsedMilliseconds} ms {actual.ToString()![..Math.Min(580,actual.ToString()!.Length)]}");
    }
    var end = await Call("end_per_suite", Nil.Value);
    if (end is not TupleTerm { Items: [Atom { Name: "ok" }, Atom { Name: "ok" }] })
        throw new InvalidOperationException($"Unexpected suite teardown {end}");
    byte[] observed = ExternalTermFormat.Encode(Cons.From(observations));
    File.WriteAllBytes(Path.Combine(work,backend + "-suite.etf"),observed);
    failed |= !expected.SequenceEqual(observed);
    Console.WriteLine($"{backend} SHA-256 {Convert.ToHexString(SHA256.HashData(observed))}");

    async Task<Term> Call(string name, Term config)
    {
        Term? result = null;
        Exception? unexpected = null;
        var process = engine.Spawn(async context =>
        {
            try
            {
                result = Term.Tuple(Term.A("ok"), await engine.Modules.Call(context, suite, name, config));
            }
            catch (ErlangException ex)
            {
                result = Term.Tuple(Term.A(ex.ExceptionClass), ex.Reason, ex.StackTraceTerm);
            }
            catch (Exception ex)
            {
                unexpected = ex;
            }
            return Term.A("ok");
        });
        Term status = await process.Completion.WaitAsync(TimeSpan.FromMinutes(10));
        if (unexpected is not null || status is not Atom { Name: "normal" } || result is null)
            throw new InvalidOperationException($"Unexpected {name} exit {status}", unexpected);

        return result;
    }
}
return failed ? 1 : 0;
