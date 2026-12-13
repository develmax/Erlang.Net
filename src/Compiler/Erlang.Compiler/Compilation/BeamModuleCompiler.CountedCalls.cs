using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCountedCallFlow(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return function.Arity switch
            {
                1 => TryEmitHeadMeasurement(function),
                2 => TryEmitCallbackSeed(function) || TryEmitPrecedingFunctionLiteral(function) || TryEmitListReplacement(function),
                3 => TryEmitCountedInvocation(function) || TryEmitClosedReportFunction(function),
                _ => false
            };
        }

        private bool TryEmitHeadMeasurement(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }],
                    Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable value] } guard,
                    Body: Expr.List { Items: [Expr.Tuple output], Tail: Expr.Variable rest }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Variable fallback }
                ]
                || !owner.ResolvesErlangBif(guard) || !IndependentVariables(tuple.Items, tail)
                || IsWildcard(tail) || tail.Name != rest.Name || IsWildcard(input) || fallback.Name != input.Name
                || output.Items.Count != tuple.Items.Count || tuple.Items.Count < 2 || tuple.Items.Count + 3 >= FirstReservedXRegister)
                return false;

            int measured = -1;
            Expr.Call? length = null;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable field || IsWildcard(field))
                    return false;

                if (field.Name == value.Name && output.Items[i] is Expr.Call call && IsUnaryEntryTest(call, AutoImportNames.Length, field))
                {
                    measured = i;
                    length = call;
                }
                else if (output.Items[i] is not Expr.Variable forwarded || forwarded.Name != field.Name)
                    return false;
            }

            if (length is null)
                return false;

            int pass = Label();
            EmitProjectList(
                0,
                1,
                2,
                pass
            );
            EmitTupleArityGuard(1, tuple.Items.Count, pass);
            owner.EmitTuplePart(1, measured, 3);
            EmitProjectionTest(IsList, 3, pass);
            owner.EmitCallLine(length, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            owner.EmitTypedRegister(3, ProperListTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(tuple.Items.Count + 3, 3);
            var indices = Enumerable.Range(0, tuple.Items.Count).Where(i => i != measured).ToArray();
            var registers = new int[tuple.Items.Count];
            for (int i = 0; i < indices.Length; i++)
            {
                int target = i == indices.Length - 1 ? 1 : i + 3;
                registers[indices[i]] = target;
                owner.EmitTuplePart(1, indices[i], target);
            }

            owner.EmitTupleHeader(XRegisterTag, registers.Length);
            foreach (int register in registers)
                owner.Operand(XRegisterTag, register);

            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                2,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(pass);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitCallbackSeed(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable source],
                    Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, var seed, Expr.Variable parameter] } call
                }
                ]
                || !DistinctBindings(callback, source) || parameter.Name != source.Name
                || !HasClosureInputs(closure, [callback, source], callback)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            owner.EmitClosureAllocation(1, 2, 1);
            EmitGeneralClosure(closure, heapChecked: true, captureRegisters: new Dictionary<string, int> { [callback.Name] = 0 });
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(initial, 1);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitCountedInvocation(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable limit],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var test,
                        Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Literal { Value: Integer lower }, Right: Expr.Variable count }
                    },
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments:
                            [
                                Expr.Variable again, Expr.Apply { Function: Expr.Variable target } apply,
                                Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer step } } subtract
                            ]
                    } recur
                },
                { Guard: null, Patterns: [var first, Erlang.Pattern.Variable value, var last], Body: Expr.Variable result }
                ]
                || !DistinctBindings(callback, acc, limit) || !IsUnaryEntryTest(test, AutoImportNames.IsInteger, limit)
                || count.Name != limit.Name || lower.Value < long.MinValue || lower.Value >= long.MaxValue
                || recur.Function != function.Name || again.Name != callback.Name || target.Name != callback.Name
                || !MatchesVariables(apply.Arguments, limit, acc) || current.Name != limit.Name
                || !IndependentVariables([first, value, last]) || IsWildcard(value) || result.Name != value.Name)
                return false;

            int end = Label();
            long minimum = (long)lower.Value + 1;
            EmitProjectionTest(IsInteger, 2, end);
            owner.Op(IsGreaterOrEqual, LabelTag, end);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(Term.I(minimum));
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitFunctionValueCallOpcode(apply);
            var at = new BeamSourceLocation(location.File, apply.SourceLine);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitChainArithmetic(subtract.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: minimum,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(recur, 2, at);
            Mark(end);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitPrecedingFunctionLiteral(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence { Items: [Expr.Call { Arguments: [var callback, Expr.Variable first, Expr.Variable second] } call, var answer] }
                }
                ]
                || !DistinctBindings(a, b) || first.Name != a.Name || second.Name != b.Name
                || ReadExternalFunctionLiteral(callback) is not { } literal || !TryResolveOrdinaryCallTarget(call, out _)
                || !TryFoldSourceConstant(answer, out var result))
                return false;

            EmitFrameAllocation(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(literal, 0);
            EmitBranchCall(call, location);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitClosedReportFunction(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Apply
                        {
                            Function: Expr.Variable variable,
                            Arguments: [Expr.Call
                            {
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: var prefix,
                                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call describe, Right: var suffix } inner
                                } outer, Expr.List { Tail: null } arguments]
                            } format]
                        } invoke,
                            var answer]
                    }
                }
                ]
                || !DistinctBindings(callback, a, b) || variable.Name != callback.Name
                || !MatchesVariables(arguments.Items, a, b) || !MatchesVariables(describe.Arguments, a)
                || !TryResolveOrdinaryCallTarget(describe, out _) || !TryResolveOrdinaryCallTarget(format, out _)
                || !TryFoldSourceConstant(prefix, out var first) || !TryFoldSourceConstant(suffix, out var last)
                || !TryFoldSourceConstant(answer, out var result)
                || !HasOnlyLocalCalls(function, 3, (_, site) => ReadExternalFunctionLiteral(site.Arguments[0]) is { Arity: 1 }))
                return false;

            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(describe, location);
            owner.EmitConstant(last, 1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(first, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(4, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                1
            );
            EmitFormatCons(
                YRegisterTag,
                1,
                XRegisterTag,
                1,
                1
            );
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(format, at);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFunTyped, AtomTag, owner.Intern(SafeFunctionCallAtom));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitListReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not
                [{ Guard: null, Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.Variable list], Body: var body }]
                || !DistinctBindings(initial, list))
                return false;

            Erlang.Pattern.Variable? key = null;
            Atom? atom = null;
            if (body is Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Literal { Value: Atom name }
                    }, var rest]
                })
            {
                if (!DistinctBindings(bound, initial, list))
                    return false;

                key = bound;
                atom = name;
                body = rest;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var keyArgument, Expr.Variable parameter] } lookup,
                    Clauses:
                    [
                    {
                        Patterns: [Erlang.Pattern.Variable item],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: var test, Right: Expr.Binary
                            { Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer lower }, Right: Expr.Variable checkedValue }
                        },
                        Body: Expr.List
                        {
                            Items: [Expr.Tuple { Items: [var inserted, Expr.Variable value] }],
                            Tail: Expr.Call { Arguments: [var removed, Expr.Literal option, Expr.Variable input] } delete
                        }
                    },
                    { Guard: null, Patterns: [var ignored], Body: Expr.Variable fallback }
                    ]
                }
                || !DistinctBindings(initial, list, item) || item.Name == key?.Name
                || !IsWildcard(ignored) || initial.Name != parameter.Name || !IsUnaryEntryTest(test, AutoImportNames.IsInteger, item)
                || item.Name != checkedValue.Name || item.Name != value.Name || input.Name != list.Name || fallback.Name != list.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(delete, out _))
                return false;

            atom ??= (keyArgument as Expr.Literal)?.Value as Atom;
            if (atom is null || !SameKey(keyArgument) || !SameKey(inserted) || !SameKey(removed))
                return false;

            int miss = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(atom, 0);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            EmitProjectionTest(IsInteger, 0, miss);
            owner.Op(IsGreaterOrEqual, LabelTag, miss);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(lower);
            owner.EmitConstant(option.Value, 1);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            owner.EmitConstant(atom, 0);
            EmitBranchCall(delete, at);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(atom);
            owner.Operand(YRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(miss);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);

            return true;

            bool SameKey(Expr expression) =>
                expression is Expr.Variable x && x.Name == key?.Name
                || expression is Expr.Literal { Value: Atom a } && a.Name == atom?.Name;
        }
    }
}
