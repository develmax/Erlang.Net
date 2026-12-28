using System.Security.Cryptography;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal sealed partial class LocalFileContract
{
    internal const string TimeFile = "directory_times.etf";
    internal const string TimeDigest = "98C03F159176349EFAD62F61F5B73F87E07ACE80E307BCAF45891F84A3D1F0BF";
    private const string SetTime = "write_file_info";
    private const string GetTime = "read_file_info";
    private const string MissingDirectory = "not-there";
    private const string DeniedTime = "eacces";
    private const string TimeError = "error";
    private const int TimeCases = 8;
    private const int ModificationIndex = 5;

    internal static async Task<byte[]> DirectoryTimes(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == TimeDigest);
        using var tree = new LocalFileContract();
        var rootPath = tree.root.FullName;
        var missing = Term.String(Path.Combine(rootPath, MissingDirectory));
        var output = new List<Term>();
        var scenarios = Cons.Items(ExternalTermFormat.Decode(fixture)).Cast<TupleTerm>().ToArray();
        Require(scenarios.Length == TimeCases);
        foreach (bool writes in new[] { false, true })
        {
            await Run(
                image,
                writes,
                async caller =>
            {
                ValueTask<Term> Call(string function, params Term[] args)
                    => caller.Runtime.Modules.Call(
                        caller,
                        FileApi,
                        function,
                        args
                    );
                foreach (var row in scenarios)
                {
                    var relative = row.Items[0];
                    var options = row.Items[1];
                    var record = row.Items[2];
                    var path = Term.String(Path.Combine(rootPath, Term.Text(relative)));
                    var before = await Call(GetTime, path, options);
                    var result = await Call(
                        SetTime,
                        path,
                        record,
                        options
                    );
                    var after = await Call(GetTime, path, options);
                    if (!writes)
                    {
                        Require(result.Equals(Term.Tuple(Term.A(TimeError), Term.A(DeniedTime))));
                        Require(before.Equals(after));
                        continue;
                    }
                    Require(result is Atom { Name: Ok });
                    Require(after is TupleTerm { Items: [Atom { Name: Ok }, TupleTerm] });
                    var read = ((TupleTerm)((TupleTerm)after).Items[1]).Items;
                    var actual = Term.Tuple(
                        result,
                        read[2],
                        read[ModificationIndex],
                        await Call(
                            SetTime,
                            missing,
                            record,
                            options
                        )
                    );
                    Require(actual.Equals(row.Items[3]));
                    output.Add(Term.Tuple(
                        relative,
                        options,
                        record,
                        actual
                    ));
                }
            }
            );
        }
        var bytes = ExternalTermFormat.Encode(Cons.From(output));
        Require(bytes.AsSpan().SequenceEqual(fixture));

        return bytes;
    }
}
