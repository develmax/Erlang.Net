// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.
using static Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlNodes;

namespace Erlang;

internal readonly record struct CerlCall(ProcessContext Context, string Name, IReadOnlyList<Term> Args)
{
    internal Term this[int index] => Args[index];
    internal int Arity => Args.Count;

    internal static CollectionFrame Frame(string name, int arity, int line) => new(
        Module,
        name,
        arity,
        line
    );

    internal CollectionFrame At(int line) => Frame(Name, Arity, line);

    internal ErlangException Clause(int line) => At(line).Clause(Context, Args);

    internal ErlangException Mismatch(int line, Term value)
        => At(line).Error(Context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value));

    internal ErlangException InvalidRecord(int line, Term value)
        => At(line).Error(Context, Term.Tuple(Term.A(BadRecord), value));

    internal string CheckedType(int line)
    {
        string? kind = Kind(this[0]);
        if (kind is not null)
            return kind;
        using var frame = At(line).Enter(Context);

        return RequireKind(Context, this[0]);
    }

    internal ErlangException BadArgument(int line, string operation, params Term[] args)
    {
        using var frame = At(line).Enter(Context);

        return RuntimeExceptionCapture.Call(
            Context,
            new ErlangException(ErlangErrorReasons.BadArgument),
            Context.CaptureExecutionChain(),
            ErlangModuleNames.Module,
            operation,
            args,
            true
        );
    }

    internal async ValueTask<Term> Primitive(int line, string operation, params Term[] args)
    {
        using var frame = At(line).Enter(Context);

        return await Context.Runtime.Modules.Call(
            Context,
            ErlangModuleNames.Module,
            operation,
            args
        );
    }

    internal Term Annotation(Term node)
        => node is TupleTerm { Items.Count: >= AnnotationElement } ? Annotations(node)
            : throw BadArgument(
                321,
                ErlangModuleNames.Element,
                Term.I(AnnotationElement),
                node
            );

    internal Term Annotate(Term node, Term annotations)
        => node is TupleTerm { Items.Count: >= AnnotationElement } ? WithAnnotations(node, annotations)
            : throw BadArgument(
                332,
                ErlangBasicBifNames.SetElement,
                Term.I(AnnotationElement),
                node,
                annotations
            );

    internal Term Read(string kind, int index, int line)
        => Kind(this[0]) == kind ? Field(this[0], index) : throw InvalidRecord(line, this[0]);

    internal Term Match(string kind, int index, int line)
        => Kind(this[0]) == kind ? Field(this[0], index) : throw Clause(line);

    internal Term Length(Term items, int line, int offset = 0)
    {
        Term current = items;
        while (current is Cons cell)
        {
            current = cell.Tail;
            offset++;
        }
        if (current is not Nil)
            throw BadArgument(line, ErlangModuleNames.Length, items);

        return Term.I(offset);
    }
}
