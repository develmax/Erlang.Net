using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DictionaryTransition(
            Expr.Case Decision,
            Expr.Call Lookup,
            Expr.Call Store,
            Expr.Binary Arithmetic,
            Integer Delta,
            Atom Absent,
            Term Done,
            Expr.Call? Initialize,
            Term Other
        );

        // Keep get/1 separate from erase/1. A failed test after erase/1 has
        // already changed the dictionary. Its arithmetic may still raise.
        private DictionaryTransition? ReadDictionaryTransition(Expr body, Erlang.Pattern.Variable key)
        {
            if (body is Expr.Sequence
                {
                    Items: [Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get } get, Clauses: [
                        { Patterns: [Erlang.Pattern.Variable n], Guard: { } guard, Body: Expr.Call put },
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Guard: null,
                            Body: Expr.Call { Arguments: [_, var seed] } initialize
                        }]
                    } decision, Expr.Literal result]
                }
                && IsUnaryBif(get, AutoImportNames.Get, key) && DistinctBindings(key, n)
                && IsUnaryBif(guard, AutoImportNames.IsInteger, n)
                && IsStore(put) && IsStore(initialize) && TryFoldSourceConstant(seed, out var constant)
                && ReadChange(put, n) is { } change)
            {
                return new(
                    decision,
                    get,
                    put,
                    change.Arithmetic,
                    change.Delta,
                    absent,
                    result.Value,
                    initialize,
                    constant
                );
            }

            if (body is Expr.Case
                {
                    Value: Expr.Call { Function: AutoImportNames.Erase } erase,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom empty }], Body: Expr.Literal done },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer limit }], Body: Expr.Literal same },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable count], Body: Expr.Sequence
                        {
                            Items: [Expr.Call update, Expr.Literal final]
                        }
                    }]
                } choice
                && IsUnaryBif(erase, AutoImportNames.Erase, key) && DistinctBindings(key, count)
                && done.Value.Equals(same.Value) && IsStore(update) && ReadChange(update, count) is { } step
                && done.Value.Equals(final.Value))
            {
                return new(
                    choice,
                    erase,
                    update,
                    step.Arithmetic,
                    step.Delta,
                    empty,
                    done.Value,
                    null,
                    limit
                );
            }

            return null;

            bool IsStore(Expr.Call call) =>
                call is { Function: AutoImportNames.Put, Arguments: [Expr.Variable saved, _] }
                    && key.Name == saved.Name && owner.ResolvesErlangBif(call);

            static (Expr.Binary Arithmetic, Integer Delta)? ReadChange(Expr.Call call, Erlang.Pattern.Variable counter) =>
                call.Arguments[1] is Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                    Left: Expr.Variable current, Right: Expr.Literal { Value: Integer delta }
                } arithmetic
                    && counter.Name == current.Name ? (arithmetic, delta) : null;
        }

        // Both variants normalize a binary to a tagged tuple. A measured
        // threshold and the constructed field share one byte_size/1, only
        // after the binary guard and with a non-returning rejection arm.
        private bool TryEmitMeasuredRecordRetry(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [var shape], Body: var body },
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable binary], Body: var source }]
                || ReadEventRecord(shape) is not { Alias: { } key, Fields.Count: 0, Count: 3 } record
                || IsWildcard(binary) || !IsUnaryBif(guard, AutoImportNames.IsBinary, binary)
                || ReadDictionaryTransition(body, key) is not { } action)
            {
                return false;
            }

            EntryCall? rejected = null;
            long lower = 0;
            Expr.Call? tested = null;
            if (source is Expr.Sequence
                {
                    Items: [Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Call size, Right: var bound
                        }
                    } choice, var retry]
                })
            {
                if (!IsUnaryBif(size, AutoImportNames.ByteSize, binary) || !ReadBound(bound, out long limit)
                    || limit < 0 || limit >= OtpSizeUpperBound || !ReadBooleanBranches(choice, out var yes, out var no)
                    || yes is not Expr.Literal || no is not Expr.Call { Function: AutoImportNames.Error, Arguments.Count: 1 } error
                    || !owner.ResolvesErlangBif(error) || ReadEntryCall(error, [], allowControlTransfer: true) is not { } stop)
                {
                    return false;
                }

                lower = limit + 1;
                rejected = stop;
                tested = size;
                source = retry;
            }

            if (source is not Expr.Call { Arguments: [var construction] } call || call.Function != function.Name
                || !HasOrdinaryClosedTryTarget(call) || ReadProviderTuple(construction) is not
                {
                    Items: [Expr.Literal tag, Expr.Variable input, Expr.Call measure]
                }
                || !record.Tag.Equals(tag.Value) || input.Name != binary.Name
                || !IsUnaryBif(measure, AutoImportNames.ByteSize, binary))
            {
                return false;
            }

            int next = Label();
            int done = Label();
            int modify = action.Initialize is null ? Label() : 0;
            int alternate = Label();
            int shortInput = rejected is null ? 0 : Label();
            int unexpected = action.Initialize is null ? 0 : Label();
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                alternate
            );
            if (action.Initialize is { } initialize)
            {
                EmitFrameAllocation(1, 0);
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, 1);
                EmitProjectionTest(IsInteger, 1, next);
                Store(1, location);
                JumpTo(done);
                Mark(next);
                EmitColumnComparison(1, action.Absent, unexpected);
                owner.EmitConstant(action.Other, 1);
                EmitBranchCall(initialize with
                {
                    Module = ErlangModuleNames.Module
                }, location);
                Mark(done);
                owner.EmitConstant(action.Done, 0);
                owner.EmitFrameReturn();
            }
            else
            {
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                var at = EmitBranchCall(action.Lookup with
                {
                    Module = ErlangModuleNames.Module
                }, location);
                EmitProjectionTest(IsAtom, 0, next);
                owner.Op(ExactEqualTest, LabelTag, modify);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(action.Absent);
                JumpTo(done);
                Mark(next);
                EmitColumnComparison(0, action.Other, modify);
                Mark(done);
                owner.EmitConstant(action.Done, 0);
                owner.EmitFrameReturn(1);
                Mark(modify);
                Store(0, at);
                owner.EmitConstant(action.Done, 0);
                owner.EmitFrameReturn();
            }

            Mark(alternate);
            EmitProjectionTest(IsBinary, 0, failure);
            owner.EmitCallLine(tested ?? measure, location);
            EmitSizeInstruction(measure.Function, 0, 1);
            owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.Operand(XRegisterTag, 1);
            if (rejected is not null)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, shortInput);
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    0,
                    OtpSizeUpperBound
                );
                owner.LiteralOperand(Term.I(lower));
            }
            EmitOwnedRecordHeap(record.Count + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, record.Count);
            owner.LiteralOperand(record.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(call, location);
            if (rejected is not null)
            {
                Mark(shortInput);
                EmitRegisterTailCall(rejected);
            }
            if (unexpected != 0)
            {
                EmitBinaryCaseFailure(action.Decision, unexpected, 1);
            }

            return true;

            void Store(int value, BeamSourceLocation at)
            {
                owner.EmitArithmeticLine(action.Arithmetic.SourceLine, ref at);
                EmitCheckedArithmetic(action.Arithmetic.Operator, value + 1);
                if (action.Initialize is not null)
                {
                    owner.EmitTypedRegister(value, IntegerTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, value);
                }
                owner.LiteralOperand(action.Delta);
                owner.Operand(XRegisterTag, 1);
                if (action.Initialize is null)
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 0);
                }
                EmitBranchCall(action.Store with
                {
                    Module = ErlangModuleNames.Module
                }, at);
            }
        }
    }
}
