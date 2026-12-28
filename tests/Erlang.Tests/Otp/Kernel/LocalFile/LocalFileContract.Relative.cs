using System.Security.Cryptography;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    internal const string RelativeFile = "local_file_relative.etf";
    internal const string RelativeDigest = "F4FD8C93B1AF8F61C76AD65147603D699F6EA6864482ED2E42F68767F82289CA";
    private const int RelativeCases = 68;
    private const string Alive = "is_process_alive";
    private const string RelativeName = "relative.bin";

    internal static async Task<byte[]> Relative(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == RelativeDigest);
        var rows = new List<Term>();
        using var tree = new LocalFileContract();
        string path = Path.Combine(tree.root.FullName, RelativeName);
        File.WriteAllBytes(path, "abcde"u8.ToArray());
        await Run(
            image,
            false,
            async caller =>
        {
            ValueTask<Term> Call(string name, params Term[] args)
                => caller.Runtime.Modules.Call(
                    caller,
                    FileApi,
                    name,
                    args
                );
            foreach (TupleTerm row in Cons.Items(ExternalTermFormat.Decode(fixture)))
            {
                var modes = row.Items[0];
                var mark = row.Items[1];
                var opened = await Call(Open, Term.String(path), modes);
                if (opened is not TupleTerm { Items: [Atom { Name: Ok }, var device] })
                    throw new InvalidDataException(Failure);
                Require(await Call(Read, device, Term.I(2)) is TupleTerm { Items: [Atom { Name: Ok }, _] });
                Term result;
                try
                {
                    result = await Call(Position, device, mark);
                }
                catch (ErlangException error)
                {
                    result = Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
                }
                var state = device is Pid ? await caller.Runtime.Modules.Call(
                    caller,
                    Runtime,
                    Alive,
                    device
                )
                    : Term.A(RawKind);
                var next = await Call(Position, device, Term.A(Current));
                rows.Add(Term.Tuple(
                    modes,
                    mark,
                    result,
                    state,
                    next,
                    await Call(Close, device)
                ));
            }
        }
        );
        var bytes = ExternalTermFormat.Encode(Cons.From(rows));
        if (!bytes.AsSpan().SequenceEqual(fixture))
        {
            var expected = Cons.Items(ExternalTermFormat.Decode(fixture));
            var differences = rows.Zip(expected).Where(pair => !pair.First.Equals(pair.Second))
                .Select(pair => $"{pair.Second} => {pair.First}");
            throw new InvalidDataException($"{Failure} {string.Join(Environment.NewLine, differences)}");
        }
        Require(rows.Count == RelativeCases);

        return bytes;
    }
}
