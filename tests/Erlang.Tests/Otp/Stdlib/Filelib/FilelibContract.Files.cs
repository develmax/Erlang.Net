using static Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal static partial class FilelibContract
{
    internal static Task Files(byte[]? image) => Run(
        image,
        async context =>
    {
        using var tree = new FilelibTestTree();
        tree.Prepare();
        var vm = context.Runtime;
        var root = await vm.Modules.Call(
            context,
            Filename,
            Absname,
            tree.Root
        );

        ValueTask<Term> Call(string function, params Term[] args)
            => vm.Modules.Call(
                context,
                Module,
                function,
                args
            );

        Term PathTo(string name) => Term.String(Term.Text(root) + "/" + name);

        var file = PathTo(FilelibTestTree.Plain);
        var subdir = PathTo(FilelibTestTree.Branch);
        var info = (TupleTerm)await vm.Modules.Call(
            context,
            FileApi,
            ReadInfo,
            file
        );
        var modified = ((TupleTerm)info.Items[1]).Items[ModifiedIndex];

        foreach (var name in new[] { FileApi, PrimFile, Loader })
        {
            var backend = Term.A(name);
            Require(await Call(IsDirectory, subdir, backend) is Atom { Name: True });
            Require(await Call(IsFile, subdir, backend) is Atom { Name: True });
            Require(await Call(IsRegular, subdir, backend) is Atom { Name: False });
            Require(await Call(IsRegular, file, backend) is Atom { Name: True });
            Require((await Call(FileSize, file, backend)).Equals(Term.I(FilelibTestTree.PayloadLength)));
            Require((await Call(LastModified, file, backend)).Equals(modified));
            var expected = Term.List(Term.String(FilelibTestTree.Inner), Term.String(FilelibTestTree.Alternate), Term.String(FilelibTestTree.Plain));
            Require((await Call(
                Wildcard,
                Term.String(FilelibTestTree.Search),
                root,
                backend
            )).Equals(expected));
            var alternatives = Term.List(Term.String(FilelibTestTree.Alternate), Term.String(FilelibTestTree.Plain));
            Require((await Call(
                Wildcard,
                Term.String(FilelibTestTree.Alternatives),
                root,
                backend
            )).Equals(alternatives));
        }
        Require((await Call(Wildcard, file)).Equals(Term.List(file)));
        Require((await Call(Wildcard, Term.String(FilelibTestTree.UnicodeName), root)).Equals(Term.List(Term.String(FilelibTestTree.UnicodeName))));
        Require((await Call(SafeRelative, Term.String(FilelibTestTree.Reroute), root)).Equals(Term.String(FilelibTestTree.Plain)));
        Require(await Call(SafeRelative, Term.String(FilelibTestTree.Outside), root) is Atom { Name: Unsafe });

        var listing = await vm.Modules.Call(
            context,
            FileApi,
            ListDir,
            root
        );
        Require(listing.Equals(Term.Tuple(Term.A(Ok), tree.Names)));
        foreach (string backend in new[] { FileApi, PrimFile })
        {
            Require((await vm.Modules.Call(
                context,
                backend,
                ListAll,
                root
            )).Equals(listing));
            foreach (string method in new[] { ReadLink, ReadLinkAll })
                Require((await vm.Modules.Call(
                    context,
                    backend,
                    method,
                    file
                )).Equals(Term.Tuple(Term.A(Error), Term.A(Invalid))));
        }

        var collect = new FunctionTerm(2, (_, args) => ValueTask.FromResult<Term>(new Cons(args[0], args[1])));
        var local = await Call(
            Fold,
            root,
            Term.String(FilelibTestTree.Filter),
            Term.A(False),
            collect,
            Nil.Value
        );
        Require(Cons.Items(local).Order().SequenceEqual(new[] { PathTo(FilelibTestTree.Alternate), file }));
        var recursive = await Call(
            Fold,
            root,
            Term.String(FilelibTestTree.RecursiveFilter),
            Term.A(True),
            collect,
            Nil.Value,
            Term.A(Loader)
        );
        Require(Cons.Items(recursive).Order().SequenceEqual(new[] { PathTo(FilelibTestTree.Inner), PathTo(FilelibTestTree.Alternate), file }));
        var throws = new FunctionTerm(2, (_, _) => throw new ErlangException(CallbackError));
        var unary = new FunctionTerm(1, (_, args) => ValueTask.FromResult(args[0]));
        try
        {
            await Call(
                Fold,
                root,
                Term.String(FilelibTestTree.Filter),
                Term.A(False),
                unary,
                Nil.Value
            );
            throw new InvalidDataException(Failure);
        }
        catch (ErlangException error) when (error.Reason is TupleTerm { Items: [Atom { Name: ErlangErrorReasons.BadArity }, _] })
        {
            Require(error.StackTraceTerm is Cons { Head: var call, Tail: Cons { Head: var continuation } } && call.Equals(continuation));
        }
        try
        {
            await Call(
                Fold,
                root,
                Term.String(FilelibTestTree.Filter),
                Term.A(False),
                throws,
                Nil.Value
            );
            throw new InvalidDataException(Failure);
        }
        catch (ErlangException error) when (error.Reason is Atom { Name: CallbackError })
        {
            Require(error.StackTraceTerm is Cons);
        }

        var host = LocalApplicationHost.Attach(vm) ?? throw new InvalidDataException(Failure);
        var expectedSource = Term.Tuple(Term.A(Ok), PathTo(FilelibTestTree.ErlSource));
        Require((await Call(FindSource, PathTo(FilelibTestTree.BeamPath))).Equals(expectedSource));
        Require((await Call(FindFile, Term.String(FilelibTestTree.ErlName), PathTo(FilelibTestTree.Ebin))).Equals(expectedSource));
        var replacement = Term.Tuple(Term.String(FilelibTestTree.SourceType), Term.String(FilelibTestTree.LookupType), Nil.Value);
        var rules = Term.Tuple(Term.A(SearchRules), Term.List(replacement));
        var descriptor = Term.Tuple(Term.A(Application), Term.A(Kernel), Term.List(Term.Tuple(Term.A(EnvironmentKey), Term.List(rules))));
        Require(host.Install(descriptor) is Atom { Name: Ok });
        Require((await Call(FindSource, PathTo(FilelibTestTree.LocalSource))).Equals(Term.Tuple(Term.A(Ok), file)));

        var nested = PathTo(FilelibTestTree.NewDirectory);
        Require(await Call(EnsurePath, nested) is Atom { Name: Ok });
        Require(tree.Exists(FilelibTestTree.NewDirectory));
        Require(await Call(EnsurePath, nested) is Atom { Name: Ok });
        Require((await Call(EnsurePath, file)).Equals(Term.Tuple(Term.A(Error), Term.A(Eexist))));
        var binary = new BitString(System.Text.Encoding.UTF8.GetBytes(Term.Text(PathTo(FilelibTestTree.BinaryChild))));
        Require(await Call(EnsureDir, binary) is Atom { Name: Ok });
        Require(tree.Exists(FilelibTestTree.NewParent) && !tree.Exists(FilelibTestTree.BinaryChild));
    },
        create: true
    );
}
