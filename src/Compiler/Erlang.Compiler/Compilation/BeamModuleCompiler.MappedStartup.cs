using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedStartup(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return TryEmitCheckedRecordSelection(function);
            }

            return CanEmitClosedTryTuple(function) && (TryEmitTupleOptionBranches(function, failure)
                || TryEmitSelectedMapCallback(function) || TryEmitCheckedRecordSelection(function));
        }

        private bool TryEmitTupleOptionBranches(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.Clauses.Count < 3)
            {
                return false;
            }

            var arms = new Dictionary<Atom, (Term Value, Expr.Call Call)>();
            Expr.Call? projected = null;
            Atom? tag = null;
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.List { Items: [var item], Tail: null }]
                        }],
                        Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, var value] } call
                    }
                    || !DistinctBindings(first, second) || a.Name != first.Name || b.Name != second.Name
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return false;
                }

                if (item is Erlang.Pattern.Literal { Value: Atom atom }
                    && AttributeLiteral.TryNormalizeConstant(value, out var normalized)
                    && arms.TryAdd(atom, (normalized, call with { Module = module })))
                {
                    continue;
                }

                if (projected is not null || item is not Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable field] }
                    || !DistinctBindings(first, second, field) || value is not Expr.Variable returned || field.Name != returned.Name)
                {
                    return false;
                }

                tag = marker;
                projected = call with { Module = module };
            }

            if (projected is null || tag is null)
            {
                return false;
            }

            int atoms = Label();
            owner.EmitTupleCheck(0, 3, failure);
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitNonemptyList(1, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 4);
            EmitProvenTupleTag(
                4,
                tag,
                2,
                failure
            );
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.EmitTuplePart(4, 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitRegisterTailTarget(projected, 3, location);
            Mark(atoms);
            var order = arms.OrderByDescending(p => p.Key, AtomDispatchOrder).Select(p => (p.Key, Start: Label(), p.Value)).ToArray();
            EmitAtomMatrixSelection(4, failure, order.Reverse().Select(p => (p.Key, p.Start)));
            foreach (var row in order)
            {
                Mark(row.Start);
                owner.EmitNilTest(XRegisterTag, 1, failure);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 2);
                owner.EmitConstant(row.Value.Value, 2);
                EmitRegisterTailTarget(row.Value.Call, 3, location);
            }

            return true;
        }

        private bool TryEmitSelectedMapCallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable recipient] },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom command }, Erlang.Pattern.Variable check, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                        AliasPattern alias
                    ], Body: Expr.Case choice
                },
                { Guard: null, Body: var rejected } fallback
            ]
                || !HasUnconditionalParameters(fallback) || !AttributeLiteral.TryNormalizeConstant(rejected, out var ignore)
                || !TryReadPatternAlias(alias, out var state, out var shape) || shape is not MapPattern map
                || ReadAtomMapFields(map) is not [var first, var second] || !DistinctBindings(
                    recipient,
                    state,
                    a,
                    b,
                    first.Variable,
                    second.Variable
                ))
            {
                return false;
            }

            if (first.Variable.Name != check.Name)
            {
                (first, second) = (second, first);
            }

            var names = new HashSet<string>([recipient.Name, a.Name, b.Name, state.Name, first.Variable.Name, second.Variable.Name], StringComparer.Ordinal);
            if (check.Name != first.Variable.Name || ReadPairInspection(choice, names) is not { } inspect
                || !MatchesVariables(inspect.Read.Arguments, a, b) || inspect.Otherwise is not { Patterns: [Erlang.Pattern.Variable error] }
                || !BindOnce(names, error)
                || ReadResponseEnvelope(inspect.Otherwise.Body, recipient.Name) is not { Data: Expr.Variable other } failure
                || other.Name != error.Name || inspect.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable selected,
                        Value: Expr.Apply { Function: Expr.Variable callback, Arguments: [Expr.Variable payload] } apply
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable changed,
                        Value: Expr.Map
                        {
                            Base: Expr.Variable original, Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Expr.Variable value, Exact: false }]
                        }
                    },
                        Expr.Tuple
                    {
                        Items: [
                            Expr.Literal action, Expr.Variable next, Expr.Variable updated,
                            Expr.List
                        {
                            Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable target, var result] }]
                        }
                        ]
                    }
                    ]
                }
                || !BindOnce(names, selected, changed) || callback.Name != second.Variable.Name || payload.Name != inspect.Value.Name
                || value.Name != payload.Name || original.Name != state.Name || updated.Name != changed.Name
                || next.Name != selected.Name || target.Name != recipient.Name || !AttributeLiteral.TryNormalizeConstant(result, out var returned))
            {
                return false;
            }

            int negative = Label();
            int skip = Label();
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                kind,
                2
            );
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                1,
                command,
                4
            );
            EmitMapTypeTest(2, skip);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                skip,
                (first.Key, XRegisterTag, 4),
                (second.Key, XRegisterTag, 3)
            );
            owner.EmitTuplePart(1, 1, 5);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.EmitTuplePart(1, 2, 0);
            owner.EmitTuplePart(1, 3, 1);
            var at = EmitBranchCall(inspect.Read, location);
            owner.Op(GetTupleElement, YRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 3);
            owner.EmitRecordTest(
                negative,
                XRegisterTag,
                0,
                inspect.Tag,
                2
            );
            EmitRangeProjection(0, 1, 0);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            ReloadOutgoingY(0, 0);
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, 1);
            EmitMapInstruction(
                false,
                0,
                1,
                1,
                1,
                destination: 1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(field);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(11, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(returned);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(action.Value);
            for (int i = 0; i < 3; i++)
            {
                owner.Operand(XRegisterTag, i);
            }

            owner.EmitFrameReturn(3);
            Mark(negative);
            EmitComputedResponse(failure, 3, 4);
            Mark(skip);
            owner.EmitLiteralReturn(ignore);

            return true;
        }

        private static Term? ReadAppliedComparison(Pattern pattern)
        {
            if (ReadClosedListTree(pattern) is { } literal)
            {
                return literal;
            }
            if (pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal prefix, var binary] } && ReadBinaryLiteral(binary) is { } bytes)
            {
                return Term.Tuple(prefix.Value, new BitString(bytes));
            }

            return null;
        }

        private bool TryEmitCheckedRecordSelection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable receiver],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected,
                            Value: Expr.Case
                            {
                                Value: Expr.Call read, Clauses: [
                                { Guard: null, Patterns: [var expected], Body: Expr.Literal onMatch },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Literal onOther }
                                    ]
                            }
                        },
                            Expr.Match { Pattern: var check, Value: Expr.Call verify }, Expr.Variable exit
                        ]
                    }
                }
            ]
                || !DistinctBindings(receiver, selected) || ignored.Name == receiver.Name || selected.Name != exit.Name
                || ReadAppliedComparison(expected) is not { } test || ReadAppliedComparison(check) is not { } required
                || ReadRecordApplyTarget(read, receiver.Name) is not { Arguments: [var a] } first
                || ReadRecordApplyTarget(verify, receiver.Name) is not { Arguments: [var b] } second
                || !SameRecord(first.Access, second.Access) || !AttributeLiteral.TryNormalizeConstant(a, out var lhs)
                || !AttributeLiteral.TryNormalizeConstant(b, out var rhs))
            {
                return false;
            }

            int otherwise = Label();
            int resume = Label();
            int failed = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                0,
                Term.A(first.Access.Name),
                first.Access.Arity
            );
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(0, first.Access.Index, 0);
            EmitCallInputs(first.Method, lhs);
            var at = EmitPreparedApply(
                read,
                2,
                null,
                location
            );
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(test);
            owner.EmitConstant(onMatch.Value, 0, YRegisterTag);
            owner.Op(Jump, LabelTag, resume);
            Mark(otherwise);
            owner.EmitConstant(onOther.Value, 0, YRegisterTag);
            Mark(resume);
            EmitSavedRecordField(1, second.Access.Index, 0);
            EmitCallInputs(second.Method, rhs);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitPreparedApply(
                verify,
                2,
                null,
                at
            );
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(required);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(failed);
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitColumnRecordFailure(
                invalid,
                first.Access,
                XRegisterTag,
                0
            );

            return true;

            void EmitCallInputs(Atom method, Term argument)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(argument, 1);
                owner.EmitConstant(method, 3);
                ReloadOutgoingY(1, 0);
            }
        }
    }
}
