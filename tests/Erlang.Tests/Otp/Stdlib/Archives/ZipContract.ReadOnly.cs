using System.Security.Cryptography;
using static Erlang.Tests.ZipContractNames;
using L = Erlang.Tests.ZipLifecycleNames;

namespace Erlang.Tests;

internal sealed partial class ZipContract
{
    private const string WriteMode = "write";

    internal static async Task CheckReadOnly(byte[] source, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(source)) == Digest);
        var archive = ((TupleTerm)ExternalTermFormat.Decode(source)).Items;
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(new RuntimeLibrarySelection(Selection(image)), options, default);
        var dir = System.IO.Directory.CreateTempSubdirectory(Root);
        try
        {
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var contract = new ZipContract(caller, (BitString)archive[1], archive[2]);
                var path = LocalName(dir.FullName, ArchiveFile);
                var target = LocalName(dir.FullName, First);
                var folder = Term.Tuple(Term.A(L.Cwd), Term.String(Canonical(dir.FullName)));
                var raw = Term.A(Raw);
                var write = Term.A(WriteMode);
                var binary = Term.A(Binary);
                foreach (bool cooked in new[] { false, true })
                {
                    Term mode = cooked ? Term.List(Term.A(Cooked)) : Nil.Value;
                    var create = await contract.Call(
                        Create,
                        path,
                        archive[2],
                        mode
                    );
                    if (!create.Equals(Term.Tuple(Term.A(Error), Term.A(L.Denied))))
                        throw new InvalidDataException($"{L.Failure} {Create} {cooked} {create}");
                    var extract = await contract.Call(Extract, archive[1], new Cons(folder, mode));
                    var save = cooked ? Term.List(write, binary) : Term.List(write, raw, binary);
                    if (!extract.Equals(OpenDenied(target, save)))
                        throw new InvalidDataException($"{L.Failure} {Extract} {cooked} {extract}");
                    Require(!dir.EnumerateFileSystemInfos().Any());
                }
            }
            );
            if (image == null) vm.AssertManagedOnly();
        }
        finally
        {
            dir.Delete(true);
        }
    }

    private static Term OpenDenied(Term path, Term options)
    {
        var command = Term.Tuple(Term.A(FileApi), Term.A(L.Open), Term.List(path, options));

        return Term.Tuple(Term.A(Error), Term.Tuple(path, Term.Tuple(command, Term.A(L.Denied))));
    }
}
