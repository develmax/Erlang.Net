using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    internal const string MapFixture = ".tar_map_contract.etf";
    internal const string MapDigest = "9429B6DC45E13A84232EFE2C59AE07BB3033B7B081E589EDD9D602BC425FF7E7";
    private const string MapKeys = "keys";
    private const string MapOperator = "format_error";

    // The wire packet is an independent input. It records the actual map keys
    // and display bytes from OTP. No atom names or ordering policy are supplied
    // to the target. The VM decodes the whole request before making any calls.
    internal static async Task<byte[]> StandaloneMap(byte[] fixture, Func<string, byte[]>? image)
    {
        var selection = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        if (image == null) vm.AssertManagedOnly();
        var bytes = await MapCommand(vm, fixture);
        if (image == null) vm.AssertManagedOnly();

        return bytes;
    }

    private static Term DecodeMapPacket(ProcessRuntime vm, byte[] fixture)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == MapDigest);
        using var scope = vm.EnterAtomScope();

        return ExternalTermFormat.Decode(fixture);
    }

    private static async Task<byte[]> MapCommand(ProcessRuntime vm, byte[] fixture)
    {
        var input = DecodeMapPacket(vm, fixture);
        var output = new List<Term>();
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            foreach (TupleTerm row in Cons.Items(input))
            {
                if (row.Items[0] is not TupleTerm { Items: [Atom { Name: MapOperator } operation, Cons { Head: MapTerm map, Tail: Nil }] } request)
                    throw new InvalidDataException(Failure);
                var keys = await vm.Modules.Call(
                    caller,
                    Maps,
                    MapKeys,
                    map
                );
                var value = await Observe(() => vm.Modules.Call(
                    caller,
                    Module,
                    operation.Name,
                    map
                ));
                Require(keys.Equals(row.Items[1]) && value.Equals(row.Items[2]));
                output.Add(Term.Tuple(request, keys, value));
            }
        }
        );
        var bytes = await Encode(vm, Cons.From(output));
        Require(output.Count == 1 && bytes.AsSpan().SequenceEqual(fixture));

        return bytes;
    }
}
