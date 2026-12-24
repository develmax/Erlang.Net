using System.Security.Cryptography;
using System.Text.Json;
using Erlang;

internal static class ManagedContractAudit
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true };

    internal static async Task<int> Run(
        string repository,
        string inputs,
        string output,
        string[] selectable,
        Dictionary<string, string> images,
        Func<IEnumerable<string>, string?, Task<ProcessRuntime>> start
    )
    {
        using var reference = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(inputs, "contracts.json")));
        using var baseline = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(repository, "reference-baseline.json")));
        using var ledger = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(repository, "docs", "mfa-compatibility.json")));
        var tag = reference.RootElement.GetProperty("tag").GetString();
        var commit = baseline.RootElement.GetProperty("commit").GetString();
        if (tag != baseline.RootElement.GetProperty("tag").GetString()
            || tag != ledger.RootElement.GetProperty("Tag").GetString()
            || commit != ledger.RootElement.GetProperty("Commit").GetString())
            throw new InvalidDataException("OTP reference and compatibility ledger pins disagree.");

        var previous = ledger.RootElement.GetProperty("Entries").EnumerateArray().ToDictionary(
            row => (row.GetProperty("Module").GetString(), row.GetProperty("Function").GetString() + "/" + row.GetProperty("Arity").GetInt32()),
            row => row.GetProperty("Status").GetString()
        );
        var modules = reference.RootElement.GetProperty("modules");
        string setsHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(images["sets"])));
        if (setsHash != reference.RootElement.GetProperty("sets_sha256").GetString())
            throw new InvalidDataException("Reference BEAM mismatch for sets.");
        var bytes = File.ReadAllBytes(Path.Combine(inputs, "cases.etf"));
        string casesHash = Convert.ToHexString(SHA256.HashData(bytes));
        if (casesHash != reference.RootElement.GetProperty("cases_sha256").GetString())
            throw new InvalidDataException("Contract cases do not match the OTP capture.");

        // External fun references must be imported by the runtime invoking them.
        ILookup<string, Term[]> Decode(ProcessRuntime runtime)
        {
            var capture = runtime.ImportExternalTerm(bytes);
            if (capture.Used != bytes.Length)
                throw new InvalidDataException("Unexpected trailing data in the OTP capture.");

            return Cons.Items(capture.Term).Select(item => Cons.Items(item).ToArray())
                .ToLookup(row => ((Atom)row[0]).Name);
        }

        await using var index = new ProcessRuntime();
        var cases = Decode(index);
        var names = selectable.Order(StringComparer.Ordinal).ToArray();
        if (names.Length == 0 || !names.SequenceEqual(modules.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal))
            || !names.SequenceEqual(cases.Select(group => group.Key).Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Every selected module must have an OTP image and contract cases.");

        var failures = new List<string>();
        if (!await RejectUnpinnedImage(images["erlang"]))
            failures.Add("erlang/unpinned");
        var results = new List<object>();
        var entries = new List<object>();
        int outsideLedger = 0;
        foreach (string name in names)
        {
            var oracle = modules.GetProperty(name);
            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(images[name])));
            if (hash != oracle.GetProperty("sha256").GetString())
                throw new InvalidDataException("Reference BEAM mismatch for " + name);
            var expected = oracle.GetProperty("exports").EnumerateArray().Select(x => x.GetString()!).ToArray();
            var covered = cases[name].ToLookup(row => ((Atom)row[1]).Name + "/" + Cons.Items(row[2]).Count());
            foreach (var signature in expected)
            {
                if (!previous.TryGetValue((name, signature), out string? historical))
                    outsideLedger++;
                entries.Add(new
                {
                    module = name,
                    signature,
                    historical,
                    casesPerBackend = covered[signature].Count(),
                    managed = "Needs verification",
                    beam = "Needs verification"
                });
            }

            foreach (bool original in new[] { false, true })
            {
                string backend = original ? "Beam" : "Managed";
                string id = name + "/" + backend;
                try
                {
                    await using var engine = await start(Dependencies(name, original).Append(name), original ? name : null);
                    var selected = engine.LibrarySelection.Modules.Single(x => x.Module == name);
                    var actual = engine.Modules.Exports.Where(x => x.Module == name && x.Function != "module_info")
                        .Select(x => x.Function + "/" + x.Arity).Order(StringComparer.Ordinal).ToArray();
                    string[] missing = expected.Except(actual).ToArray();
                    string[] extra = actual.Except(expected).ToArray();
                    var builtins = selected.NativePrimitives.Select(x => x.Name + "/" + x.Arity).Order(StringComparer.Ordinal).ToArray();
                    var native = oracle.GetProperty("builtins").EnumerateArray().Select(x => x.GetString()!).ToArray();
                    var localCases = Decode(engine)[name];
                    var probes = new List<object>();
                    bool passed = true;
                    var process = engine.Spawn(async caller =>
                    {
                        // A minimal environment lookup fixture, not an application boot.
                        if (name == "error_logger")
                            await engine.Modules.Call(
                                caller,
                                "ets",
                                "new",
                                Term.A("ac_tab"),
                                Term.List(Term.A("named_table"), Term.A("public"))
                            );
                        foreach (var row in localCases)
                        {
                            var function = ((Atom)row[1]).Name;
                            var arguments = Cons.Items(row[2]).ToArray();
                            if (!expected.Contains(function + "/" + arguments.Length))
                                throw new InvalidDataException("Unknown contract signature in " + name);
                            Term observed;
                            try
                            {
                                var result = await engine.Modules.Call(
                                    caller,
                                    name,
                                    function,
                                    arguments
                                );
                                observed = Term.Tuple(Term.A("ok"), result);
                            }
                            catch (ErlangException error)
                            {
                                observed = Term.Tuple(Term.A(error.ExceptionClass), error.Reason);
                            }

                            bool rawEqual = TermOrder.Compare(row[3], observed, true) == 0;
                            bool unorderedItems = name == "proplists" && function is ("get_keys" or "from_map") && arguments.Length == 1;
                            bool equal = rawEqual || unorderedItems && SameItems(row[3], observed);
                            passed &= equal;
                            probes.Add(new { function, arity = arguments.Length, input = row[2].ToString(),
                                expected = row[3].ToString(), actual = observed.ToString(), rawEqual, unorderedItems, equal });
                        }

                        return Term.A("ok");
                    });
                    var exit = await process.Completion.WaitAsync(TimeSpan.FromSeconds(90));
                    if (selected.Backend.ToString() != backend || !actual.SequenceEqual(expected)
                        || original && selected.InputSha256 != hash
                        || name == "erlang" && !builtins.SequenceEqual(native)
                        || !passed || exit is not Atom { Name: "normal" } || probes.Count != cases[name].Count())
                        failures.Add(id);
                    results.Add(new { name, backend, hash, selected.InputSha256, selected.ManagedAssemblies,
                        selected.RegistryImports, fixture = name == "error_logger" ? "ac_tab" : null,
                        missing, extra, builtins, probes, exit = exit.ToString() });
                }
                catch (Exception error)
                {
                    failures.Add(id);
                    results.Add(new { name, backend, hash, error = error.GetBaseException().Message });
                }
            }
        }

        var summary = new
        {
            tag,
            commit,
            casesHash,
            setsHash,
            casesPerBackend = cases.Sum(group => group.Count()),
            modules = names.Length,
            exports = entries.Count,
            outsideLedger,
            failures
        };
        Console.WriteLine(JsonSerializer.Serialize(summary));
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new { summary, results, entries }, Format));

        return failures.Count == 0 ? 0 : 1;
    }

    private static async Task<bool> RejectUnpinnedImage(string path)
    {
        // Change only a source filename, leaving all executable instructions intact.
        byte[] image = File.ReadAllBytes(path);
        int offset = image.AsSpan().IndexOf("erlang.erl"u8);
        if (offset < 0)
            return false;
        image[offset] = (byte)'x';
        var choice = RuntimeModuleSelection.BeamWithRegistryImports("erlang", image, []);
        try
        {
            await using var runtime = await ProcessRuntime.CreateAsync(
                new RuntimeLibrarySelection([choice]),
                RuntimeNativePrimitives.InternalScalars413,
                CancellationToken.None
            );

            return false;
        }
        catch (InvalidOperationException error) when (error.InnerException is InvalidDataException reason
            && reason.Message.Contains("erlang:min/2", StringComparison.Ordinal))
        {
            return true;
        }
    }

    // OTP can enumerate the same atom keys in different orders across fresh VMs.
    // Preserve multiplicity, exact key identity and all error outcomes.
    private static bool SameItems(Term expected, Term actual)
    {
        if (expected is not TupleTerm { Items.Count: 2 } left || actual is not TupleTerm { Items.Count: 2 } right
            || left.Items[0] is not Atom { Name: "ok" } || right.Items[0] is not Atom { Name: "ok" })
            return false;

        var keys = Cons.Items(left.Items[1]).ToList();
        foreach (var key in Cons.Items(right.Items[1]))
        {
            int index = keys.FindIndex(item => TermOrder.Compare(item, key, true) == 0);
            if (index < 0)
                return false;
            keys.RemoveAt(index);
        }
        return keys.Count == 0;
    }

    private static string[] Dependencies(string name, bool original) => name switch
    {
        "error_logger" => ["application", "application_controller", "ets", "lists", "maps", "gen_server", "io_lib"],
        "erl_internal" when original => ["erl_parse", "lists"],
        "proplists" when original => ["sets", "maps"],
        "rpc" => ["erpc"],
        "logger" => ["logger_config"],
        _ => []
    };
}
