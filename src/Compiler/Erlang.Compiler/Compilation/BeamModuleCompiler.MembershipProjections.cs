using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MembershipProjection(Expr.Call Convert, Expr.Call Test, Term? Suffix);

        // A captured accumulator and the empty list are both valid list tails.
        // Only a total Boolean result on successful member/2 calls permits
        // omitting the case_end edge, never a similarly named local call.
        private MembershipProjection? ReadMembershipProjection(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable keys,
            Erlang.Pattern.Variable? accumulator
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable found, Value: Expr.Call convert },
                        Expr.Case { Value: Expr.Call probe } choice
                    ]
                }
                || !DistinctBindings(input, keys, found) || !BindActionCall(ref convert)
                || !BindActionCall(ref probe) || probe is not { Module: ListModuleNames.Module, Function: ListModuleNames.Member }
                || !MatchesVariables(probe.Arguments, [found, keys]) || !ReadBooleanBranches(choice, out var yes, out var no)
                || no is not Expr.List { Items: [Expr.Variable item] } list || item.Name != found.Name)
            {
                return null;
            }

            if (accumulator is not null)
            {
                return DistinctBindings(
                    input,
                    keys,
                    found,
                    accumulator
                ) && MatchesVariables(convert.Arguments, [input])
                    && yes is Expr.Variable saved && saved.Name == accumulator.Name
                    && list.Tail is Expr.Variable tail && tail.Name == accumulator.Name
                    ? new(convert, probe, null) : null;
            }

            return convert.Arguments is [Expr.Variable original, var value] && original.Name == input.Name
                && TryFoldSourceConstant(value, out var suffix) && TryFoldSourceConstant(yes, out var nil) && nil is Nil
                && list.Tail is null ? new(convert, probe, suffix) : null;
        }

        private void EmitMembershipProjection(MembershipProjection plan, int absent, BeamSourceLocation previous)
        {
            var at = EmitBranchCall(plan.Convert, previous);
            bool keep = plan.Suffix is null;
            if (keep)
            {
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
            }
            else
            {
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(0, 1);
                ClearDetailSlots(0);
            }

            EmitBranchCall(plan.Test, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);
            if (keep)
            {
                ReloadOutgoingY(0, 0);
            }
            else
            {
                owner.EmitConstant(Nil.Value, 0);
            }

            owner.EmitFrameReturn(2);
            Mark(absent);
            if (keep)
            {
                EmitRetainedListCons(1, 0, 0);
            }
            else
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                EmitWindowSingleton(YRegisterTag, 1, 0);
            }

            owner.EmitFrameReturn(2);
        }

        private bool TryEmitMembershipProjection(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable accumulator, Erlang.Pattern.Variable keys]
                } row]
                || ReadMembershipProjection(
                    row.Body,
                    input,
                    keys,
                    accumulator
                ) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            EmitMembershipProjection(plan, Label(), location);

            return true;
        }

        private bool TryEmitGuardedListProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Arity != 2
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable extra],
                    Guard: { } atomTest, Body: Expr.Call { Arguments: [Expr.Call convert, Expr.Variable other] } recur
                },
                {
                    Patterns: [Erlang.Pattern.Variable sequence, Erlang.Pattern.Variable context],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var listTest,
                        Right: Expr.Unary
                        {
                            Operator: ErlangOperators.Not, Operand: Expr.Call
                            { Function: AutoImportNames.IsInteger, Arguments: [var head] } integer
                        }
                    },
                    Body: Expr.Call { Arguments: [Expr.Call map] } consume
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable subject, Erlang.Pattern.Variable keys],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [var selector, Expr.Variable tested] } check } decision
                }
                ]
                || !DistinctBindings(first, extra) || !IsDirectStateBif(atomTest, AutoImportNames.IsAtom, first.Name)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || other.Name != extra.Name
                || !MatchesVariables(convert.Arguments, [first]) || convert.DynamicRemote
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                    && !(convert.Function == AutoImportNames.AtomToList && module == ErlangModuleNames.Module)
                || !DistinctBindings(sequence, context) || !IsDirectStateBif(listTest, AutoImportNames.IsList, sequence.Name)
                || !owner.ResolvesErlangBif(integer) || !IsDirectStateBif(head, AutoImportNames.Hd, sequence.Name)
                || !MatchesVariables(map.Arguments, [sequence, context]) || !HasOrdinaryClosedTryTarget(map)
                || !BindActionCall(ref consume) || !DistinctBindings(subject, keys)
                || !BindActionCall(ref check) || check is not { Module: ListModuleNames.Module, Function: ListModuleNames.Member }
                || !TryFoldSourceConstant(selector, out var literal) || tested.Name != subject.Name
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun
                        { SelfName: null, Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable acc] } row] } closure
                    },
                        Expr.Call
                    {
                        Arguments: [Expr.Variable callback, var seed, Expr.Call
                        {
                            Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable source, Right: var ending } append]
                        } produce]
                    } fold
                    ]
                }
                || !DistinctBindings(binding, subject, keys) || callback.Name != binding.Name || source.Name != subject.Name
                || ReadMembershipProjection(
                    row.Body,
                    item,
                    keys,
                    acc
                ) is null
                || !TryFoldSourceConstant(seed, out var initial) || !TryFoldSourceConstant(ending, out var suffix)
                || !BindActionCall(ref fold) || !BindActionCall(ref produce)
                || ReadMembershipProjection(
                    no,
                    subject,
                    keys,
                    null
                ) is not { } fallback)
            {
                return false;
            }

            int test = Label();
            int mapped = Label();
            int otherInput = Label();
            int single = Label();
            int absent = Label();
            EmitProjectionTest(IsAtom, 0, test);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(convert with
            {
                Module = module
            }, location);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(recur, 1, at);

            // hd/1 can fail on []. Guard failure selects the next clause,
            // whereas a non-integer head selects the mapping branch.
            Mark(test);
            EmitProjectionTest(IsList, 0, otherInput);
            owner.Op(BifOne, LabelTag, otherInput);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 2);
            EmitProjectionTest(IsInteger, 2, mapped);
            JumpTo(otherInput);
            Mark(mapped);
            EmitFrameAllocation(2, 0);
            at = EmitBranchCall(map, owner.lastEmittedLine);
            EmitProtectedProjectionTail(consume, 0, at);

            Mark(otherInput);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(literal, 0);
            at = EmitBranchCall(check, owner.lastEmittedLine);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, single);
            owner.EmitClosureAllocation(1, 0, 1);
            var saved = variables;
            variables = new(StringComparer.Ordinal)
            {
                [keys.Name] = 0
            };
            EmitGeneralClosure(closure, heapChecked: true, destinationTag: YRegisterTag);
            variables = saved;
            LoadSource(suffix);
            var end = EmitBranchCall(FoldAppendCall(append), at);
            end = EmitBranchCall(produce, end);
            owner.EmitConstant(initial, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(fold, 2, end);

            Mark(single);
            LoadSource(fallback.Suffix!);
            EmitMembershipProjection(fallback, absent, at);

            return true;

            void LoadSource(Term value)
            {
                owner.EmitConstant(value, 1);
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
            }
        }
    }
}
