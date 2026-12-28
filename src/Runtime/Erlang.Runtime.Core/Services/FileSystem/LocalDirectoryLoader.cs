// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1996-2026. All Rights Reserved.
// OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl, local efile path operations.
using static Erlang.LocalDirectoryLoaderNames;

namespace Erlang;

internal static class LocalDirectoryLoader
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var operation in new[] { PrimFileMetadata.ReadFile, PrimFileMetadata.ReadLink, PrimFileDirectory.List })
                target.Register(
                    CodeLibraryDependencies.Loader,
                    operation,
                    1,
                    (context, args) => Load(context, operation, args[0])
                );
        }));

    private static async ValueTask<Term> Load(ProcessContext context, string operation, Term path)
    {
        using var tail = context.EnterSourceTailCall(CodeLibraryDependencies.Loader, operation);
        var line = operation switch
        {
            PrimFileDirectory.List => Listing,
            PrimFileMetadata.ReadFile => ReadFile,
            _ => ReadLink
        };
        using var caller = Site(operation, 1, line);
        if (path is TupleTerm { Items: [Atom { Name: Archive }, _, _] })
            throw new NotSupportedException(ArchiveUnsupported);

        // name_split(undefined, Path) tests for the archive extension before
        // each slash and at the end. Do not interpret archives as local folders.
        var remaining = path;
        int progress = 0;
        while (remaining is Cons part)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            if (progress == Extension.Length && Is(part.Head, '/'))
                throw new NotSupportedException(ArchiveUnsupported);
            progress = progress < Extension.Length && Is(part.Head, Extension[progress])
                ? progress + 1 : Is(part.Head, Extension[0]) ? 1 : 0;
            remaining = part.Tail;
        }
        if (remaining is not Nil)
        {
            var reversed = new List<Term>();
            var current = path;
            while (current is Cons cell)
            {
                reversed.Add(cell.Head);
                current = cell.Tail;
            }
            reversed.Reverse();
            using var client = Site(Client, 2, ClientName);
            using var split = Site(Split, 2, SplitName);
            using var archive = Site(ArchiveSplit, 3, CheckArchive);
            throw context.CaptureSourceFailure(
                new ErlangException(ErlangErrorReasons.FunctionClause),
                [remaining, Term.String(new string(Extension.Reverse().ToArray())), Cons.From(reversed)]
            );
        }
        if (progress == Extension.Length)
            throw new NotSupportedException(ArchiveUnsupported);

        var result = await context.Runtime.Modules.Call(
            context,
            PrimFileEncodingNames.ModuleName,
            operation,
            path
        );

        return result is TupleTerm { Items: [Atom { Name: CommonAtomNames.Error }, _] }
            ? Term.A(CommonAtomNames.Error) : result;

        IDisposable Site(string function, int arity, int sourceLine)
            => context.EnterGeneratedFunction(
                CodeLibraryDependencies.Loader,
                function,
                arity,
                Term.List(
                    Term.Tuple(Term.A(ErlangSourceLocationNames.File), Term.String(Source)),
                    Term.Tuple(Term.A(ErlangSourceLocationNames.Line), Term.I(sourceLine))
                ),
                new object()
            );
    }

    private static bool Is(Term value, char character) => value is Integer number && number.Value == character;
}
