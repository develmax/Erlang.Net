// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlTreesNames;

namespace Erlang;

// The counter is local to one label operation. Environments are immutable
// exact-key maps: sibling scopes see their common parent, never each other.
internal sealed class CoreTreeLabels(CoreTreeCall call)
{
    private Term counter = Nil.Value;

    internal static async ValueTask<Term> Get(CoreTreeCall call, Term node)
    {
        Term annotations = await call.Read(
            GetLabel,
            1,
            1078,
            C.GetAnn,
            node
        );
        if (annotations is Cons { Head: TupleTerm { Items: [Atom { Name: Label }, var value] } })
            return value;

        using var frame = call.Enter(GetLabel, 1, 1080);

        throw call.Context.CaptureSourceFailure(new ErlangException(
            Term.Tuple(Term.A(MissingLabel), node),
            ErlangExceptionClasses.Throw
        ));
    }

    internal async ValueTask<Term> Apply(Term node, Term start)
    {
        counter = start;
        Term labelled = await Visit(node, new MapTerm([]), 0);

        return Term.Tuple(labelled, counter);
    }

    private async ValueTask<Term> Visit(Term node, MapTerm env, int depth)
    {
        await call.Checkpoint(depth);
        string kind = await call.Kind(
            Label,
            3,
            879,
            node
        );
        if (kind is LiteralKind or OpaqueKind)
            return node;
        if (kind == VarKind)
        {
            Term name = await call.Syntax(C.VarName, node);
            env.TryGet(name, out var bound);
            Term annotations = await Annotate(node, bound);

            return await call.Syntax(C.SetAnn, node, annotations);
        }
        if (kind == MapKind)
        {
            Term pattern = await call.Syntax(C.IsCMapPattern, node);
            if (pattern is Atom { Name: ErlangBooleanAtoms.True })
            {
                Term entries;
                using (call.Enter(Label, 3, 915))
                    entries = await List(
                        await call.Syntax(C.MapEs, node),
                        env,
                        depth,
                        false
                    );

                return await call.Syntax(C.AnnCMapPattern, await Annotate(node), entries);
            }
            if (pattern is not Atom { Name: ErlangBooleanAtoms.False })
                throw call.Frame(Label, 3, 908).Case(call.Context, pattern);
        }

        CoreTreeShape shape = CoreTreeShape.ByKind[kind];
        var result = new Term[shape.Fields.Length + 1];
        MapTerm scope = env;
        if (kind is ClauseKind or LetrecKind or ModuleKind)
        {
            var (getter, line) = kind switch
            {
                ClauseKind => (C.ClauseVars, 969),
                LetrecKind => (C.LetrecVars, 1016),
                _ => (C.ModuleVars, 1023)
            };
            using var frame = call.Enter(Label, 3, line);
            (_, scope) = await Bind(await call.Syntax(getter, node), env);
        }
        // Visit arguments before their bindings, and module attributes and
        // definitions before exports. The module name retains its annotations.
        IEnumerable<int> order = kind switch
        {
            LetKind => [1, 0, 2],
            ModuleKind => [2, 3, 1, 0],
            _ => Enumerable.Range(0, shape.Fields.Length)
        };
        foreach (int index in order)
        {
            var field = shape.Fields[index];
            Term child = await call.Syntax(field.Getter, node);
            if (field.LabelLine == 0)
            {
                result[index + 1] = child;
                continue;
            }
            using var caller = call.Enter(Label, 3, field.LabelLine);
            if (field.Getter is C.LetVars or C.FunVars or C.TryVars or C.TryEvars)
            {
                (result[index + 1], scope) = await Bind(child, env);
                continue;
            }
            result[index + 1] = field.Type == CoreTreeShape.FieldType.Node
                ? await Visit(child, scope, depth + 1)
                : await List(
                    child,
                    scope,
                    depth,
                    field.Type == CoreTreeShape.FieldType.Pairs
                );
        }
        result[0] = await Annotate(node);

        return await call.Syntax(shape.Annotated, result);
    }

    private async ValueTask<Term> Annotate(Term node, Term? binding = null, bool declaration = false)
    {
        string caller = declaration ? LabelVars : Label;
        using var frame = call.Enter(caller, 3, 1059);
        Term existing = await call.Syntax(C.GetAnn, node);
        Term retained = Filter(existing);
        Term label = binding ?? counter;
        Term next = await call.Call(
            ErlangModuleNames.Module,
            ErlangOperators.Plus,
            label,
            Term.I(1)
        );
        if (binding is null)
            counter = next;

        return new Cons(Term.Tuple(Term.A(Label), label), retained);
    }

    private Term Filter(Term items)
    {
        List<Term> retained = [];
        while (items is Cons cell)
        {
            if (cell.Head is not TupleTerm { Items: [Atom { Name: Label }, _] })
                retained.Add(cell.Head);
            items = cell.Tail;
        }
        if (items is not Nil)
        {
            using var frame = retained.Count == 0 ? null : call.Enter(FilterLabels, 1, 1064);

            throw call.Clause(FilterLabels, 1061, items);
        }

        return Cons.From(retained);
    }

    private async ValueTask<(Term Items, MapTerm Scope)> Bind(Term list, MapTerm scope)
    {
        List<Term> items = [];
        IDisposable? tail = null;
        try
        {
            while (list is Cons cell)
            {
                Term name = await call.Read(
                    LabelVars,
                    3,
                    1042,
                    C.VarName,
                    cell.Head
                );
                scope = MapOperations.Put(
                    name,
                    counter,
                    scope,
                    runtime: call.Context.Runtime
                );
                Term annotations = await Annotate(cell.Head, declaration: true);
                items.Add(await call.Syntax(C.SetAnn, cell.Head, annotations));
                list = cell.Tail;
                tail ??= call.Enter(LabelVars, 3, 1045);
            }
            if (list is not Nil)
                throw call.Clause(
                    LabelVars,
                    1041,
                    list,
                    counter,
                    scope
                );

            return (Cons.From(items), scope);
        }
        finally
        {
            tail?.Dispose();
        }
    }

    private async ValueTask<Term> List(
        Term list,
        MapTerm scope,
        int depth,
        bool pairs
    )
    {
        string name = pairs ? LabelDefs : LabelList;
        int line = pairs ? 1050 : 1034;
        List<Term> items = [];
        IDisposable? tail = null;
        try
        {
            while (list is Cons cell)
            {
                if (pairs)
                {
                    if (cell.Head is not TupleTerm { Items.Count: 2 } pair)
                        break;

                    Term left;
                    Term right;
                    using (call.Enter(name, 3, 1051))
                        left = await Visit(pair.Items[0], scope, depth + 1);
                    using (call.Enter(name, 3, 1052))
                        right = await Visit(pair.Items[1], scope, depth + 1);
                    items.Add(Term.Tuple(left, right));
                }
                else
                {
                    using var frame = call.Enter(name, 3, 1035);
                    items.Add(await Visit(cell.Head, scope, depth + 1));
                }
                list = cell.Tail;
                tail ??= call.Enter(name, 3, pairs ? 1053 : 1036);
            }
            if (list is not Nil)
                throw call.Clause(
                    name,
                    line,
                    list,
                    counter,
                    scope
                );

            return Cons.From(items);
        }
        finally
        {
            tail?.Dispose();
        }
    }
}
