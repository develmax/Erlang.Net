// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/{disk_log,disk_log_server,wrap_log_reader}.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using D = Erlang.DiskLogStorageNames;
using F = Erlang.LocalFileNames;
using H = Erlang.DiskLogLayout;
using K = Erlang.FileProtocol;
using N = Erlang.DiskLogReadNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class DiskLogRead(ProcessContext context)
{
    internal static void Register(ModuleRegistry registry, RuntimeManagedLibraryStage456 stage)
    {
        var (module, source, exports) = stage switch
        {
            RuntimeManagedLibraryStage456.DiskLogLookup => (N.Server, N.ServerSource, N.Lookup),
            RuntimeManagedLibraryStage456.DiskLogReader => (N.Log, N.LogSource, N.Read),
            RuntimeManagedLibraryStage456.WrapLogReader => (N.Reader, N.WrapSource, N.Wrap),
            _ => throw new ArgumentOutOfRangeException(nameof(stage))
        };
        registry.InstallPreloaded(preloaded => preloaded.InstallSourceWrappers(target =>
        {
            foreach (var (function, arity, line) in exports)
                target.RegisterReviewedManagedLibrary789(
                    module,
                    function,
                    arity,
                    (caller, args) => new DiskLogRead(caller).Invoke(
                        module,
                        source,
                        function,
                        line,
                        args
                    )
                );
        }));
    }

    private async ValueTask<Term> Invoke(
        string module,
        string source,
        string function,
        int line,
        IReadOnlyList<Term> args
    )
    {
        using var tail = context.EnterSourceTailCall(module, function);

        ErlangException Clause() => FileSource.Error(
            context,
            function,
            args,
            A(ErlangErrorReasons.FunctionClause),
            line,
            module: module,
            source: source
        );
        if (module == N.Server) return await Lookup(args[0]);
        if (module == N.Reader) return await Wrap(function, args, Clause);

        switch (function)
        {
            case N.Info:
                return await Request(args[0], A(N.Info));
            case N.Decode:
                return await Decode(args[0], args[1]);
            case N.ChunkInfo:
                if (args[0] is not TupleTerm { Items: [Atom { Name: D.Continuation }, var pid, _, _] })
                    return Failure(N.NoContinuation, args[0]);

                return Term.List(T(A(N.Node), await Runtime(N.Node, pid)));
            case N.ChunkStep:
                if (args[2] is not Integer) throw Clause();

                return await Read(
                    args[0],
                    args[1],
                    args[2],
                    true
                );
            default:
                var count = Limit(args.Count == 2 ? A(K.Infinity) : args[2], Clause);
                var reply = await Read(
                    args[0],
                    args[1],
                    count,
                    false
                );

                return function == N.BinaryChunk ? await Binaries(reply) : await Decode(reply, args[0]);
        }
    }

    private ValueTask<Term> Call(string module, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            module,
            function,
            args
        );

    private ValueTask<Term> File(string function, params Term[] args) => Call(FileModule.Name, function, args);

    private ValueTask<Term> Runtime(string function, params Term[] args) => Call(K.Erlang, function, args);

    private static TupleTerm T(params Term[] terms) => Term.Tuple(terms);

    private static Term Error(Term reason) => T(A(K.Error), reason);

    private static Term Failure(string reason, Term name) => Error(T(A(reason), name));

    private static ErlangException Choice(Term term) => new(T(A(ErlangErrorReasons.CaseClause), term));

    private static BigInteger Value(Term term) => term is Integer n
        ? n.Value
        : throw new ErlangException(ErlangErrorReasons.BadArithmetic);

    private static Integer Limit(Term count, Func<ErlangException> clause) => count switch
    {
        Atom { Name: K.Infinity } => I(H.ChunkBytes),
        Integer value when value.Value.Sign > 0 => value,
        _ => throw clause()
    };

    private ValueTask<Term> Extension(Term file, Term number)
        => Call(ListModuleNames.Module, D.Concat, Term.List(file, Term.String(D.Dot), number));

    private static bool Continuation(Term value)
        => value is TupleTerm { Items: [Atom { Name: D.Continuation }, _, _, _] };
}
