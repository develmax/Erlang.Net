using System.Security.Cryptography;
using R = Erlang.Tests.RandContractNames;

namespace Erlang.Tests;

internal static class IoFormatScanChecks
{
    private const string Fixture = ".io_format_scan.etf";
    private const string Digest = "1825508727252A58A0AB68A0588E1FAEB47C35EE2E1732262C978F8AFD8B6D60";
    private const string ManagedCase = "otp/io-format-scan-managed";
    private const string LinkedCase = "otp/io-lib-format-linked-scanner";
    private const string Failure = "OTP format scanning mismatch";
    private const string Returned = "returned";
    private const string Format = "format";
    private const string Scan = "scan";
    private const string Unscan = "unscan";
    private const string ScanFormat = "scan_format";
    private const string UnscanFormat = "unscan_format";
    private const string IoImage = "Erlang.Tests.LocalFiles.io.beam";
    private const string ImageRoot = "Erlang.Tests.Rand.";
    private const string Extension = ".beam";
    private const int Count = 210;
    private const int RawCount = 105;

    internal static void Register(Action<string, Func<Task>> test)
    {
        test(ManagedCase, () => Replay(Read(Fixture), null));
        test(LinkedCase, () => Replay(Read(Fixture), name => Read(name == R.Io ? IoImage : ImageRoot + name + Extension)));
    }

    private static byte[] Read(string suffix)
    {
        var assembly = typeof(IoFormatScanChecks).Assembly;
        var key = assembly.GetManifestResourceNames().Single(item => item.EndsWith(suffix, StringComparison.Ordinal));
        using var source = assembly.GetManifestResourceStream(key)!;
        using var result = new MemoryStream();
        source.CopyTo(result);

        return result.ToArray();
    }

    private static void Require(bool condition, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!condition) throw new InvalidDataException($"{Failure} {line}");
    }

    private static IEnumerable<RuntimeModuleSelection> Selection(Func<string, byte[]>? image)
    {
        yield return RuntimeModuleSelection.Managed(R.Runtime);
        yield return RuntimeModuleSelection.Managed(R.Lists);
        if (image == null)
        {
            yield return RuntimeModuleSelection.ManagedIoLibScan();
            yield return RuntimeModuleSelection.ManagedIoLibFormatScan();
            yield break;
        }
        foreach (var item in RandContract.IoSupport(image)) yield return item;
    }

    private static void Refuse(Func<object> invalid)
    {
        try
        {
            _ = invalid();
        }
        catch (ArgumentException)
        {
            return;
        }

        throw new InvalidDataException(Failure);
    }

    internal static async Task<byte[]> Replay(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var selection = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions { ManagedOnly = image == null };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        if (image == null)
        {
            vm.AssertManagedOnly();
            Require(vm.LibrarySelection.Modules.All(item => item.Backend == RuntimeModuleBackend.Managed
                && item.RegistryImports.Count == 0 && item.InputSha256 == null));
            Refuse(() => RuntimeModuleSelection.Managed(R.Library));
            Refuse(() => RuntimeModuleSelection.Managed(R.Formatter));
            Refuse(() => new RuntimeLibrarySelection(Selection(null).Where(item => item.Module != R.Formatter)));
            foreach (var module in new[] { R.Library, R.Formatter })
            {
                var registered = vm.LibrarySelection.Modules.Single(item => item.Module == module);
                var exports = registered.Exports.Where(item => item.Name != R.Metadata).Select(item => (item.Name, item.Arity)).ToHashSet();
                Require(exports.SetEquals(module == R.Library ? [(ScanFormat, 2), (UnscanFormat, 1)] : [(Scan, 2), (Unscan, 1)]));
                Require(!vm.Modules.HasExport(module, Format, 2));
            }
        }
        else
        {
            foreach (var module in new[] { R.Library, R.Formatter, R.Io })
                Require(vm.LibrarySelection.Modules.Single(item => item.Module == module) is
                { Backend: RuntimeModuleBackend.Beam, InputSha256: var hash } && hash == R.Images[module]);
        }

        var all = Cons.Items(ExternalTermFormat.Decode(fixture)).Cast<TupleTerm>().ToArray();
        Require(all.Length == Count);
        // The raw scanner and unscanner are independent of the code server.
        // The original io_lib wrapper calls code:ensure_modules_loaded/1 on
        // errors. Keep that boundary explicit in the linked selector.
        var rows = image == null ? all : all.Where(row =>
            ((TupleTerm)row.Items[0]).Items[0].Equals(Term.A(R.Formatter))).ToArray();
        Require(rows.Length == (image == null ? Count : RawCount));
        var output = new List<Term>();
        var errors = new List<string>();
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            foreach (var row in rows)
            {
                var call = ((TupleTerm)row.Items[0]).Items;
                var module = ((Atom)call[0]).Name;
                var method = ((Atom)call[1]).Name;
                Term result;
                try
                {
                    var value = await vm.Modules.Call(
                        caller,
                        module,
                        method,
                        Cons.Items(call[2]).ToArray()
                    );
                    result = Term.Tuple(Term.A(Returned), value);
                }
                catch (ErlangException error) when (error.StackTraceTerm is Cons)
                {
                    result = Term.Tuple(Term.A(error.ExceptionClass), error.Reason, ((Cons)error.StackTraceTerm).Head);
                }
                output.Add(Term.Tuple(row.Items[0], result));
                if (!result.Equals(row.Items[1])) errors.Add($"{output.Count} {row.Items[0]} expected {row.Items[1]}, got {result}");
            }
        }
        );
        if (image == null) vm.AssertManagedOnly();
        if (errors.Count > 0)
            throw new InvalidDataException($"{Failure} {errors.Count}/{output.Count}{System.Environment.NewLine}"
                + string.Join(System.Environment.NewLine, errors));
        byte[] actual = ExternalTermFormat.Encode(Cons.From(output));
        var expected = image == null ? fixture : ExternalTermFormat.Encode(Cons.From(rows));
        Require(output.Count == rows.Length && actual.AsSpan().SequenceEqual(expected));

        return actual;
    }
}
