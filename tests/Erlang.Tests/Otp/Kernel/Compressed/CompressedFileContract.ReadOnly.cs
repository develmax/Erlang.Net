using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract
{
    private const string Denied = "eacces";
    private const string MissingCodec = "The zstd file modes require a separate zstd codec";

    internal static async Task ReadOnly()
    {
        using var tree = new CompressedFileContract();
        var options = new RuntimeLibraryStartupOptions
        {
            ManagedOnly = true,
            StartDirectoryServer = true,
            StartLocalFileServer = true
        };
        await using var vm = await ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection(Selection(null)), options, default);
        await OsContract.Exercise(
            vm,
            async caller =>
        {
            var blocked = Term.Tuple(Term.A(Error), Term.A(Denied));
            var compressed = Term.List(Term.A(Binary), Term.A(Write), Term.A(Format));
            var raw = new Cons(Term.A(RawKind), compressed);
            foreach (var modes in new Term[] { compressed, raw, new Cons(Term.A(Delayed), raw) })
            {
                var result = await vm.Modules.Call(
                    caller,
                    FileApi,
                    Open,
                    tree.Filename,
                    modes
                );
                Require(result.Equals(blocked));
            }
            var format = Term.Tuple(Term.A(Zstd), new MapTerm(new Dictionary<Term, Term>()));
            try
            {
                _ = await vm.Modules.Call(
                    caller,
                    FileApi,
                    Open,
                    tree.Filename,
                    Term.List(Term.A(RawKind), Term.A(Read), format)
                );
            }
            catch (NotSupportedException error) when (error.Message == MissingCodec)
            {
                return;
            }
            throw new InvalidDataException(Failure);
        }
        );
        Require(!System.IO.File.Exists(tree.PathName));
        vm.AssertManagedOnly();
    }
}
