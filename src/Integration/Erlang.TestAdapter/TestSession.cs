using System.Diagnostics;
using static Erlang.TestAdapter.ErlangAdapter;

namespace Erlang.TestAdapter;

internal sealed class TestSession(string source, Catalog catalog, CancellationToken cancellation) : IDisposable
{
    private readonly DirectoryInfo scratch = Directory.CreateTempSubdirectory("erl-tests-");
    private readonly string directory = Path.GetDirectoryName(source)!;
    private readonly Dictionary<(string, string), Lazy<string>> oracles = [];
    private readonly Dictionary<(string, string), string> results = [];
    private bool compiled;

    public void Dispose() => scratch.Delete(true);

    internal string Execute(Entry entry)
    {
        string expected = "";
        Exception? oracleError = null;
        if (catalog.Compare)
        {
            var key = (entry.Module, entry.Function);
            if (!oracles.TryGetValue(key, out var oracle))
            {
                results[key] = Path.Combine(scratch.FullName, Path.GetRandomFileName());
                oracles.Add(key, oracle = new Lazy<string>(() => Reference(entry)));
            }
            if (entry.Backend == "Otp")
                return oracle.Value;
            try
            {
                _ = oracle.Value;
                expected = ResultFile(entry);
            }
            catch (Exception error)
            {
                oracleError = error;
            }
        }
        string output = Run("dotnet", [source, "--erlang-backend=" + entry.Backend.ToLowerInvariant(), entry.Module, entry.Function, expected]);
        if (oracleError != null)
            throw new InvalidOperationException("Local test passed but OTP failed: " + oracleError.Message);

        return catalog.Compare ? "Compared with OTP. " + output : output;
    }

    private string ResultFile(Entry entry) => results[(entry.Module, entry.Function)];

    private string Otp(string tool) => catalog.Root == "" ? tool :
        Path.Combine(catalog.Root, "bin", tool + (OperatingSystem.IsWindows() ? ".exe" : ""));

    private string Reference(Entry entry)
    {
        if (!compiled)
        {
            foreach (string path in catalog.References)
                File.Copy(path, Path.Combine(scratch.FullName, Path.GetFileName(path)), true);
            Run(Otp("erlc"), ["-I", catalog.Include, "-o", scratch.FullName, .. catalog.Sources]);
            compiled = true;
        }
        const string evaluate = """
            [Mod,Func,File] = init:get_plain_arguments(),
            M = list_to_atom(Mod), F = list_to_atom(Func), Parent = self(), Ref = make_ref(),
            Generator = lists:suffix("_test_",Func),
            Test = case Generator of
                true -> {generator, M, F};
                false -> fun() -> Parent ! {Ref, apply(M,F,[])} end
            end,
            case eunit:test(Test,[verbose]) of
                ok when Generator -> halt(0);
                ok -> receive {Ref,Value} -> ok = file:write_file(File,term_to_binary(Value)), halt(0) end;
                _ -> halt(1)
            end.
            """;
        List<string> args = ["+S", "2", "-noshell", "-boot", "no_dot_erlang", "-pa", scratch.FullName];
        if (File.Exists(Path.Combine(directory, "sys.config")))
            args.AddRange(["-config", Path.Combine(directory, "sys")]);
        args.AddRange(["-eval", evaluate, "-extra", entry.Module, entry.Function, ResultFile(entry)]);

        return Run(Otp("erl"), args);
    }

    private string Run(string command, IEnumerable<string> args)
    {
        var start = new ProcessStartInfo(command)
        {
            UseShellExecute = false,
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string arg in args)
            start.ArgumentList.Add(arg);
        foreach (string key in new[] { "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS" })
            start.Environment.Remove(key);
        start.Environment["ERL_LIBS"] = Path.Combine(directory, "lib");
        start.Environment["ERL_CRASH_DUMP"] = Path.Combine(scratch.FullName, "erl_crash.dump");
        cancellation.ThrowIfCancellationRequested();
        using var child = Process.Start(start) ?? throw new InvalidOperationException(command);
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(catalog.Timeout));
        try
        {
            child.WaitForExitAsync(timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
            if (!child.HasExited)
                child.Kill(true);
            child.WaitForExit();
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException($"Test process {command} timed out after {catalog.Timeout} seconds.");
        }
        string result = (output.GetAwaiter().GetResult() + Environment.NewLine + errors.GetAwaiter().GetResult()).Trim();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"{command} exited with {child.ExitCode}. {result}");

        return result;
    }
}
