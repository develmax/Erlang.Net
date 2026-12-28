using System.Globalization;
using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    internal sealed record ColdReceipt(
        byte[] Bytes,
        int Matched,
        string OtpOrder,
        string VmOrder
    );

    internal static async Task<ColdReceipt> Cold(byte[] input, byte[] map, Func<string, byte[]>? image)
    {
        var comparison = new MapComparison(map);
        var bytes = await Run(
            input,
            image,
            null,
            comparison,
            null
        );

        return new ColdReceipt(
            bytes,
            Count - comparison.Differences,
            comparison.OtpOrder,
            comparison.VmOrder
        );
    }

    internal static Task<byte[]> AfterMap(
        byte[] input,
        byte[] map,
        Func<string, byte[]>? image,
        TarContractPart? part = null
    ) => Run(
        input,
        image,
        part,
        null,
        map
    );

    // A flat map with atom keys follows the physical atom order of the VM.
    // Keep the entire original response, including any observed discrepancy.
    private sealed class MapComparison(byte[] fixture)
    {
        private Term? observedRow;
        private Term? referenceRow;

        internal int Differences { get; private set; }

        internal string OtpOrder { get; private set; } = string.Empty;

        internal string VmOrder { get; private set; } = string.Empty;

        internal async ValueTask<bool> Check(
            ProcessContext caller,
            Term request,
            Term expected,
            Term actual
        )
        {
            if (request is not TupleTerm
                { Items: [Atom { Name: MapOperator }, Cons { Head: MapTerm map, Tail: Nil }] })
                return false;
            Require(observedRow == null);
            if (DecodeMapPacket(caller.Runtime, fixture) is not Cons
                { Head: TupleTerm { Items: [var command, var order, var response] }, Tail: Nil })
                throw new InvalidDataException(Failure);
            Require(command.Equals(request) && expected.Equals(response));
            var physical = await caller.Runtime.Modules.Call(
                caller,
                Maps,
                MapKeys,
                map
            );
            var otp = Cons.Items(order).Cast<Atom>().ToArray();
            var local = Cons.Items(physical).Cast<Atom>().ToArray();
            Require(local.Length == map.Entries.Count && local.ToHashSet().SetEquals(otp));
            Require(local.All(key => AtomNameRegistry.Exists(key.Name)));
            Require(local.SequenceEqual(local.OrderBy(key => AtomNameRegistry.IndexOf(key.Name))));
            Require(expected.Equals(Display(map, otp)) && actual.Equals(Display(map, local)));
            OtpOrder = string.Join(',', otp.Select(key => key.Name));
            VmOrder = string.Join(',', local.Select(key => key.Name));
            Require((OtpOrder == VmOrder) == actual.Equals(expected));
            Differences = actual.Equals(expected) ? 0 : 1;
            referenceRow = Term.Tuple(command, response);
            observedRow = Term.Tuple(request, actual);

            return true;
        }

        private static Term Display(MapTerm map, Atom[] keys)
        {
            static string Pair(MapTerm map, Atom key)
            {
                Require(key.Name.Length == 1 && char.IsAsciiLetterLower(key.Name[0]));
                if (map.Get(key) is not Integer value) throw new InvalidDataException(Failure);

                return key.Name + " => " + value.Value.ToString(CultureInfo.InvariantCulture);
            }

            var fields = keys.Select(key => Pair(map, key));

            return Term.Tuple(Term.A(Returned), Term.String("#{" + string.Join(',', fields) + "}"));
        }

        internal async Task Verify(ProcessRuntime vm, byte[] actual, byte[] reference)
        {
            if (observedRow == null || referenceRow == null) throw new InvalidDataException(Failure);
            Require(actual.Length == reference.Length);
            if (Differences == 0)
            {
                Require(actual.AsSpan().SequenceEqual(reference));

                return;
            }

            // Compare every byte outside the one verified command and result.
            // Check the original and guest row independently at the same offset.
            var row = await Encode(vm, observedRow);
            int length = row.Length - 1;
            int offset = actual.AsSpan().IndexOf(row.AsSpan(1));
            Require(offset > 0 && actual.AsSpan().LastIndexOf(row.AsSpan(1)) == offset);
            int end = offset + length;
            Require(actual.AsSpan(0, offset).SequenceEqual(reference.AsSpan(0, offset)));
            Require(actual.AsSpan(end).SequenceEqual(reference.AsSpan(end)));
            Require(!actual.AsSpan(offset, length).SequenceEqual(reference.AsSpan(offset, length)));
            byte[] oracle = [reference[0], .. reference.AsSpan(offset, length)];
            using var scope = vm.EnterAtomScope();
            Require(ExternalTermFormat.Decode(oracle).Equals(referenceRow));
            Require(ExternalTermFormat.Decode(row).Equals(observedRow));
        }
    }
}
