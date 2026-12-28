// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;
using N = Erlang.FilenameNames;
using F = Erlang.FilelibFrames;

namespace Erlang;

internal sealed partial class FilelibModule
{
    private async ValueTask<Term> Fold(IReadOnlyList<Term> args)
    {
        var backend = Backend(args, 5, F.FoldClause);
        Term compiled;
        using (F.CompileFilter.Enter(context))
            compiled = await Call(
                ReNames.Module,
                ReFacetNames.Compile,
                args[1],
                Term.List(A(ReAtomNames.Unicode))
            );
        if (compiled is not TupleTerm { Items: [Atom { Name: N.Ok }, var pattern] })
            throw F.CompileFilter.Error(context, Term.Tuple(A(ErlangErrorReasons.BadMatch), compiled));

        var pending = new Stack<(Term Directory, Term Files)>();
        var accumulator = args[4];
        var options = Term.List(Term.Tuple(A(ReOptionNames.Capture), A(ReCaptureNames.None)));
        pending.Push((args[0], await Files(args[0])));
        while (pending.TryPop(out var visit))
        {
            var (directory, remaining) = visit;
            using var previous = pending.Count == 0 ? null : F.FoldStep.Enter(context);
            while (remaining is Cons next)
            {
                context.Cancellation.ThrowIfCancellationRequested();
                remaining = next.Tail;
                var file = next.Head;
                var full = await Name(N.Join, directory, file);
                Term regular;
                using (F.FoldVisit.Enter(context))
                    regular = await Inspect(IsRegular, full, backend);
                if (Yes(regular))
                {
                    Term matched;
                    try
                    {
                        matched = await Call(
                            ReNames.Module,
                            ReFacetNames.Run,
                            file,
                            file is BitString { IsBinary: true } ? args[1] : pattern,
                            options
                        );
                    }
                    catch (ErlangException)
                    {
                        // OTP protects the regexp operation only. Guest callback errors propagate.
                        continue;
                    }

                    if (matched is Atom { Name: ReAtomNames.Match })
                    {
                        if (args[3] is not FunctionTerm { Arity: 2 })
                        {
                            // A failed call_fun records both the failing instruction
                            // and its return continuation at the same source line.
                            using var site = F.FoldCallback.Enter(context);
                            Term reason = args[3] is FunctionTerm
                                ? Term.Tuple(A(ErlangErrorReasons.BadArity), Term.Tuple(args[3], Term.List(full, accumulator)))
                                : Term.Tuple(A(ErlangErrorReasons.BadFunction), args[3]);
                            throw F.FoldCallback.Error(context, reason);
                        }
                        accumulator = await F.FoldCallback.Invoke(context, args[3], [full, accumulator]);
                    }
                    continue;
                }

                if (args[2] is Atom { Name: CommonAtomNames.False })
                    continue;
                if (!Yes(args[2]))
                    throw F.FoldDirectory.Error(context, Term.Tuple(A(ErlangErrorReasons.BadArgument), args[2]));
                if (Yes(await Inspect(IsDir, full, backend)))
                {
                    pending.Push((directory, remaining));
                    pending.Push((full, await Files(full)));
                    break;
                }
            }
        }

        return accumulator;

        async ValueTask<Term> Files(Term directory)
        {
            Term listing;
            using (F.FoldList.Enter(context))
                listing = await Eval(backend, ListDir, directory);

            return listing switch
            {
                TupleTerm { Items: [Atom { Name: N.Ok }, var files] } => files,
                TupleTerm { Items: [Atom { Name: N.Error }, _] } => Nil.Value,
                _ => throw F.FoldList.Case(context, listing)
            };
        }
    }
}
