using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class GlobalCaptureChecks
{
    internal const string Name = "otp/re-global-binary-subcaptures";
    private const string Fixture = "re_global_capture.etf";
    private const string Hash = "98A6DCDF175FC4AAE7336D4EA2AD11538040CCC740B9598415FB5CAADF7823FD";
    private const string ExceptionTag = "exception";
    private const string Failure = "OTP global regular expression capture mismatch";
    private const string Module = "re";
    private const string Unicode = "unicode";
    private const string Utility = "unicode_util";
    private const string Runtime = "erlang";
    private const string Lists = "lists";
    private const string Compile = "compile";
    private const string RunRegex = "run";
    private const string Compiled = "compiled";
    private const string Normal = "normal";
    private const string Syntax = "The requested PCRE syntax is outside";
    private const string Option = "Managed re for filename matching supports only";
    private const string Global = "global";
    private const string Capture = "capture";
    private const string AllButFirst = "all_but_first";
    private const string Binary = "binary";
    private const string Newline = "newline";
    private const string Crlf = "crlf";
    private const int DeadlineSeconds = 15;
    private const int Cases = 159;
    private const int Exceptions = 6;

    internal static Task Run()
    {
        var assembly = typeof(GlobalCaptureChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(Fixture, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return Replay(output.ToArray());
    }

    internal static async Task<byte[]> Replay(byte[] fixture)
    {
        if (Convert.ToHexString(SHA256.HashData(fixture)) != Hash) throw new InvalidDataException(Failure);
        var selection = new RuntimeLibrarySelection([
            RuntimeModuleSelection.Managed(Runtime),
            RuntimeModuleSelection.Managed(Lists),
            RuntimeModuleSelection.Managed(Utility),
            RuntimeModuleSelection.Managed(Unicode,[Lists,Utility]),
            RuntimeModuleSelection.Managed(Module,[Runtime,Unicode])
        ]);
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = true };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        vm.AssertManagedOnly();
        var rows = new List<Term>();
        var failures = new List<string>();
        int exceptions = 0;
        Exception? failure = null;
        var actor = vm.Spawn(async caller =>
        {
            async Task Check()
            {
                foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
                {
                    var op = ((TupleTerm)row.Items[0]).Items;
                    Term actual;
                    try
                    {
                        var pattern = op[2];
                        if (op[0] is Atom { Name: Compiled })
                        {
                            var compiled = await vm.Modules.Call(
                                caller,
                                Module,
                                Compile,
                                op[2],
                                op[3]
                            );
                            pattern = ((TupleTerm)compiled).Items[1];
                        }
                        actual = await vm.Modules.Call(
                            caller,
                            Module,
                            RunRegex,
                            op[1],
                            pattern,
                            op[4]
                        );
                    }
                    catch (ErlangException error)
                    {
                        actual = Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
                        exceptions++;
                    }
                    if (!actual.Equals(row.Items[1]))
                        failures.Add($"{rows.Count + 1} {row.Items[0]} expected {row.Items[1]}, got {actual}");
                    rows.Add(Term.Tuple(row.Items[0], actual));
                }

                var global = Term.A(Global);
                var captures = Term.Tuple(Term.A(Capture), Term.A(AllButFirst), Term.A(Binary));
                var crlf = Term.Tuple(Term.A(Newline), Term.A(Crlf));
                foreach (var (expression, opts, expected) in new[]
                {
                    ("(.)", Term.List(crlf,global,captures), Syntax),
                    ("($)", Term.List(crlf,global,captures), Syntax),
                    ("(?=x)", Term.List(global,captures), Syntax),
                    ("(x)", Term.List(global), Option),
                    ("(x)", Term.List(captures), Option)
                })
                {
                    try
                    {
                        _ = await vm.Modules.Call(
                            caller,
                            Module,
                            RunRegex,
                            Term.String("x"),
                            Term.String(expression),
                            opts
                        );
                    }
                    catch (NotSupportedException error) when (error.Message.StartsWith(expected, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    throw new InvalidDataException(Failure);
                }
            }
            try
            {
                await Check();
            }
            catch (Exception error)
            {
                failure = error;
            }

            return Nil.Value;
        });
        var reason = await actor.Completion.WaitAsync(TimeSpan.FromSeconds(DeadlineSeconds));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        if (failures.Count != 0)
            throw new InvalidDataException($"{Failure} {failures.Count} of {rows.Count}{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        if (reason is not Atom { Name: Normal } || rows.Count != Cases || exceptions != Exceptions || !fixture.AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException(Failure);
        vm.AssertManagedOnly();

        return bytes;
    }
}
