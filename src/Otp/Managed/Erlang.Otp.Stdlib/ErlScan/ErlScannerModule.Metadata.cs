// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/erl_scan.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using E = Erlang.ErlAnnoNames;
using N = Erlang.ErlScannerNames;
using T = Erlang.ErlScanTokenNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ErlScannerModule
{
    internal static void RegisterMetadata(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            foreach (var name in new[]
            {
                E.Column, E.EndLocation, E.Line, E.Location, E.Text,
                T.Category, T.Symbol, T.ContinuationLocation, T.FormatError
            })
                target.RegisterReviewedManagedLibrary789(
                    N.Module,
                    name,
                    1,
                    (caller, args) => Inspect(caller, name, args[0])
                );
        });

    private static CollectionFrame Origin(string name, int line)
        => new(
            N.Module,
            name,
            1,
            line
        );

    private static async ValueTask<Term> Inspect(ProcessContext caller, string name, Term token)
    {
        using var entry = caller.EnterSourceTailCall(N.Module, name);
        switch (name)
        {
            case T.ContinuationLocation:
                if (token is not TupleTerm { Items: [Atom { Name: T.Continuation }, _, var column, _, var line, _, _, _] })
                    throw Origin(name, 354).Clause(caller, [token]);

                return column is Atom { Name: T.NoColumn } ? line : Tuple(line, column);
            case T.Category:
            case T.Symbol:
                if (token is TupleTerm { Items: [var category, _] })
                    return category;
                if (token is TupleTerm { Items: [var type, _, var symbol] })
                    return name == T.Category ? type : symbol;
                throw Origin(name, name == T.Category ? 415 : 427).Error(caller, A(ErlangErrorReasons.BadArgument), [token]);
            case T.FormatError:
                return await FormatError(caller, token);
        }
        int source = name switch
        {
            E.Column => 365,
            E.EndLocation => 376,
            E.Line => 384,
            E.Location => 392,
            E.Text => 403,
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        Term annotation;
        using (Origin(name, source).Enter(caller))
            annotation = await caller.Runtime.Modules.Call(
                caller,
                ErlangModuleNames.Module,
                T.Element,
                [I(2), token]
            );

        return await caller.Runtime.Modules.Call(
            caller,
            E.Module,
            name,
            [annotation]
        );
    }

    private static async ValueTask<Term> FormatError(ProcessContext caller, Term reason)
    {
        ValueTask<Term> Output(string operation, params Term[] args)
            => caller.Runtime.Modules.Call(
                caller,
                IoLibraryDependencies.Formatter,
                operation,
                args
            );

        Term formatted;
        switch (reason)
        {
            case TupleTerm { Items: [Atom { Name: T.Unterminated }, Atom { Name: T.Character }] }:
                return Term.String(T.UnfinishedCharacter);
            case TupleTerm { Items: [Atom { Name: T.Unterminated }, var kind, var head] }:
                Term what;
                using (Origin(T.FormatError, 166).Enter(caller))
                    what = await DescribeString(caller, kind);
                Term quoted;
                using (Origin(T.FormatError, 167).Enter(caller))
                    quoted = await Output(T.WriteString, head, I(kind is Atom { Name: T.Atom } ? '\'' : '"'));
                formatted = List(
                    Term.String(T.UnfinishedPrefix),
                    what,
                    Term.String(T.Starting),
                    quoted
                );
                break;
            case TupleTerm { Items: [Atom { Name: T.Illegal }, var type] }:
                using (Origin(T.FormatError, 169).Enter(caller))
                    formatted = await Output(T.Format, Term.String(T.IllegalType), List(type));
                break;
            case TupleTerm { Items: [Atom { Name: T.Base }, var radix] }:
                using (Origin(T.FormatError, 171).Enter(caller))
                    formatted = await Output(T.Format, Term.String(T.IllegalBase), List(radix));
                break;
            case Atom { Name: T.Indentation }:
                return Term.String(T.BadIndent);
            case Atom { Name: T.Whitespace }:
                return Term.String(T.BadWhitespace);
            case Atom { Name: T.Adjacent }:
                return Term.String(T.BadConcat);
            default:
                using (Origin(T.FormatError, 179).Enter(caller))
                    formatted = await Output(T.Write, reason);
                break;
        }

        return await caller.Runtime.Modules.Call(
            caller,
            ListModuleNames.Module,
            T.Flatten,
            [formatted]
        );
    }

    private static async ValueTask<Term> DescribeString(ProcessContext caller, Term kind)
    {
        async ValueTask<Term> Name(Term value, int line)
        {
            using var frame = Origin(T.StringThing, line).Enter(caller);

            return await caller.Runtime.Modules.Call(
                caller,
                ErlangModuleNames.Module,
                ErlangAtomBifNames.AtomToList,
                [value]
            );
        }

        return kind switch
        {
            Atom { Name: T.Atom } => Term.String(T.Atom),
            Atom { Name: T.String } => Term.String(T.String),
            TupleTerm { Items: [Atom { Name: T.String }, _] } => Term.String(T.Triple),
            TupleTerm { Items: [Atom { Name: T.Sigil }, var sigil, var left, var right] } =>
                List(
                    I('~'),
                    await Name(sigil, 442),
                    left,
                    right,
                    Term.String(T.SigilSuffix)
                ),
            TupleTerm { Items: [Atom { Name: T.Sigil }, var sigil, _] } =>
                List(
                    Term.String(T.TriplePrefix),
                    I('~'),
                    await Name(sigil, 444),
                    Term.String(T.SigilSuffix)
                ),
            _ => throw Origin(T.StringThing, 434).Case(caller, kind)
        };
    }
}
