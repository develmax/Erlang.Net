using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSizeGuardedCall(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: Expr.Binary
                    {
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.ByteSize or AutoImportNames.BitSize,
                            DynamicRemote: false, Arguments: [Expr.Variable value]
                        } measure
                    } comparison
                } row, var fallback]
                || !HasUnconditionalParameters(row) || !owner.ResolvesErlangBif(measure))
            {
                return false;
            }

            int source = FindParameterIndex(row, value.Name);
            if (source < 0 || function.Arity >= BeamOperandParameters.MaximumRegister)
            {
                return false;
            }

            // Both size BIFs use the failure edge. Their GC live sets
            // include the original call arguments plus earlier results.
            if (comparison is
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                    Right: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable second] } other
                } && other.Function == measure.Function && owner.ResolvesErlangBif(other)
                && FindParameterIndex(row, second.Name) is var right && right >= 0 && right != source
                && row.Body is Expr.Call { Module: not null } call && TryResolveOrdinaryCallTarget(call, out _)
                && MatchesVariables(call.Arguments, row.Patterns.Cast<Pattern.Variable>().ToArray())
                && fallback.Guard is null && fallback.Patterns.All(p => IsWildcard(p))
                && TryFoldSourceConstant(fallback.Body, out var rejected))
            {
                int next = Label();
                int firstSize = function.Arity;
                int secondSize = firstSize + 1;
                Size(source, firstSize, next);
                Size(right, secondSize, next);
                owner.Op(ExactEqualTest, LabelTag, next);
                SizeOperand(firstSize);
                SizeOperand(secondSize);
                owner.EmitCallLine(call, location);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, call.Arguments.Count);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module, call.Function, call.Arguments.Count));
                Mark(next);
                owner.EmitLiteralReturn(rejected);

                return true;
            }

            if (row.Patterns is not [Pattern.Variable input]
                || comparison is not { Operator: ErlangOperators.LessOrEqual, Right: Expr.Literal { Value: Integer limit } }
                || measure.Function != AutoImportNames.ByteSize
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable bound, Value: Expr.Call
                        { Module: not null, Arguments: [Expr.Literal prefix, Expr.Variable argument] } decode
                    },
                    Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable record } selector, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom key }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable same } payload]
                            } consumer
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable reason],
                            Body: Expr.Tuple { Items: [Expr.Literal error, Expr.Variable returned] }
                        }
                    ]
                    }
                ]
                }
                || !DistinctBindings(input, bound, reason) || argument.Name != input.Name
                || !TryResolveOrdinaryCallTarget(decode, out _) || record.Name != bound.Name || same.Name != bound.Name
                || selector.Name != payload.Name || selector.Arity != payload.Arity || selector.Index == payload.Index
                || returned.Name != reason.Name || !entries.TryGetValue((consumer.Function, 1), out int entry)
                || fallback is not
                {
                    Patterns: [Pattern.Variable large],
                    Guard: Expr.Call { Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable tested] } binary,
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal outer, Expr.Tuple
                        {
                            Items: [Expr.Literal inner,
                        Expr.Call { Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable last] } repeated]
                        }]
                    }
                }
                || IsWildcard(large) || large.Name != tested.Name || last.Name != large.Name
                || !owner.ResolvesErlangBif(binary) || !owner.ResolvesErlangBif(repeated))
            {
                return false;
            }

            int invalid = Label();
            int mismatch = Label();
            int recordFailure = Label();
            Size(source, 1, invalid);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.LiteralOperand(limit);
            SizeOperand(1);

            // No argument survives the call. Keep only the continuation
            // pointer and project the second field on the successful edge.
            EmitFrameAllocation(function.Arity, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            owner.EmitCallLine(decode, location);
            Call(decode.Module, decode.Function, decode.Arguments.Count);
            EmitDetailRecordTest(
                0,
                selector.Arity,
                Term.A(selector.Name),
                recordFailure
            );
            owner.EmitTuplePart(0, selector.Index, 1);
            owner.EmitAtomTest(1, key.Name, mismatch);
            owner.EmitTuplePart(0, payload.Index, 0);
            EmitTailLocal(owner.LocalCallTarget(consumer.Function, 1, entry), 1, 0);

            Mark(mismatch);
            EmitOwnedRecordHeap(3, 2);
            Wrap(error.Value, 1);
            owner.EmitFrameReturn(0);

            // Size can fail on a non-bitstring. The second clause has its
            // own binary test and only that proof permits byte alignment.
            Mark(invalid);
            owner.Op(IsBinary, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitStateByteSize(
                repeated,
                0,
                1,
                0
            );
            EmitOwnedRecordHeap(6, 1);
            Wrap(inner.Value, 0);
            Wrap(outer.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(recordFailure);
            owner.EmitLine(new(selector.PreprocessorFile ?? location.File, selector.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;

            void Wrap(Term tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, register);
            }

            void Size(int register, int destination, int next)
            {
                owner.Op(GcBifOne, LabelTag, next);
                owner.Operand(BeamWire.UnsignedTag, destination);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
                owner.Operand(XRegisterTag, register);
                owner.Operand(XRegisterTag, destination);
            }

            void SizeOperand(int register) => owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
        }

        private sealed record ProtectedLengthGuard(
            Expr.Call Measure,
            Atom Category,
            Atom Reason,
            Term Caught,
            Term Rejected
        );

        // is_list also accepts improper cons cells. Retain the protected
        // length operation even when the successful result is ignored.
        private ProtectedLengthGuard? ReadProtectedLengthGuard(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable value], Guard: { } test,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call measure,
                        Clauses: [{ Guard: null, Patterns: [var unused], Body: Expr.Variable kept }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom category },
                            Erlang.Pattern.Literal { Value: Atom reason }, var trace]
                                }], Body: var caught
                            }]
                    }
                },
                { Guard: null, Patterns: [var first, var second], Body: var rejected }]
                || !DistinctBindings(input, value) || kept.Name != value.Name || !IsWildcard(unused)
                || !IsWildcard(first) || !IsWildcard(second) || !IsWildcard(trace)
                || !IsUnaryBif(test, AutoImportNames.IsList, input)
                || !IsUnaryBif(measure, AutoImportNames.Length, input)
                || !TryFoldSourceConstant(caught, out var failure) || !TryFoldSourceConstant(rejected, out var fallback))
            {
                return null;
            }

            return new(
                measure,
                category,
                reason,
                failure,
                fallback
            );
        }

        private bool TryEmitProtectedLengthGuard(FunctionDefinition function)
        {
            if (ReadProtectedLengthGuard(function) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            int rejected = Label();
            EmitProjectionTest(IsList, 0, rejected);
            EmitFrameAllocation(2, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitCallLine(plan.Measure, location);
            EmitMeasuredList(
                0,
                2,
                0,
                0
            );
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                plan.Category.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitAtomTest(1, plan.Reason.Name, propagate);
            owner.EmitConstant(plan.Caught, 0);
            owner.EmitFrameReturn(1);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(rejected);
            owner.EmitConstant(plan.Rejected, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // A wrapper which supplies [] on success and returns atoms on
        // both failure edges yields exactly the atom-or-nil union.
        private bool TryEmitCheckedNilSubstitution(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call call, Clauses: [
                        { Patterns: [var empty], Guard: null, Body: var substitute },
                        { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: Expr.Variable result }]
                    }
                }]
                || !DistinctBindings(input, other) || other.Name != result.Name || !IsEmptyListPattern(empty)
                || !MatchesVariables(call.Arguments, input) || !HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, 1)].Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item],
                        Body: Expr.Call { Arguments: [Expr.Variable source, var fallback] } wrapper
                    }]
                || item.Name != source.Name || IsWildcard(item) || !IsNilExpression(fallback)
                || !HasOrdinaryClosedTryTarget(wrapper)
                || ReadProtectedLengthGuard(localFunctions[(wrapper.Function, 2)]) is not { Caught: Atom, Rejected: Atom }
                || !TryFoldSourceConstant(substitute, out var replacement))
            {
                return false;
            }

            int unchanged = Label();
            EmitFrameAllocation(1, 0);
            EmitBranchCall(call, location);
            owner.Op(IsNil, LabelTag, unchanged);
            owner.EmitTypedRegister(0, AtomTypeBits | (ProperListTypeBits & ~ConsTypeBits));
            owner.EmitConstant(replacement, 0);
            owner.EmitFrameReturn(0);
            Mark(unchanged);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
