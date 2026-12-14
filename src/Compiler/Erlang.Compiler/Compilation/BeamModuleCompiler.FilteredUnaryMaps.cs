using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsFilteredUnaryMap(FunctionDefinition function, out Expr.Call apply)
        {
            apply = null!;
            if (function.Arity != 1 || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }], Guard: { } test,
                    Body: Expr.List { Items: [Expr.Call call], Tail: Expr.Call next }
                },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable skip], Tail: Erlang.Pattern.Variable rejected }], Body: Expr.Call retry },
                { Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call invalid }]
                || !IsWildcard(skip) || !DistinctBindings(item, rest) || !IsEmptyListPattern(nil)
                || !IsDirectStateBif(test, AutoImportNames.IsList, item.Name)
                || !MatchesVariables(call.Arguments, item) || !TryResolveOrdinaryCallTarget(call, out _)
                || !Recur(next, rest) || !Recur(retry, rejected) || invalid is not
                {
                    Module: ErlangModuleNames.Module, Function: ErlangModuleNames.Error,
                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable] }]
                })
                return false;
            apply = call;

            return true;

            bool Recur(Expr.Call call, Erlang.Pattern.Variable tail) => !call.DynamicRemote && call.Module is null
                && call.Function == function.Name && MatchesVariables(call.Arguments, tail);
        }

        private bool TryEmitFilteredUnaryMap(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !IsFilteredUnaryMap(function, out var apply)
                || !entries.TryGetValue((function.Name, 1), out int entry))
                return false;

            int reject = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsList, LabelTag, reject);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(apply, location);
            owner.EmitMappingResult(entry, at == location ? null : location);
            Mark(reject);
            EmitTailLocal(entry, 1, null);
            EmitRecursiveListMappingEnd(function, end);

            return true;
        }

        private bool TryEmitLengthLimitedCatch(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable arg], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var list,
                        Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: var length, Right: Expr.Literal { Value: Integer max } }
                    },
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call convert }, Clauses: [
                        { Patterns: [Erlang.Pattern.Variable result], Guard: Expr.Call check, Body: Expr.Variable success },
                        { Patterns: [Erlang.Pattern.Variable any], Guard: null, Body: Expr.Variable fallback }]
                    }
                },
                { Patterns: [Erlang.Pattern.Variable other], Guard: { } guard, Body: Expr.Variable pass }]
                || !DistinctBindings(arg, result) || !IsWildcard(any) || result.Name != success.Name || arg.Name != fallback.Name
                || pass.Name != other.Name || !IsDirectStateBif(list, AutoImportNames.IsList, arg.Name)
                || !IsDirectStateBif(guard, AutoImportNames.IsList, other.Name)
                || !IsDirectStateBif(length, AutoImportNames.Length, arg.Name)
                || !MatchesVariables(convert.Arguments, arg) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !IsDirectStateBif(check, check.Function, result.Name) || TypeGuardOpcode(check) is not (> 0 and var test)
                || !HasOnlyLocalCalls(function, 1, (caller, call) => IsFilteredUnaryMap(caller, out var map) && ReferenceEquals(map, call)))
                return false;

            int handler = Label();
            int restore = Label();
            int keep = Label();
            owner.Op(GcBifOne, LabelTag, keep);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, keep);
            owner.LiteralOperand(max);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            EmitFrameAllocation(1, 2);
            SaveOutgoingX(0, 0);
            EnterCatch(1, handler);
            EmitBranchCall(convert, location);
            EndCatch(1, handler);
            owner.Op(test, LabelTag, restore);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(restore);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(keep);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitProtectedListRetry(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call first }, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable ignored] }],
                            Body: Expr.Call { Arguments: [Expr.Call second] } failed
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Call success }]
                    }
                }]
                || !DistinctBindings(input, result) || !IsWildcard(ignored)
                || !MatchesVariables(success.Arguments, result) || !TryResolveOrdinaryCallTarget(success, out _)
                || !TryResolveOrdinaryCallTarget(failed, out _) || Read(first, input) is not { } initial
                || Read(second, input) is not { } alternate)
                return false;

            int done = Label();
            int ok = Label();
            EmitFrameAllocation(1, 2, ConsHeapWords);
            SaveOutgoingX(0, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            EnterCatch(1, done);
            owner.EmitConstant(initial, 0);
            EmitBranchCall(first, location);
            EndCatch(1, done);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                ok
            );
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(alternate, 0);
            var at = EmitBranchCall(second, location);
            EmitBranchTail(failed, 0, at);
            Mark(ok);
            EmitBranchTail(success, 2, location);

            return true;

            Term? Read(Expr.Call call, Erlang.Pattern.Variable arg) =>
                call.Arguments is [Expr.Literal option, Expr.List { Items: [Expr.Variable field], Tail: null }]
                && field.Name == arg.Name && TryResolveOrdinaryCallTarget(call, out _) ? option.Value : null;
        }
    }
}
