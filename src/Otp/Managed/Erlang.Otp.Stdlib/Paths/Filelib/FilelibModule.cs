// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule(ProcessContext context)
{
    private static readonly (string Function, int Arity)[] Exports =
    [
        (Wildcard, 1), (Wildcard, 2), (Wildcard, 3), (CompileWildcard, 1),
        (IsDir, 1), (IsDir, 2), (IsFile, 1), (IsFile, 2), (IsRegular, 1), (IsRegular, 2),
        (LastModified, 1), (LastModified, 2), (FileSize, 1), (FileSize, 2),
        (EnsureDir, 1), (EnsurePath, 1), (FoldFiles, 5), (FoldFiles, 6),
        (FindFile, 2), (FindFile, 3), (FindSource, 1), (FindSource, 2), (FindSource, 3),
        (SafeRelativePath, 2)
    ];

    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity) in Exports)
            {
                target.Register(
                    FilelibLibraryNames.Module,
                    function,
                    arity,
                    (caller, arguments) => new FilelibModule(caller).Invoke(function, arguments)
                );
            }
        }));

    private async ValueTask<Term> Invoke(string function, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(FilelibLibraryNames.Module, function);

        return function switch
        {
            Wildcard or CompileWildcard => await Expand(function, args),
            EnsureDir or EnsurePath => await Ensure(function, args[0]),
            FoldFiles => await Fold(args),
            FindFile or FindSource => await Find(function, args),
            SafeRelativePath => await SafePath(args[0], args[1]),
            _ => await Metadata(function, args)
        };
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> Name(string function, params Term[] args)
        => Call(FilenameLibraryNames.Module, function, args);

    private async ValueTask<Term> Eval(string module, string function, Term path)
    {
        if (module != CodeLibraryDependencies.Loader)
            return await Call(module, function, path);
        var frame = function switch
        {
            ReadInfo => F.LoaderFile,
            ReadLinkInfo => F.LoaderLink,
            _ => F.LoaderList
        };
        using var site = frame.Enter(context);
        var result = await Call(module, function, path);

        return result is Atom { Name: N.Error } ? Error(module) : result;
    }

    private static Atom A(string name) => Term.A(name);

    private static Term Ok(Term value) => Term.Tuple(A(N.Ok), value);

    private static Term Error(string reason) => Term.Tuple(A(N.Error), A(reason));

    private static bool IsList(Term value) => value is Nil or Cons;

    private static bool Is(Term value, char character) => value is Integer i && i.Value == character;

    private static bool Yes(Term result) => result is Atom { Name: CommonAtomNames.True };

    private static bool Success(Term value) => value is TupleTerm { Items: [Atom { Name: N.Ok }, _] };

    private static Term Append(Term left, Term right) => Cons.From(Cons.Items(left), right);

    private string Backend(IReadOnlyList<Term> args, int plainArity, CollectionFrame clause)
        => args.Count == plainArity ? FileNameEncodingNames.Module
            : args[plainArity] is Atom module ? module.Name
            : throw clause.Clause(context, args);
}
