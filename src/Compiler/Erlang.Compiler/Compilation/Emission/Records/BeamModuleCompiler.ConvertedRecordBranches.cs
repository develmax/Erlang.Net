using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConditionalProjectionCall(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable original } read, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Literal result },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable field],
                            Body: Expr.Call { Arguments: [var key, Expr.Call convert] } consume
                        }]
                    }
                }]
                || !DistinctBindings(input, field) || input.Name != original.Name || !MatchesVariables(convert.Arguments, field)
                || read.SourceLine <= 0 || !TryFoldSourceConstant(key, out var literal)
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return false;
            }

            int present = Label();
            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                Term.A(read.Name),
                read.Arity
            );
            owner.EmitTuplePart(0, read.Index, 0);
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(missing.Value);
            owner.EmitLiteralReturn(result.Value);
            Mark(present);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(literal, 0);
            EmitRetiredBranch(consume, 0, at);
            Mark(bad);
            owner.EmitLine(new(read.PreprocessorFile ?? location.File, read.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitPairAppendFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable initial], Body: Expr.Call finish },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable a, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: var separator,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append,
                                        Left: Expr.Variable b, Right: var end
                                    } inner
                                }
                            } outer
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable remaining, Expr.List
                            {
                                Items: [Expr.Variable item],
                                Tail: Expr.Variable tail
                            }]
                        } next]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(initial) || !MatchesVariables(finish.Arguments, initial)
                || !DistinctBindings(
                    left,
                    right,
                    rest,
                    acc,
                    value
                ) || left.Name != a.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || remaining.Name != rest.Name || item.Name != value.Name || tail.Name != acc.Name
                || ReadFoldedSeparator(separator) is not { } prefix || !TryFoldSourceConstant(end, out var suffix))
            {
                return false;
            }
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, 2, failure);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(2, 1, 0);
            owner.EmitConstant(suffix, 1);
            var at = location;
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            Call(ErlangModuleNames.Module, inner.Operator, 2);
            EmitFoldedSeparator(prefix);
            owner.EmitTuplePart(
                0,
                0,
                0,
                YRegisterTag
            );
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            Call(ErlangModuleNames.Module, outer.Operator, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(next, 2, at);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(finish, location);

            return true;
        }

        private sealed record ConvertedRecord(
            Expr.Call Convert,
            Expr.Binary Input,
            Expr.Binary Append,
            Term Prefix,
            Expr.RecordUpdate Update
        );

        private ConvertedRecord? ReadConvertedRecord(Expr body, Erlang.Pattern.Variable target, params Erlang.Pattern.Variable[] visible)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Binary { Operator: ErlangOperators.Append } input]
                        } convert
                    },
                    Expr.RecordUpdate
                    {
                        Value: Expr.Variable changed, Fields: [
                            { Value: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable item } append }]
                    } update]
                }
                || update.FailureSourceLine <= 0 || update.Arity >= RecordUpdateArityLimit || target.Name != changed.Name
                || !DistinctBindings([target, result, .. visible]) || item.Name != result.Name
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryFoldSourceConstant(prefix, out var term)
                || term is not Cons)
            {
                return null;
            }

            return new(
                convert,
                input,
                append,
                term,
                update
            );
        }

        private void EmitConvertedRecord(
            ConvertedRecord plan,
            int slot,
            int failure,
            BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(plan.Input.SourceLine, ref at);
            Call(ErlangModuleNames.Module, plan.Input.Operator, 2);
            at = EmitBranchCall(plan.Convert, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Prefix, 0);
            owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, plan.Append.Operator, 2);
            owner.EmitRecordTest(
                failure,
                YRegisterTag,
                slot,
                Term.A(plan.Update.Name),
                plan.Update.Arity
            );
            EmitOwnedRecordHeap(plan.Update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                plan.Update.Arity,
                YRegisterTag,
                slot,
                0,
                [(plan.Update.Fields[0].Index, XRegisterTag, 0, null)],
                forceCopy: true
            );
            owner.EmitFrameReturn(slot + 1);
        }

        private void EmitConvertedFailure(Expr.RecordUpdate update, int label, int slot)
        {
            Mark(label);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(BadRecord, YRegisterTag, slot);
        }

        private bool TryEmitConvertedRecordBranches(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Patterns: [var skip, Erlang.Pattern.Variable original], Guard: var guard, Body: Expr.Variable unchanged },
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable target], Guard: null, Body: Expr.Case choice }]
                || IsWildcard(original) || original.Name != unchanged.Name || !DistinctBindings(input, target))
            {
                return false;
            }
            if (guard is Expr.Call { Function: AutoImportNames.IsList } list && MatchesVariables(list.Arguments, original)
                && owner.ResolvesErlangBif(list) && IndependentVariables([skip], original)
                && choice is
                {
                    Value: Expr.RecordAccess { Value: Expr.Variable source } field, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: Expr.Variable same },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                        }], Body: var result
                    }]
                }
                && source.Name == input.Name && same.Name == target.Name && field.SourceLine > 0
                && ReadConvertedRecord(
                    result,
                    target,
                    input,
                    left,
                    right
                ) is
                {
                    Input:
                    {
                        Left: Expr.Variable first,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var middle, Right: Expr.Variable second }
                    }
                } pair
                && first.Name == left.Name && second.Name == right.Name && ReadFoldedSeparator(middle) is { Length: 1 } separator)
            {
                int read = Label();
                int scalar = Label();
                int bad = Label();
                int invalid = Label();
                int malformed = Label();
                owner.Op(IsList, LabelTag, read);
                owner.Operand(XRegisterTag, 1);
                ReturnOriginal();
                Mark(read);
                owner.EmitRecordTest(
                    malformed,
                    XRegisterTag,
                    0,
                    Term.A(field.Name),
                    field.Arity
                );
                owner.EmitTuplePart(0, field.Index, 0);
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitFrameAllocation(2, 1, ConsHeapWords);
                SaveOutgoingX(1, 0);
                owner.EmitTuplePart(0, 1, 1);
                EmitBranchCons(() => owner.LiteralOperand(separator[0]), 1, 1);
                owner.EmitTuplePart(0, 0, 0);
                EmitConvertedRecord(
                    pair,
                    0,
                    bad,
                    location
                );
                Mark(scalar);
                owner.EmitAtomTest(0, empty.Name, invalid);
                ReturnOriginal();
                EmitConvertedFailure(pair.Update, bad, 0);
                EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));
                Mark(malformed);
                if (field.SourceLine != choice.SourceLine || field.PreprocessorFile != choice.PreprocessorFile)
                {
                    owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
                }
                owner.Op(BadRecord, XRegisterTag, 0);

                return true;
            }

            if (guard is not null || !IsEmptyListPattern(skip)
                || choice is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable raw, var delimiter] } split, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: null
                        }], Body: var both
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable c], Tail: null }], Body: var sole },
                    { Guard: null, Patterns: [var other], Body: Expr.Variable pass }]
                }
                || !IsWildcard(other) || pass.Name != target.Name || raw.Name != input.Name || !TryFoldSourceConstant(delimiter, out var token)
                || !TryResolveOrdinaryCallTarget(split, out _)
                || ReadConvertedRecord(
                    both,
                    target,
                    input,
                    a,
                    b
                ) is not
                {
                    Input:
                    {
                        Left: Expr.Call x,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var join, Right: Expr.Call y }
                    }
                } full
                || ReadConvertedRecord(
                    sole,
                    target,
                    input,
                    c
                ) is not { Input: { Left: Expr.Call z, Right: var end } } single
                || !MatchesVariables(x.Arguments, a) || !MatchesVariables(y.Arguments, b) || !MatchesVariables(z.Arguments, c)
                || !TryResolveOrdinaryCallTarget(x, out _) || !TryResolveOrdinaryCallTarget(y, out _) || !TryResolveOrdinaryCallTarget(z, out _)
                || ReadFoldedSeparator(join) is not { } prefix || !TryFoldSourceConstant(end, out var suffix))
            {
                return false;
            }

            int enter = Label();
            int shorter = Label();
            int fallback = Label();
            int malformedPair = Label();
            int malformedSingle = Label();
            owner.EmitNilTest(XRegisterTag, 0, enter);
            ReturnOriginal();
            Mark(enter);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(token, 1);
            var at = EmitBranchCall(split, location);
            owner.EmitNonemptyList(0, fallback);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(0, shorter);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, fallback);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(x, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(y, at);
            EmitFoldedSeparator(prefix);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            EmitConvertedRecord(
                full,
                1,
                malformedPair,
                at
            );
            Mark(shorter);
            owner.EmitNilTest(XRegisterTag, 0, fallback);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(z, location);
            owner.EmitConstant(suffix, 1);
            EmitConvertedRecord(
                single,
                1,
                malformedSingle,
                at
            );
            Mark(fallback);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(2);
            EmitConvertedFailure(full.Update, malformedPair, 1);
            EmitConvertedFailure(single.Update, malformedSingle, 1);

            return true;

            void ReturnOriginal()
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
