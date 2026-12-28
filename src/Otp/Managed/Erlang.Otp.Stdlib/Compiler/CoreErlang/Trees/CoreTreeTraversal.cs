// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 2010-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using C = Erlang.CerlNames;
using static Erlang.CerlAtoms;
using static Erlang.CerlTreesNames;

namespace Erlang;

// Post-order map and fold share the physical traversal order. Explicit
// skeletons must stay explicit, whereas a transformed compound literal
// should fold again when all of its children are still literals.
internal sealed class CoreTreeTraversal
{
    private readonly CoreTreeCall call;
    private readonly string operation;
    private readonly Term pre;
    private readonly Term post;
    private Term state;

    internal CoreTreeTraversal(CoreTreeCall call, string operation, IReadOnlyList<Term> args)
    {
        this.call = call;
        this.operation = operation;
        pre = args.Count == 4 ? args[0] : new FunctionTerm(2, static (_, a) => ValueTask.FromResult<Term>(Term.Tuple(a[0], a[1])));
        post = operation == Size
            ? new FunctionTerm(2, static (_, a) => ValueTask.FromResult<Term>(new Integer(((Integer)a[1]).Value + 1)))
            : args[args.Count == 4 ? 1 : 0];
        state = operation switch
        {
            Size => Term.I(0),
            Map => Nil.Value,
            _ => args[^2]
        };
    }

    private bool Folding => operation is Fold or Size;

    internal async ValueTask<Term> Visit(Term source, int depth = 0)
    {
        await call.Checkpoint(depth);

        if (operation == Mapfold)
        {
            Term before;
            var frame = call.Frame(Mapfold, 4, 405);
            using (frame.Enter(call.Context))
                before = await call.TailCallback(pre, [source, state], call.Frame(
                    Mapfold,
                    4,
                    405,
                    1
                ));
            if (before is Atom { Name: Skip })
                return Term.Tuple(source, state);
            if (before is not TupleTerm { Items.Count: 2 } pair)
                throw frame.Case(call.Context, before);
            state = pair.Items[1];
            var (converted, line) = await Traverse(pair.Items[0], depth);

            return await call.TailCallback(post, [converted, state], call.Frame(Mapfold, 4, line));
        }

        if (Folding)
        {
            var site = operation == Size && depth == 0 ? call.Frame(Size, 1, 256) : call.Frame(Fold, 3, 256);
            using (site.Enter(call.Context))
                await Traverse(source, depth);

            return await call.TailCallback(post, [source, state], site);
        }

        Term mapped;
        var location = call.Frame(Map, 2, 135);
        using (location.Enter(call.Context))
            (mapped, _) = await Traverse(source, depth);

        return await call.TailCallback(post, [mapped], location);
    }

    private async ValueTask<(Term Node, int Post)> Traverse(Term node, int depth)
    {
        var (name, arity, typeLine) = operation switch
        {
            Map => (Map1, 2, 138),
            Mapfold => (Mapfold, 4, 407),
            _ => (Fold1, 3, 259)
        };
        string kind = await call.Kind(
            name,
            arity,
            typeLine,
            node
        );
        CoreTreeShape? shape;
        if (kind == LiteralKind)
        {
            Term value = await call.Syntax(C.Concrete, node);
            shape = value switch
            {
                Cons => CoreTreeShape.ListLiteral,
                TupleTerm { Items.Count: > 0 } => CoreTreeShape.TupleLiteral,
                _ => null
            };
        }
        else
            CoreTreeShape.ByKind.TryGetValue(kind, out shape);
        if (shape is null)
            return (node, kind == LiteralKind ? 418 : 525);

        var values = new Term[shape.Fields.Length + 1];
        values[0] = node;
        for (int i = 0; i < shape.Fields.Length; i++)
        {
            var field = shape.Fields[i];
            int line = operation switch
            {
                Map => field.MapLine,
                Mapfold => field.MapFoldLine,
                _ => field.FoldLine
            };
            if (line == 0)
                continue;
            Term child = await call.Syntax(field.Getter, node);
            bool tail = Folding && i == shape.Fields.Length - 1;
            using var caller = tail ? null : call.Enter(
                name,
                arity,
                line,
                i
            );
            values[i + 1] = field.Type == CoreTreeShape.FieldType.Node
                ? await Child(child, depth)
                : await VisitList(child, depth, field.Type == CoreTreeShape.FieldType.Pairs);
        }
        if (Folding)
            return (node, 0);

        using var post = operation == Mapfold ? call.Enter(Mapfold, 4, shape.PostLine) : null;
        Term result = await call.Syntax(shape.Update, values);

        return (result, shape.PostLine);
    }

    private async ValueTask<Term> Child(Term node, int depth)
    {
        Term result = await Visit(node, depth + 1);
        if (operation == Map)
            return result;
        if (Folding)
        {
            state = result;

            return node;
        }

        // The caller checks the pair returned by a nested Post. A top-level
        // Post returns directly even when its value is not a pair.
        if (result is not TupleTerm { Items.Count: 2 } pair)
            throw call.Context.CaptureSourceFailure(new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), result)));
        state = pair.Items[1];

        return pair.Items[0];
    }

    private async ValueTask<Term> VisitList(Term input, int depth, bool pairs)
    {
        var (name, arity, line) = (operation, pairs) switch
        {
            (Map, true) => (MapPairs, 2, 237),
            (Map, false) => (MapList, 2, 232),
            (Mapfold, true) => (MapfoldPairs, 4, 538),
            (Mapfold, false) => (MapfoldList, 4, 531),
            (_, true) => (FoldPairs, 3, 356),
            _ => (FoldList, 3, 351)
        };
        List<Term> results = [];
        IDisposable? tail = null;
        try
        {
            while (input is Cons cell)
            {
                if (pairs && cell.Head is not TupleTerm { Items.Count: 2 })
                    break;
                if (pairs)
                {
                    var pair = (TupleTerm)cell.Head;
                    Term key;
                    Term value;
                    using (call.Enter(
                        name,
                        arity,
                        line + 1,
                        1
                    ))
                        key = await Child(pair.Items[0], depth);
                    int second = line + (operation == Mapfold ? 2 : 1);
                    using (call.Enter(
                        name,
                        arity,
                        second,
                        2
                    ))
                        value = await Child(pair.Items[1], depth);
                    if (!Folding)
                        results.Add(Term.Tuple(key, value));
                }
                else
                {
                    using var frame = call.Enter(
                        name,
                        arity,
                        line + 1,
                        1
                    );
                    Term value = await Child(cell.Head, depth);
                    if (!Folding)
                        results.Add(value);
                }
                if (!Folding && tail is null)
                {
                    int next = operation == Mapfold ? pairs ? 3 : 2 : 1;
                    tail = call.Enter(
                        name,
                        arity,
                        line + next,
                        3
                    );
                }
                input = cell.Tail;
            }
            if (input is not Nil)
            {
                Term[] arguments = operation switch
                {
                    Map => [post, input],
                    Mapfold => [pre, post, state, input],
                    _ => [post, state, input]
                };

                throw call.Clause(name, line, arguments);
            }

            return Cons.From(results);
        }
        finally
        {
            tail?.Dispose();
        }
    }
}
