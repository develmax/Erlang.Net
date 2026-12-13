using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitListPredicates(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call call,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable subject } field, Right: Expr.Literal { Value: Atom expected }
                            },
                            Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                        },
                        { Patterns: [var any], Guard: null, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } no }]
                    }
                }]
                && IsWildcard(any) && DistinctBindings(input, value) && value.Name == subject.Name && MatchesVariables(call.Arguments, input)
                && TryResolveOrdinaryCallTarget(call, out _))
            {
                int skip = Label();
                EmitFrameAllocation(1, 0);
                EmitBranchCall(call, location);
                owner.EmitCatchTagTest(0, tag.Name, skip);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitRecordTest(
                    skip,
                    XRegisterTag,
                    0,
                    Term.A(field.Name),
                    field.Arity
                );
                owner.EmitTuplePart(0, field.Index, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn();
                Mark(skip);
                owner.EmitConstant(no.Value, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable other],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Call
                        {
                            Module: ListModuleNames.Module,
                            DynamicRemote: false, Function: ListModuleNames.Member, Arguments: [Expr.Literal key, Expr.Variable source]
                        } member,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactNotEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable compared, Right: var nil
                        } op
                    }
                }]
                && DistinctBindings(list, other) && list.Name == source.Name && other.Name == compared.Name && IsNilExpression(nil))
            {
                int absent = Label();
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(key.Value, 0);
                EmitBranchCall(member, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, op.Operator, 2));
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(absent);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable acc],
                    Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Call head] } check,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable next,
                        Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call transform, Right: Expr.Variable previous } append]
                    } first
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var empty], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable existing],
                    Body: Expr.Call { Module: null, DynamicRemote: false } second
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable h], Tail: Erlang.Pattern.Variable t }, Erlang.Pattern.Variable a],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable newTail,
                        Expr.List { Items: [Expr.Variable newHead], Tail: Expr.Variable old }]
                    } third
                },
                { Guard: null, Patterns: [var end, Erlang.Pattern.Variable last], Body: Expr.Call finish }]
                || !DistinctBindings(item, rest, acc) || !DistinctBindings(tail, existing) || !DistinctBindings(h, t, a)
                || !IsUnaryBif(head, AutoImportNames.Hd, item) || !owner.ResolvesErlangBif(check) || !IsEmptyListPattern(empty)
                || !IsEmptyListPattern(end) || IsWildcard(last) || !MatchesVariables(finish.Arguments, last)
                || !MatchesVariables(transform.Arguments, item) || !MatchesVariables(second.Arguments, tail, existing)
                || rest.Name != next.Name || acc.Name != previous.Name || t.Name != newTail.Name || h.Name != newHead.Name || a.Name != old.Name
                || first.Function != function.Name || second.Function != function.Name || third.Function != function.Name
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || !TryResolveOrdinaryCallTarget(transform, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            int single = Label();
            int keep = Label();
            int stop = Label();
            owner.EmitNonemptyList(0, stop);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(BifOne, LabelTag, single);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, head.Function, 1));
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsList, LabelTag, single);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(transform, location);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 2);
            Mark(single);
            owner.Op(IsNil, LabelTag, keep);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(second, location);
            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 1, 1);
            EmitPreparedTail(third, location);
            Mark(stop);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(finish, location);

            return true;
        }
    }
}
