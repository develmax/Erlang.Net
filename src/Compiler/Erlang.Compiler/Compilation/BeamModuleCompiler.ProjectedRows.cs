using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionalRowPipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable rows, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable opts
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable baseList,
                            Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source] } lookup,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Variable original },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null }],
                                    Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable prior }
                                }
                                ]
                            } choice
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable left, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable data, var first
                        ]
                            } build
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable pairs, Value: Expr.Call { Arguments: [Expr.Variable input] } map },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable right, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable entriesArg, var second
                        ]
                            } transform
                        },
                        Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable outer, Expr.Variable inner] } combine] } finish
                    ]
                    }
                }
            ] || !DistinctBindings(
                rows,
                acc,
                opts,
                item,
                baseList,
                left,
                pairs,
                right
            )
                || source.Name != opts.Name || original.Name != acc.Name || value.Name != item.Name
                || prior.Name != acc.Name || data.Name != baseList.Name || input.Name != rows.Name
                || entriesArg.Name != pairs.Name || outer.Name != right.Name || inner.Name != left.Name
                || !AttributeLiteral.TryNormalizeConstant(first, out var a) || !AttributeLiteral.TryNormalizeConstant(second, out var b)
                || !TryResolveOrdinaryCallTarget(lookup, out var m1) || !TryResolveOrdinaryCallTarget(build, out var m2)
                || !TryResolveOrdinaryCallTarget(map, out var m3) || !TryResolveOrdinaryCallTarget(transform, out var m4)
                || !TryResolveOrdinaryCallTarget(combine, out var m5) || !TryResolveOrdinaryCallTarget(finish, out var m6))
            {
                return false;
            }

            int atom = Label();
            int join = Label();
            int failure = Label();
            EmitFrameAllocation(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key.Value, 0);
            EmitEntryCall(new EntryCall(
                lookup,
                m1,
                [],
                []
            ));
            owner.EmitNonemptyList(0, atom);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            JumpTo(join);
            Mark(atom);
            owner.EmitAtomTest(0, missing.Name, failure);
            owner.MoveToX0(YRegisterTag, 0);
            Mark(join);
            owner.EmitConstant(a, 1);
            EmitRangeTrim(1, 1);
            EmitEntryCall(new EntryCall(
                build,
                m2,
                [],
                []
            ), CallLocation(lookup, location));
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitEntryCall(new EntryCall(
                map,
                m3,
                [],
                []
            ), CallLocation(build, location));
            owner.EmitConstant(b, 1);
            EmitEntryCall(new EntryCall(
                transform,
                m4,
                [],
                []
            ), CallLocation(map, location));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(1, 0);
            EmitEntryCall(new EntryCall(
                combine,
                m5,
                [],
                []
            ), CallLocation(transform, location));
            EmitPreparedFrameTail(new EntryCall(
                finish,
                m6,
                [],
                []
            ), CallLocation(combine, location), 0);
            Mark(failure);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        // The input proof includes all externally supplied rows, not just the tail. It
        // justifies removing the strict head and bad-generator traps. Only pure field
        // reads and tuple construction can move past recursion.
        private bool TryEmitKnownProjectedRows(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || !function.HasNilTerminatedMapperResult
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [var body], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest]
                        } recurse
                    }
                } || tail.Name != rest.Name || recurse.Function != function.Name)
            {
                return false;
            }
            var projections = new Dictionary<string, int>(StringComparer.Ordinal);
            if (item is AliasPattern alias && TryReadPatternAlias(alias, out var bound, out var shape))
            {
                if (IsWildcard(bound) || bound.Name == tail.Name)
                {
                    return false;
                }
                projections.Add(bound.Name, -1);
                item = shape;
            }
            if (item is not Erlang.Pattern.Tuple tuple || !HasTupleTag(tuple, out var tag)
                || tuple.Items.Count >= FirstReservedXRegister || IsWildcard(tail))
            {
                return false;
            }
            for (int field = 1; field < tuple.Items.Count; field++)
            {
                if (IsEffectWildcard(tuple.Items[field]))
                {
                    continue;
                }
                if (tuple.Items[field] is not Erlang.Pattern.Variable variable || variable.Name == tail.Name
                    || !projections.TryAdd(variable.Name, field))
                {
                    return false;
                }
            }

            var registers = new Dictionary<int, int>();
            var constructors = new List<Action>();
            int words = ConsHeapWords;
            if (Plan(body) is not { } output || registers.Count == 0
                || !ProvesStructuralValue(function, 0, new RequiredList(new RequiredTuple(tuple.Items.Count, tag))))
            {
                return false;
            }

            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                recurse,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(words, 1);
            foreach (var (field, register) in registers.OrderBy(pair => pair.Value))
            {
                EmitSavedRecordField(0, field, register);
            }
            foreach (var construct in constructors)
            {
                construct();
            }
            ReturnCons(output, 1);
            Mark(finish);
            owner.instructions.WriteByte(Return);

            return true;

            Action? Plan(Expr expression)
            {
                if (expression is Expr.Variable v && projections.TryGetValue(v.Name, out int field))
                {
                    if (field < 0)
                    {
                        return () => owner.Operand(YRegisterTag, 0);
                    }
                    if (!registers.TryAdd(field, registers.Count + 1))
                    {
                        return null;
                    }
                    int register = registers[field];

                    return () => owner.Operand(XRegisterTag, register);
                }
                if (expression is not Expr.Tuple { Items.Count: > 0 } result)
                {
                    return null;
                }
                int destination = registers.Count + 1;
                var emit = new List<Action>();
                foreach (var value in result.Items)
                {
                    if (Plan(value) is not { } operand)
                    {
                        return null;
                    }
                    emit.Add(operand);
                }
                // Each subtree uses the first X register assigned to one of its own
                // projections. No later subtree can need that field again.
                if (registers.Count < destination)
                {
                    return null;
                }
                words += emit.Count + 1;
                constructors.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, emit.Count, destination);
                    foreach (var operand in emit)
                    {
                        operand();
                    }
                });

                return () => owner.Operand(XRegisterTag, destination);
            }
        }
    }
}
