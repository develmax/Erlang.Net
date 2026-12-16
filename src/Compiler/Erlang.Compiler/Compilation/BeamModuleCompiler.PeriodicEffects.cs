using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionaryMemberProbe(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal slot] } read, Expr.Variable key]
                            } probe,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List
                                {
                                    Tail: null, Items: [
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable repeated, Erlang.Pattern.Literal marker] }]
                                }],
                                Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                            },
                            { Guard: null, Patterns: [var any], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } }]
                        }
                    }]
                || IsWildcard(input) || !IsWildcard(any) || input.Name != key.Name || repeated.Name != key.Name
                || !owner.ResolvesErlangBif(read) || !TryResolveOrdinaryCallTarget(probe, out _))
                return false;

            bool atom = HasIncomingAtom(function, 0) || HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                site.Arguments[0] is Expr.Variable name && caller.Clauses.Any(row =>
                {
                    if (!HasUnshadowedInvocation(row, site) || row.Body is not Expr.Sequence sequence)
                        return false;

                    foreach (var step in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(step).Any(node => ReferenceEquals(node, site)))
                            break;

                        if (step is Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                                {
                                    Function: AutoImportNames.ListToAtom, Arguments: [_]
                                } convert
                            }
                            && bound.Name == name.Name && !IsWildcard(bound) && owner.ResolvesErlangBif(convert))
                            return true;
                    }

                    return false;
                })
            );

            int miss = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitDictionaryLookup(0, slot.Value);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(probe, location);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(1, 2, miss);
            owner.EmitTuplePart(1, 1, 2);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(marker.Value);
            EmitProjectionTest(IsNil, 0, miss);
            owner.EmitTuplePart(1, 0, 0);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            if (atom)
                owner.EmitTypedRegister(0, AtomTypeBits, registerTag: YRegisterTag);
            else
                owner.Operand(YRegisterTag, 0);

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPeriodicEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call
                                {
                                    Arguments: [
                        Expr.Literal updateKey, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Literal { Value: Integer offset },
                                        Right: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal cursor] } read
                                    } sum]
                                } update
                            },
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple triple, Value: Expr.Call
                                {
                                    Function: AutoImportNames.Get,
                                    Arguments: [Expr.Literal instructions]
                                } target
                            } match,
                    Expr.Case
                            {
                                Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal interval] } period, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal skip], Body: Expr.Literal },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable divisor], Body: Expr.Case
                                    {
                                        Value: Expr.Binary { Operator: ErlangOperators.Remainder, Left: Expr.Variable old, Right: Expr.Variable step } remainder,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Literal phase], Body: Expr.Call
                                            {
                                                Arguments: [
                                    Expr.Literal label, Expr.List { Items: [Expr.Variable value], Tail: null }]
                                            } report
                                        },
                                        { Guard: null, Patterns: [var wildcard], Body: Expr.Literal }]
                                    }
                                }]
                            },
                    Expr.Call tail]
                        }
                    }]
                || !DistinctBindings(saved, divisor) || !IsWildcard(wildcard) || old.Name != saved.Name || value.Name != saved.Name
                || step.Name != divisor.Name || !IndependentVariables(triple.Items, saved, divisor)
                || triple.Items.Count >= FirstReservedXRegister || triple.Items.Count == 0
                || !DistinctBindings(triple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(tail.Arguments, triple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !owner.ResolvesErlangBif(read) || !owner.ResolvesErlangBif(target) || !owner.ResolvesErlangBif(period)
                || !TryResolveOrdinaryCallTarget(update, out _) || !TryResolveOrdinaryCallTarget(report, out _)
                || !TryResolveOrdinaryCallTarget(tail, out _) && !(tail is { Function: AutoImportNames.Apply, Arguments.Count: 3 }
                    && owner.ResolvesErlangBif(tail)))
                return false;

            int ready = Label();
            int bad = Label();
            var at = location;
            owner.EmitDictionaryLookup(0, cursor.Value);
            owner.EmitArithmeticLine(sum.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, sum.Operator, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(updateKey.Value, 0);
            at = EmitBranchCall(update, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(instructions.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, bad);
            owner.Operand(YRegisterTag, 0);
            owner.Op(TestArity, LabelTag, bad);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, triple.Items.Count);
            owner.EmitDictionaryLookup(1, interval.Value);
            owner.Op(ExactNotEqualTest, LabelTag, ready);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(skip.Value);
            owner.EmitArithmeticLine(remainder.SourceLine, ref at);
            owner.GcArithmetic(
                GcBifTwo,
                remainder.Operator,
                2,
                1,
                (XRegisterTag, 0, 0),
                (XRegisterTag, 1, 0)
            );
            owner.Op(ExactEqualTest, LabelTag, ready);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(phase.Value);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 1);
            owner.EmitConstant(label.Value, 0);
            EmitBranchCall(report, at);
            Mark(ready);
            for (int i = 0; i < triple.Items.Count; i++)
                EmitSavedRecordField(0, i, i);

            EmitProtectedProjectionTail(tail, 1, location);
            Mark(bad);
            owner.EmitLine(match.SourceLine == 0 ? CallLocation(target, location) : new(match.PreprocessorFile, match.SourceLine));
            owner.Op(BadMatch, YRegisterTag, 0);

            return true;
        }
    }
}
