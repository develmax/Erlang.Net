using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedSelection(
            Expr.Call Read,
            Term Key,
            Term Prefix,
            bool Exact,
            Expr.Call FromList,
            Expr.Apply Invoke,
            Expr.Call FromFun,
            Expr.Call? Transform,
            Expr.Call Plain,
            Term Skip
        );

        private GuardedSelection? ReadGuardedSelection(
            Expr item,
            FunctionDefinition function,
            Erlang.Pattern.Variable[] inputs
        )
        {
            if (item is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable source, Expr.Literal key, Expr.Variable context]
                    } read, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Call { Function: AutoImportNames.Hd } head, Right: var compared
                        } test,
                        Body: Expr.Call fromList
                    },
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Guard: Expr.Call { Function: AutoImportNames.IsFunction } check, Body: Expr.Call fromFun
                    },
                    { Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Guard: null, Body: Expr.Call plain },
                    { Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Guard: null, Body: Expr.Literal skip }]
                }
                || source.Name != inputs[0].Name || context.Name != inputs[4].Name || !TryFoldSourceConstant(compared, out var prefix)
                || !MatchesVariables(head.Arguments, inputs[1]) || !owner.ResolvesErlangBif(head)
                || !MatchesVariables(check.Arguments, inputs[1]) || !owner.ResolvesErlangBif(check)
                || !localFunctions.TryGetValue((read.Function, 3), out var selector) || owner.IsDeclaredNative((read.Function, 3))
                || !selector.Clauses.All(row => HasBooleanOperatorResult(row.Body))
                || !SameRoute(fromList, key.Value) || !SameRoute(fromFun, key.Value) || !SameRoute(plain, key.Value)
                || fromList.Arguments[1] is not Expr.Call { Function: AutoImportNames.Tl } tail || !owner.ResolvesErlangBif(tail)
                || !MatchesVariables(tail.Arguments, inputs[1]) || fromFun.Arguments[1] is not Expr.Apply
                {
                    Function: Expr.Variable callback, Arguments: [Expr.Literal argument]
                } invoke
                || callback.Name != inputs[1].Name || !argument.Value.Equals(key.Value))
            {
                return null;
            }
            Expr.Call? transform = null;
            if (plain.Arguments[1] is Expr.Call convert && MatchesVariables(convert.Arguments, inputs[1])
                && TryResolveOrdinaryCallTarget(convert, out _))
            {
                transform = convert;
            }
            else if (plain.Arguments[1] is not Expr.Variable value || value.Name != inputs[1].Name)
            {
                return null;
            }

            return new(
                read,
                key.Value,
                prefix,
                test.Operator == ErlangOperators.ExactEqual,
                fromList,
                invoke,
                fromFun,
                transform,
                plain,
                skip.Value
            );

            bool SameRoute(Expr.Call call, Term selected) =>
                call is
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Literal route, _, Expr.Variable a, Expr.Variable b, Expr.Variable c]
                }
                && call.Function == function.Name && route.Value.Equals(selected)
                && a.Name == inputs[2].Name && b.Name == inputs[3].Name && c.Name == inputs[4].Name;
        }

        private void EmitGuardedSelection(GuardedSelection plan, bool initial, bool last)
        {
            int callback = Label();
            int plain = Label();
            int skip = Label();
            if (initial)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(plan.Key, 1);
            }
            else
            {
                owner.EmitConstant(plan.Key, 1);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(4, 0);
            }
            if (last)
            {
                owner.EmitSlotKills([4]);
            }
            var at = EmitBranchCall(plan.Read, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, skip);
            owner.Op(BifOne, LabelTag, callback);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Op(plan.Exact ? ExactEqualTest : NumericEqualTest, LabelTag, callback);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Prefix);
            owner.Op(GetTail, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            Restore(false);
            Route(plan.FromList, at, true);
            Mark(callback);
            owner.Op(IsFunction, LabelTag, plain);
            owner.Operand(YRegisterTag, 3);
            ReloadOutgoingY(3, 1);
            if (last)
            {
                owner.EmitSlotKills([3]);
            }
            owner.EmitConstant(plan.Key, 0);
            var here = at;
            owner.EmitArithmeticLine(plan.Invoke.SourceLine, ref here);
            owner.Op(CallFunTyped, AtomTag, owner.Intern("unsafe"));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTypedRegister(1, FunTypeBits);
            Restore(true);
            Route(plan.FromFun, here, true);
            Mark(plain);
            if (plan.Transform is { } transform)
            {
                ReloadOutgoingY(3, 0);
                if (last)
                {
                    owner.EmitSlotKills([3]);
                }
                at = EmitBranchCall(transform, at);
                Restore(true);
            }
            else
            {
                Restore(false);
                ReloadOutgoingY(3, 1);
            }
            Route(plan.Plain, at, false);
            Mark(skip);
            if (last)
            {
                owner.EmitConstant(plan.Skip, 0);
                owner.EmitFrameReturn(5);
            }

            void Restore(bool computed)
            {
                if (!computed)
                {
                    ReloadOutgoingY(0, 4);
                }
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(2, 2);
                if (computed)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 4);
                }
            }

            void Route(Expr.Call call, BeamSourceLocation prior, bool jump)
            {
                owner.EmitConstant(plan.Key, 0);
                if (last)
                {
                    EmitTailLocal(owner.LocalCallTarget(call.Function, 5, entries[(call.Function, 5)]), 5, 5);
                }
                else
                {
                    EmitBranchCall(call, prior);
                    if (jump)
                    {
                        JumpTo(skip);
                    }
                }
            }
        }

        private bool TryEmitGuardedSelections(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 5
                || function.Clauses is not [
                {
                    Patterns: var formals, Guard: Expr.Call { Function: AutoImportNames.IsInteger } number,
                    Body: Expr.Sequence { Items.Count: >= 2 } chain
                }, _, _, ..,
                {
                    Patterns: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable item, Erlang.Pattern.Variable sender,
                        Erlang.Pattern.Variable recipient, Erlang.Pattern.Variable state],
                    Guard: Expr.Call { Function: AutoImportNames.IsAtom } atom, Body: Expr.Call
                    {
                        Arguments: [Expr.Variable same, Expr.Call projection, Expr.Variable second, Expr.Variable third]
                    } finish
                }]
                || !entries.ContainsKey((function.Name, 5)) || !IndependentVariables(formals) || formals.Any(IsWildcard)
                || !owner.ResolvesErlangBif(number) || !MatchesVariables(number.Arguments, (Erlang.Pattern.Variable)formals[0])
                || !DistinctBindings(
                    kind,
                    item,
                    sender,
                    recipient,
                    state
                ) || !owner.ResolvesErlangBif(atom)
                || !MatchesVariables(atom.Arguments, kind) || !MatchesVariables(
                    projection.Arguments,
                    item,
                    sender,
                    state
                )
                || same.Name != kind.Name || second.Name != recipient.Name || third.Name != state.Name
                || !TryResolveOrdinaryCallTarget(projection, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }
            var inputs = formals.Cast<Erlang.Pattern.Variable>().ToArray();
            var plans = new List<GuardedSelection>();
            foreach (var expression in chain.Items)
            {
                if (ReadGuardedSelection(expression, function, inputs) is not { } plan)
                {
                    return false;
                }
                plans.Add(plan);
            }
            var keys = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            Expr.Call? shared = null;
            foreach (var row in function.Clauses.Skip(1).SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable data,
                        var ignored, Erlang.Pattern.Variable from, Erlang.Pattern.Variable context],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Literal selected, Expr.Variable a, Expr.Variable b, Expr.Variable c]
                        } call
                    }
                    || !DistinctBindings(data, from, context) || !IndependentVariables(
                        [ignored],
                        data,
                        from,
                        context
                    )
                    || !selected.Value.Equals(key) || a.Name != data.Name || b.Name != from.Name || c.Name != context.Name
                    || !keys.Add(key) || !entries.ContainsKey((call.Function, 4)) || shared is not null && call.Function != shared.Function)
                {
                    return false;
                }
                shared = call;
            }

            int alternate = owner.nextLabel + plans.Count * 3;
            owner.Op(IsInteger, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            EmitBranchFrame(5, 0);
            for (int i = 0; i < plans.Count; ++i)
            {
                EmitGuardedSelection(plans[i], i == 0, i + 1 == plans.Count);
            }
            Mark(Label());
            int common = Label();
            int other = Label();
            owner.EmitMembershipSelect(0, other, keys.Select(key => ((Term)key, common)));
            Mark(common);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                3
            );
            EmitPreparedTail(shared!, location);
            Mark(other);
            owner.Op(IsAtom, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            var at = EmitBranchCall(projection, location);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 0);
            EmitBranchTail(finish, 3, at);

            return true;
        }
    }
}
