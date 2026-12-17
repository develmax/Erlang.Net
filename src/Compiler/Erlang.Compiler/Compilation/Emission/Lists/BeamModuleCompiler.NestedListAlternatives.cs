using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Preserve self() across the second lookup. Only the successful lookup
        // reuses the original result. The tail continuation needs no saved values.
        private bool TryEmitLookupArgumentList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 0 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Body: Expr.Case
                        {
                            Value: Expr.Call probe,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Sequence
                                {
                                    Items: [
                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                                        {
                                            Arguments: [
                                Expr.Literal first, Expr.Literal second, Expr.List
                                            {
                                                Tail: null, Items: [
                                    Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self,
                                    Expr.Call inner]
                                            }]
                                        } create
                                    },
                            Expr.Call tail]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable existing], Body: Expr.Tuple
                                {
                                    Items: [
                            Expr.Literal tag, Expr.Variable prior]
                                }
                            }]
                        }
                    }]
                || IsWildcard(existing) || prior.Name != existing.Name || IsWildcard(bound)
                || !MatchesVariables(tail.Arguments, bound) || !HasOrdinaryClosedTryTarget(tail)
                || !owner.ResolvesErlangBif(self)
                || !TryResolveOrdinaryCallTarget(create, out var createModule)
                || ReadEntryCall(probe, []) is not { } lookup || ReadEntryCall(inner, []) is not { } nested)
            {
                return false;
            }

            int retained = Label();
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            EmitEntryCall(lookup);
            EmitColumnComparison(0, missing.Value, retained);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, 0);
            var previous = CallLocation(probe, location);
            EmitEntryCall(nested, previous);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                2
            );
            owner.EmitConstant(second.Value, 1);
            EmitRangeTrim(1, 0);
            owner.EmitConstant(first.Value, 0);
            var at = EmitBranchCall(create with
            {
                Module = createModule
            }, CallLocation(inner, previous));
            EmitProtectedProjectionTail(tail, 0, at);
            Mark(retained);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private sealed record NestedReport(
            Expr.Call Call,
            Term Marker,
            Expr Payload,
            Term Context
        );

        private NestedReport? ReadNestedReport(Expr expression) =>
            expression is Expr.Call
            {
                Arguments: [
                Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal marker, var reason] }, var context] }]
            } call
            && HasOrdinaryClosedTryTarget(call) && TryFoldSourceConstant(context, out var value)
                ? new(
                    call,
                    marker.Value,
                    reason,
                    value
                )
                : null;

        private BeamSourceLocation EmitNestedReport(
            NestedReport report,
            int register,
            BeamSourceLocation previous,
            int? project = null,
            int trim = 0
        )
        {
            EmitOwnedRecordHeap(6, register + 1);
            if (project is int field)
            {
                owner.EmitTuplePart(register, field, register);
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(report.Marker);
            owner.Operand(XRegisterTag, register);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(report.Context);
            if (trim > 0)
            {
                EmitRangeTrim(trim, 0);
            }

            return EmitBranchCall(report.Call, previous);
        }

        // Retain the original selector in X0 until both list spines have matched.
        // On a nonempty inner list the outer tail is irrelevant. The empty
        // alternative must also prove that the outer list is a singleton.
        private bool TryEmitNestedListAlternative(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 0 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Body: Expr.Case
                        {
                            Value: Expr.Call source,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.List { Tail: null, Items: [var nil] }]
                                }], Body: Expr.Literal emptyResult
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var onAbsent },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal other,
                            Erlang.Pattern.List
                                    {
                                        Tail: { } outer, Items: [Erlang.Pattern.List
                                        {
                                            Tail: { } inner,
                                            Items: [Erlang.Pattern.Variable head]
                                        }]
                                    }]
                                }],
                                Body: Expr.Sequence { Items: [var notify, var failed] }
                            }]
                        } decision
                    }]
                || !IsEmptyListPattern(nil) || !tag.Equals(other.Value) || IsWildcard(head)
                || !IsEffectWildcard(outer) || !IsEffectWildcard(inner)
                || ReadEntryCall(source, []) is not { } lookup
                || ReadNestedReport(notify) is not { Payload: Expr.Call convert } report
                || !MatchesVariables(convert.Arguments, head) || !TryResolveOrdinaryCallTarget(convert, out var module)
                || ReadThrow(failed) is not { } invalidArgument || ReadThrow(onAbsent) is not { } notFound)
            {
                return false;
            }

            int empty = Label();
            int atom = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 0);
            EmitEntryCall(lookup);
            var at = CallLocation(source, location);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, invalid);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNonemptyList(2, empty);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            var converted = EmitBranchCall(convert with
            {
                Module = module
            }, at);
            Throw(invalidArgument, EmitNestedReport(report, 0, converted));
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 2, invalid);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            owner.EmitConstant(emptyResult.Value, 0);
            owner.EmitFrameReturn();
            Mark(atom);
            EmitColumnComparison(0, absent, invalid);
            Throw(notFound, at);
            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;

            void Throw((Expr.Call Call, Atom Value) failure, BeamSourceLocation previous)
            {
                if (ReadStackFreeThrow(failure.Call) is { } raise)
                {
                    owner.EmitConstant(failure.Value, 1);
                    owner.EmitConstant(Nil.Value, 2);
                    owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                    EmitBranchTail(raise, 0, previous);
                }
                else
                {
                    owner.EmitConstant(failure.Value, 0);
                    EmitBranchTail(failure.Call with
                    {
                        Module = ErlangModuleNames.Module
                    }, 0, previous);
                }
            }
        }
    }
}
