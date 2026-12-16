using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedListArithmetic(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return function.Arity switch
            {
                1 => TryEmitBoundedHeadMap(function, failure),
                2 => TryEmitLengthDifference(function, failure),
                3 => TryEmitRoundedListFold(function, failure),
                _ => false
            };
        }

        private bool TryEmitBoundedHeadMap(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable x, Right: Expr.Literal { Value: Integer lower } },
                        Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable y, Right: Expr.Literal { Value: Integer upper } }
                    },
                    Body: Expr.List
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable use, Right: var delta
                        } op],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } transformed
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable suffix }],
                    Body: Expr.List { Items: [Expr.Variable original], Tail: Expr.Call { Module: null, DynamicRemote: false } passed }
                },
                { Guard: null, Patterns: [var empty], Body: var result }]
                || !DistinctBindings(head, rest) || !DistinctBindings(item, suffix)
                || head.Name != x.Name || head.Name != y.Name || head.Name != use.Name || item.Name != original.Name
                || !MatchesVariables(transformed.Arguments, rest) || !MatchesVariables(passed.Arguments, suffix)
                || transformed.Function != function.Name || passed.Function != function.Name
                || ReadClosedListPattern(empty) is not Nil || !TryFoldSourceConstant(result, out var nil) || nil is not Nil
                || TermOrderLowerBound(lower) is not { } low || TermOrderLowerBound(upper) is not { } high || high <= low
                || !TryFoldSourceConstant(delta, out var shift) || shift is not Integer)
                return false;

            int unchanged = Label();
            int end = Label();
            EmitProjectList(
                0,
                1,
                0,
                end
            );
            owner.Op(IsGreaterOrEqual, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(lower);
            owner.Op(IsGreaterOrEqual, LabelTag, unchanged);
            owner.LiteralOperand(upper);
            owner.EmitTypedRegister(1, AnyTypeBits, lower: low);
            EmitCheckedArithmetic(op.Operator, 2);
            owner.EmitTypedRegister(
                1,
                NumberTypeBits,
                low,
                high
            );
            owner.LiteralOperand(shift);
            owner.Operand(XRegisterTag, 1);
            EmitBranch(transformed);
            Mark(unchanged);
            EmitBranch(passed);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void EmitBranch(Expr.Call call)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitBranchCall(call, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitLengthDifference(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: var test, Patterns: [Erlang.Pattern.Variable atom, Erlang.Pattern.Variable extra],
                    Body: Expr.Call { Arguments: [Expr.Call convert, Expr.Variable passed] } forward
                },
                {
                    Guard: var listTest, Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable part],
                    Body: Expr.Case { Value: Expr.Call predicate } choice
                }]
                || !DistinctBindings(atom, extra) || !DistinctBindings(list, part) || extra.Name != passed.Name
                || !IsUnaryEntryTest(test, AutoImportNames.IsAtom, atom) || !IsUnaryEntryTest(listTest, AutoImportNames.IsList, list)
                || !MatchesVariables(convert.Arguments, atom) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(forward, out _) || !MatchesVariables(predicate.Arguments, part, list)
                || !TryResolveOrdinaryCallTarget(predicate, out var module) || module != ListModuleNames.Module
                || predicate.Function is not (ListModuleNames.Suffix or ListModuleNames.Prefix or ListModuleNames.Member)
                || !ReadBooleanBranches(choice, out var yes, out var no) || no is not Expr.Variable same || list.Name != same.Name
                || yes is not Expr.Call
                {
                    Arguments: [Expr.Variable input, var from, Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: Expr.Call length, Right: Expr.Call size
                    }]
                } slice
                || !ReadsLength(length, list.Name) || !ReadsLength(size, part.Name) || input.Name != list.Name
                || !TryFoldSourceConstant(from, out var start) || !TryResolveOrdinaryCallTarget(slice, out _))
                return false;

            int next = Label();
            int unchanged = Label();
            EmitProjectionTest(IsAtom, 0, next);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(convert, location);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(forward, 1, at);
            Mark(next);
            EmitProjectionTest(IsList, 0, failure);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, unchanged);
            owner.EmitCallLine(length, at);
            EmitSizeInstruction(length.Function, 0, 0);
            owner.EmitTypedRegister(1, ProperListTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCallLine(size, CallLocation(length, at));
            EmitSizeInstruction(size.Function, 0, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitCheckedArithmetic(ErlangOperators.Minus, 2);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(start, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(slice, 2, CallLocation(size, at));
            Mark(unchanged);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitRoundedListFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable skip, Erlang.Pattern.Variable result],
                    Body: Expr.Variable done
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Case
                    {
                        Value: Expr.Call lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                            }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable rest, Expr.Variable saved, Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable input,
                                    Right: Expr.Call
                                    {
                                        Function: AutoImportNames.Round or AutoImportNames.Trunc or AutoImportNames.Ceil or AutoImportNames.Floor,
                                        Arguments: [Expr.Call { Arguments: [var basis, Expr.Variable arg] } math]
                                    } round
                                } op]
                            } recur
                        },
                        { Guard: null, Patterns: [var fallback], Body: var rejected }]
                    }
                }]
                || ReadClosedListPattern(empty) is not Nil || result.Name != done.Name || IsWildcard(result) || skip.Name == result.Name
                || !IsWildcard(fallback) || !DistinctBindings(
                    item,
                    tail,
                    context,
                    accumulator,
                    value
                )
                || !MatchesVariables(lookup.Arguments, item, context) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || recur.Function != function.Name || tail.Name != rest.Name || context.Name != saved.Name
                || input.Name != accumulator.Name || arg.Name != value.Name || !owner.ResolvesErlangBif(round)
                || !TryFoldSourceConstant(basis, out var constant) || !TryFoldSourceConstant(rejected, out var other)
                || !TryResolveOrdinaryCallTarget(math, out var module) || module != MathNativeNames.Module
                || !ReturnsMathFloat(math.Function, 2))
                return false;

            bool seeded = false;
            bool integer = HasOnlyLocalCalls(
                function,
                3,
                (_, site) =>
            {
                if (ReferenceEquals(site, recur))
                    return true;

                if (!TryFoldSourceConstant(site.Arguments[2], out var seed) || seed is not Integer)
                    return false;

                seeded = true;

                return true;
            }
            ) && seeded;
            int bad = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(lookup, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                bad
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitConstant(constant, 0);
            at = EmitBranchCall(math, at);
            owner.EmitCallLine(round, at);
            EmitSizeInstruction(round.Function, 0, 1);
            owner.EmitTypedRegister(0, FloatTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitCheckedArithmetic(op.Operator, 1);
            if (integer)
                owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            else
                owner.Operand(YRegisterTag, 1);

            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recur, 3, at);
            Mark(bad);
            owner.EmitConstant(other, 0);
            owner.EmitFrameReturn(3);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
