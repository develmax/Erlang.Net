using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A fresh tuple is built before the case. Each open prefix can
        // refine a shorter one. A failed test continues at the nearest
        // completed prefix, with the same unmodified record in X0.
        private bool TryEmitFreshPrefixUpdates(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable text
                        ]
                        }]
                    }, Erlang.Pattern.Variable command
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.RecordConstruction { Wildcard: null } record },
                        Expr.Case { Value: Expr.Variable tested, Clauses: { Count: >= 3 } rows }
                    ]
                    }
                }
            ] || !DistinctBindings(
                tag,
                command,
                text,
                saved
            ) || !IndependentVariables(
                [first, second],
                tag,
                command,
                text,
                saved
            )
                || tested.Name != text.Name || rows[^1] is not { Guard: null, Patterns: [var any], Body: Expr.Variable original }
                || !IsEffectWildcard(any) || saved.Name != original.Name
                || RecordExpressions.Create(record) is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal { Value: Atom name }, Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }, ..
                ]
                } tuple || tag.Name != a.Name || command.Name != b.Name
                || tuple.Items.Skip(2).Any(item => item is not Expr.Literal))
            {
                return false;
            }

            int width = tuple.Items.Count;
            var branches = new Dictionary<Integer, List<(Integer[] Keys, Action Apply)>>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: { Count: >= 2 } items, Tail: { } tail }],
                        Body: Expr.RecordUpdate { Value: Expr.Variable input } update
                    } || !IsEffectWildcard(tail) || update.Name != name.Name || update.Arity != width || saved.Name != input.Name
                    || update.Fields.Count == 0 || update.Fields.Any(field => field.Value is not Expr.Literal)
                    || items.Any(item => item is not Erlang.Pattern.Literal { Value: Integer }))
                {
                    return false;
                }

                var keys = items.Cast<Erlang.Pattern.Literal>().Select(item => (Integer)item.Value).ToArray();
                if (!branches.TryGetValue(keys[0], out var group))
                {
                    branches.Add(keys[0], group = []);
                }

                if (group.Count > 0 && (keys.Length >= group[^1].Keys.Length || !group[^1].Keys.Take(keys.Length).SequenceEqual(keys)))
                {
                    return false;
                }

                var fields = update.Fields.OrderBy(field => field.Index)
                    .Select(field => (field.Index, XRegisterTag, 0, (Term?)((Expr.Literal)field.Value).Value)).ToArray();
                group.Add((keys, () =>
                {
                    EmitOwnedRecordHeap(width + 1, 1);
                    EmitOwnedRecordUpdate(
                        width,
                        XRegisterTag,
                        0,
                        0,
                        fields,
                        unique: true
                    );
                    owner.instructions.WriteByte(Return);
                }
                ));
            }

            if (branches.Count < 2)
            {
                return false;
            }

            int done = Label();
            var table = branches.OrderByDescending(pair => pair.Key.Value)
                .Select(pair => (pair.Key, Steps: pair.Value.Select(step => (step.Keys, step.Apply, Target: Label())).ToArray()))
                .ToArray();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTupleCheck(2, 3, failure);
            EmitOwnedRecordHeap(3 + width + 1, 3);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTuplePart(2, 2, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, width, 0);
            owner.LiteralOperand(name);
            owner.Operand(XRegisterTag, 0);
            foreach (var field in tuple.Items.Skip(2).Cast<Expr.Literal>())
            {
                owner.LiteralOperand(field.Value);
            }

            owner.EmitNonemptyList(2, done);
            owner.EmitListParts(
                2,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitIntegerColumn(1, done, table.Select(branch => (branch.Key, branch.Steps[0].Target)));
            foreach (var (_, steps) in table)
            {
                Mark(steps[0].Target);
                int miss = done;
                int position = 1;
                for (int index = steps.Length - 1; index >= 0; index--)
                {
                    var step = steps[index];
                    while (position < step.Keys.Length)
                    {
                        owner.EmitNonemptyList(2, miss);
                        if (position + 1 == steps[0].Keys.Length)
                        {
                            owner.Op(GetHead, XRegisterTag, 2);
                            owner.Operand(XRegisterTag, 1);
                        }
                        else
                        {
                            owner.EmitListParts(
                                2,
                                XRegisterTag,
                                1,
                                XRegisterTag,
                                2
                            );
                        }

                        EmitProjectionTest(ExactEqualTest, 1, miss);
                        owner.LiteralOperand(step.Keys[position++]);
                    }

                    miss = step.Target;
                }

                steps[0].Apply();
                foreach (var step in steps.Skip(1))
                {
                    Mark(step.Target);
                    step.Apply();
                }
            }

            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
