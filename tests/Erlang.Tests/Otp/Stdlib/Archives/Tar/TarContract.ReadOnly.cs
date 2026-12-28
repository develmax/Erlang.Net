using System.Security.Cryptography;
using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed partial class TarContract
{
    internal static async Task ReadOnly(byte[] fixture, Func<string, byte[]>? image)
    {
        Require(Convert.ToHexString(SHA256.HashData(fixture)) == Digest);
        var selection = new RuntimeLibrarySelection(Selection(image));
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = image == null,
            StartLocalFileServer = true,
            StartDirectoryServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(selection, options, default);
        TupleTerm input;
        using (vm.EnterAtomScope()) input = (TupleTerm)ExternalTermFormat.Decode(fixture);
        Validate(vm, image != null, input.Items[0]);
        var root = Directory.CreateTempSubdirectory(Root);
        try
        {
            await OsContract.Exercise(
                vm,
                async caller =>
            {
                var values = (TupleTerm)input.Items[1];
                var contract = new TarContract(caller, values, root.FullName);
                var archive = PathName(root.FullName, NoWrite);
                var output = Tag(Cwd, PathName(root.FullName));
                var expected = Tag(Error, Term.Tuple(archive, Term.A(NoAccess)));
                foreach (Term mode in new Term[] { Nil.Value, Flags(Cooked), Flags(Compressed) })
                {
                    var created = await contract.Call(
                        Create,
                        archive,
                        values.Items[2],
                        mode
                    );
                    Require(created.Equals(expected));
                    var read = await contract.Call(Extract, Tag(Binary, values.Items[0]), new Cons(output, mode));
                    Require(read.Equals(FailureValue(NoAccess)));
                    Require(!root.EnumerateFileSystemInfos().Any());
                }
            }
            );
            if (image == null) vm.AssertManagedOnly();
        }
        finally
        {
            root.Delete(true);
        }
    }
}
