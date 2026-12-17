using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedKeyFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity is not (2 or 3) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable state, ..],
                    Body: Expr.If
                    {
                        Clauses: [
                        { Guard: Expr.Call check, Body: var atom },
                        { Guard: var bound, Body: var tuple },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var other }]
                    }
                } row,
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable accumulator, ..] } done]
                || !IsEmptyListPattern(empty) || !DistinctBindings(item, tail, state)
                || !IsTypeCheck(check, AutoImportNames.IsAtom, item.Name) || !IsTupleKeySize(bound, item.Name)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            bool collect = function.Arity == 3;
            Erlang.Pattern.Variable? rest = null;
            if (collect)
            {
                if (!owner.CoreMapCallsEnabled || row.Patterns[2] is not Erlang.Pattern.Variable saved
                    || !DistinctBindings(
                        item,
                        tail,
                        state,
                        saved
                    )
                    || done.Patterns[2] is not Erlang.Pattern.Variable skipped || !DistinctBindings(accumulator, skipped)
                    || done.Body is not Expr.Tuple returned || !MatchesVariables(returned.Items, accumulator, skipped)
                    || !HasStructuralMapArgument(function, 1))
                {
                    return false;
                }

                rest = saved;
            }
            else if (IsWildcard(accumulator) || done.Body is not Expr.Variable result || result.Name != accumulator.Name)
            {
                return false;
            }

            if (!IsSkipped(other) || ReadAction(atom, false) is not { } primary || ReadAction(tuple, true) is not { } secondary)
            {
                return false;
            }

            // The key is either the head or its first component. The
            // residual list still needs the complete head after a miss.
            int head = function.Arity;
            int next = Label();
            int bypass = Label();
            int finish = Label();
            int target = owner.LocalCallTarget(function.Name, function.Arity, entry);
            EmitProjectList(
                0,
                head,
                0,
                finish
            );
            EmitProjectionTest(IsAtom, head, next);
            EmitAction(primary.Apply, head, location);
            Mark(next);
            EmitTupleKeySize(head, head + 1, bypass);
            var extract = secondary.Read!;
            owner.EmitCallLine(extract, location);
            int projected = collect ? head + 1 : head;
            EmitFirstTupleKey(head, projected, 0);
            EmitAction(secondary.Apply, projected, CallLocation(extract, location));
            Mark(bypass);
            if (collect)
            {
                EmitOwnedRecordHeap(ConsHeapWords, head + 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, head), 2, 2);
            }

            EmitTailLocal(target, function.Arity, null);
            Mark(finish);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (collect)
            {
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            owner.instructions.WriteByte(Return);

            return true;

            bool IsLoop(Expr.Call call) => call is { Module: null, DynamicRemote: false }
                && call.Function == function.Name && call.Arguments.Count == function.Arity
                && call.Arguments[0] is Expr.Variable work && work.Name == tail.Name;

            bool IsSkipped(Expr body) => body is Expr.Call loop && IsLoop(loop)
                && loop.Arguments[1] is Expr.Variable same && same.Name == state.Name
                && (rest is null || loop.Arguments[2] is Expr.List { Items: [Expr.Variable value], Tail: Expr.Variable older }
                    && value.Name == item.Name && older.Name == rest.Name);

            (Expr.Call Apply, Expr.Call? Read)? ReadAction(Expr body, bool projection)
            {
                var key = item;
                Expr.Call? read = null;
                if (rest is not null)
                {
                    if (projection)
                    {
                        if (body is not Expr.Sequence
                            {
                                Items: [Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call get }, var branch]
                            } || !DistinctBindings(
                                item,
                                tail,
                                state,
                                rest,
                                binding
                            ) || !IsFirstTupleKey(get, item.Name))
                        {
                            return null;
                        }

                        key = binding;
                        read = get;
                        body = branch;
                    }

                    if (body is not Expr.Case
                        {
                            Value: Expr.Call { Function: ErlangModuleNames.IsMapKey, DynamicRemote: false } member
                        } decision
                        || !owner.ResolvesErlangBif(member) || !MatchesVariables(member.Arguments, key, state)
                        || !ReadBooleanBranches(decision, out var yes, out var no) || !IsSkipped(no))
                    {
                        return null;
                    }

                    body = yes;
                }

                if (body is not Expr.Call recur || !IsLoop(recur)
                    || recur.Arguments[1] is not Expr.Call action || !BindActionCall(ref action))
                {
                    return null;
                }

                if (rest is not null)
                {
                    if (recur.Arguments[2] is not Expr.Variable unchanged || unchanged.Name != rest.Name
                        || !MatchesVariables(
                            action.Arguments,
                            key,
                            item,
                            state
                        ))
                    {
                        return null;
                    }
                }
                else if (projection)
                {
                    if (action.Arguments is not [Expr.Call get, Expr.Variable basis]
                        || !IsFirstTupleKey(get, item.Name) || basis.Name != state.Name)
                    {
                        return null;
                    }

                    read = get;
                }
                else if (!MatchesVariables(action.Arguments, item, state))
                {
                    return null;
                }

                return (action, read);
            }

            void EmitAction(Expr.Call action, int key, BeamSourceLocation at)
            {
                if (collect)
                {
                    owner.Op(HasMapFields, LabelTag, bypass);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(XRegisterTag, key);
                }

                int frame = function.Arity - 1;
                EmitFrameAllocation(key + 1, frame);
                SaveOutgoingX(0, 0);
                if (collect)
                {
                    SaveOutgoingX(2, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        head,
                        XRegisterTag,
                        1
                    );
                }

                owner.MoveToX0(XRegisterTag, key);
                EmitBranchCall(action, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                if (collect)
                {
                    ReloadOutgoingY(1, 2);
                }

                ReloadOutgoingY(0, 0);
                EmitTailLocal(target, function.Arity, frame);
            }
        }
    }
}
