using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ValidationColumn(
            Atom Key,
            Atom[]? Accepted,
            Atom? Sentinel,
            Integer? Lower
        )
        {
            internal bool IsList => Accepted is null && Sentinel is null && Lower is null;
        }

        private sealed record ValidationMap(ValidationColumn[] Columns, Atom Passed, Atom Failed);

        private ValidationMap? ReadMapPairValidation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity != 1
                || function.Clauses.Count < 5 || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable rejected], Tail: var ignored }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom failed }, Expr.Variable returned] }
                } || ignored is null || !IsEffectWildcard(ignored) || IsWildcard(rejected) || rejected.Name != returned.Name
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Atom passed }
                } || !IsEmptyListPattern(nil))
            {
                return null;
            }

            var keys = new SortedDictionary<Atom, ValidationColumn>(AtomDispatchOrder);
            var recurs = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, var tested] }],
                            Tail: Erlang.Pattern.Variable tail
                        }],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                    } || recur.Function != function.Name || IsWildcard(tail) || next.Name != tail.Name)
                {
                    return null;
                }

                recurs.Add(recur);
                if (row.Guard is null && tested is Erlang.Pattern.Literal { Value: Atom sentinel })
                {
                    if (!keys.TryAdd(key, new(
                        key,
                        null,
                        sentinel,
                        null
                    )))
                    {
                        return null;
                    }
                    continue;
                }

                if (tested is not Erlang.Pattern.Variable data || !DistinctBindings(data, tail) || row.Guard is null)
                {
                    return null;
                }
                if (row.Guard is Expr.Call list && IsListGuard(list, data.Name))
                {
                    if (!keys.TryAdd(key, new(
                        key,
                        null,
                        null,
                        null
                    )))
                    {
                        return null;
                    }
                }
                else if (row.Guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: Expr.Call test, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable actual, Right: Expr.Literal { Value: Integer min }
                    }
                } && IsDirectStateBif(test, AutoImportNames.IsInteger, data.Name) && actual.Name == data.Name)
                {
                    if (!keys.TryGetValue(key, out var column) || column.Sentinel is null || column.Lower is not null)
                    {
                        return null;
                    }
                    keys[key] = column with { Lower = new Integer(min.Value + 1) };
                }
                else
                {
                    var accepted = new List<Atom>();
                    if (!ReadAtomGuardKeys(row.Guard, data.Name, accepted) || accepted.Count < 2
                        || accepted.Distinct().Count() != accepted.Count
                        || !keys.TryAdd(key, new(
                            key,
                            accepted.OrderBy(item => item, AtomDispatchOrder).ToArray(),
                            null,
                            null
                        )))
                    {
                        return null;
                    }
                }
            }

            // A proper list of pairs is required on every incoming edge.
            // Only validated tail recursion may forward the inductive fact.
            bool seen = false;
            var columns = keys.Values.Reverse().ToArray();
            if (columns.Length < 3 || columns[0].Accepted is null || !columns[^1].IsList
                || columns.Skip(1).SkipLast(1).Any(row => row.Sentinel is null || row.Lower is null || !row.Lower.Equals(columns[1].Lower))
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (_, call) =>
                {
                    if (recurs.Contains(call))
                    {
                        return true;
                    }

                    if (call.Arguments is not [
                        Expr.Call { Module: MapModuleNames.Module, Function: MapModuleNames.ToList, DynamicRemote: false, Arguments.Count: 1 }
                    ])
                    {
                        return false;
                    }

                    seen = true;

                    return true;
                }
                ) || !seen)
            {
                return null;
            }

            return new(columns, passed, failed);
        }

        private bool TryEmitMapPairValidation(FunctionDefinition function)
        {
            if (ReadMapPairValidation(function) is not { } plan)
            {
                return false;
            }

            int[] labels = plan.Columns.SkipLast(1).Select(_ => Label()).ToArray();
            int numeric = Label();
            int valid = Label();
            int list = Label();
            int invalid = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 3);
            EmitAtomMatrixSelection(2, invalid, plan.Columns.Select((row, i) => (row.Key, row.IsList ? list : labels[i])).Reverse());
            Mark(labels[0]);
            EmitAtomMatrixSelection(3, invalid, plan.Columns[0].Accepted!.Select(key => (key, valid)));
            for (int i = 1; i < labels.Length; i++)
            {
                Mark(labels[i]);
                if (i == labels.Length - 1)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, valid);
                    owner.Operand(XRegisterTag, 3);
                    owner.LiteralOperand(plan.Columns[i].Sentinel!);
                }
                else
                {
                    owner.EmitAtomTest(3, plan.Columns[i].Sentinel!.Name, numeric);
                    JumpTo(valid);
                }
            }

            Mark(numeric);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.EmitTypedRegister(3, IntegerTypeBits);
            owner.LiteralOperand(plan.Columns[1].Lower!);
            Mark(valid);
            NextPair();
            Mark(list);
            owner.Op(IsList, LabelTag, invalid);
            owner.Operand(XRegisterTag, 3);
            NextPair();
            Mark(invalid);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Failed);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(empty);
            owner.EmitConstant(plan.Passed, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void NextPair()
            {
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, entries[(function.Name, 1)]);
            }
        }

        private bool TryEmitMapPairResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } check,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom yes }, Expr.Variable original] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom rejected },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }
                                ]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                    Expr.Literal no,
                                    Expr.Tuple
                                {
                                    Items: [
                                        Expr.Literal reason, Expr.Literal kind, Expr.Map
                                    {
                                        Base: null, Fields: [{ Exact: false, Key: Expr.Variable name, Value: Expr.Variable actual }]
                                    }
                                    ]
                                }
                                ]
                            }
                        }
                        ]
                    }
                }
            ] || !DistinctBindings(input, key, value) || original.Name != input.Name || name.Name != key.Name || actual.Name != value.Name
                || !localFunctions.TryGetValue((check.Function, 1), out var target)
                || ReadMapPairValidation(target) is not { } plan || !accepted.Equals(plan.Passed) || !rejected.Equals(plan.Failed)
                || ReadProjectionChain(check, input.Name) is not { Length: 2 } chain)
            {
                return false;
            }

            int ok = Label();
            EmitBranchFrame(1, 0);
            EmitProjectionChain(chain);
            owner.Op(IsTuple, LabelTag, ok);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitMapInstruction(
                false,
                0,
                null,
                2,
                1
            );
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(reason.Value);
            owner.LiteralOperand(kind.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(no.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(ok);
            EmitStackPair(yes, 0, 1);

            return true;
        }
    }
}
