using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LiteralMapAction(ImmediateAction Action, Expr.Fun? Callback = null, Term? Environment = null);

        private sealed record MapEffectArm(
            List<ImmediateAction> Prefix,
            ProducedMembership? Gate,
            bool WhenPresent,
            ImmediateAction Probe,
            Atom Tag,
            LiteralMapColumn[] Fields,
            LiteralMapAction Hit,
            LiteralMapAction? Miss
        );

        private LiteralMapAction? ReadLiteralMapAction(Expr body)
        {
            if (UnwrapWildcardMatch(body) is not Expr.Call call)
            {
                return null;
            }
            if (ReadImmediateAction(call) is { } direct)
            {
                return new(direct);
            }

            // The enclosing clause and its case alternatives bind no
            // variables. Only the closure's own arguments are in scope.
            if (call.Arguments is not [.., Expr.Tuple { Items: [Expr.Fun { SelfName: null } callback, var last] }]
                || call.Arguments.Count >= FirstReservedXRegister || !BindColumnCall(ref call)
                || !TryFoldSourceConstant(last, out var context)
                || ReadConstantArguments(call.Arguments.SkipLast(1)) is not { } args)
            {
                return null;
            }

            return new(new ImmediateAction(call, args), callback, context);
        }

        private MapEffectArm? ReadMapEffectArm(IReadOnlyList<Expr> steps)
        {
            var prefix = new List<ImmediateAction>();
            foreach (var item in steps.SkipLast(2))
            {
                if (UnwrapWildcardMatch(item) is not Expr.Call stage || ReadImmediateAction(stage) is not { } operation)
                {
                    return null;
                }
                prefix.Add(operation);
            }

            Expr expression = UnwrapWildcardMatch(steps[^2]);
            ProducedMembership? gate = null;
            bool present = false;
            if (expression is Expr.Case
                {
                    Value: var tested,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom hit }], Body: Expr.Case nested },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Literal }
                    ]
                } && ReadProducedMembership(tested) is { } member
                && (hit.Name, miss.Name) is (ErlangBooleanAtoms.True, ErlangBooleanAtoms.False)
                    or (ErlangBooleanAtoms.False, ErlangBooleanAtoms.True))
            {
                gate = member;
                present = hit.Name == ErlangBooleanAtoms.True;
                expression = nested;
            }

            if (expression is not Expr.Case
                {
                    Value: Expr.Call query,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, MapPattern shape]
                        }],
                        Body: var success
                    },
                    { Guard: null, Patterns: [var any], Body: var fallback }
                    ]
                } || !IsEffectWildcard(any) || ReadImmediateAction(query) is not { } probe
                || ReadLiteralMapColumns(shape) is not { } fields || LiteralMapWidth(fields) + 1 >= FirstReservedXRegister
                || ReadLiteralMapAction(success) is not { } accept)
            {
                return null;
            }

            LiteralMapAction? reject = ReadLiteralMapAction(fallback);
            if (reject is null && fallback is not Expr.Literal)
            {
                return null;
            }

            return new(
                prefix,
                gate,
                present,
                probe,
                tag,
                fields,
                accept,
                reject
            );
        }

        private void EmitLiteralMapAction(LiteralMapAction plan, BeamSourceLocation previous)
        {
            if (plan.Callback is null)
            {
                EmitImmediateAction(plan.Action, previous);

                return;
            }

            var action = plan.Action;
            owner.EmitClosureAllocation(3, 0, 1);
            EmitGeneralClosure(plan.Callback, heapChecked: true);
            owner.EmitTupleHeader(XRegisterTag, 2, action.Values.Length);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Environment!);
            owner.EmitOrderedTailMoves([], action.Values.Select((value, index) => (index, value)).ToList());
            EmitBranchCall(action.Call, previous);
        }

        private bool TryEmitGuardedMapEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses.Count < 2)
            {
                return false;
            }

            var table = new SortedDictionary<Atom, MapEffectArm>(MapKeyOrder);
            Term? result = null;
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.Sequence { Items: [.., _, Expr.Literal { Value: Atom returned }] and var steps }
                    } || result is not null && !result.Equals(returned)
                    || ReadMapEffectArm(steps) is not { } arm || !table.TryAdd(key, arm))
                {
                    return false;
                }
                result = returned;
            }

            int done = Label();
            var labels = table.Reverse().Select(entry => (entry.Key, entry.Value, Target: Label())).ToArray();
            owner.EmitMembershipSelect(0, failure, labels.Reverse().Select(entry => ((Term)entry.Key, entry.Target)));
            foreach (var entry in labels)
            {
                Mark(entry.Target);
                var arm = entry.Value;
                int rejected = arm.Miss is null ? done : Label();
                var at = location;
                EmitFrameAllocation(0, 0);
                foreach (var stage in arm.Prefix)
                {
                    at = EmitImmediateAction(stage, at);
                }
                if (arm.Gate is { } gate)
                {
                    at = EmitProducedMembership(gate, at);
                    EmitColumnComparison(
                        0,
                        Term.A(ErlangBooleanAtoms.True),
                        done,
                        arm.WhenPresent ? ExactEqualTest : ExactNotEqualTest
                    );
                }
                at = EmitImmediateAction(arm.Probe, at);
                owner.EmitRecordTest(
                    rejected,
                    XRegisterTag,
                    0,
                    arm.Tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitLiteralMapColumns(
                    arm.Fields,
                    0,
                    1,
                    rejected,
                    false
                );
                EmitLiteralMapAction(arm.Hit, at);
                if (arm.Miss is not null)
                {
                    JumpTo(done);
                    Mark(rejected);
                    EmitLiteralMapAction(arm.Miss, at);
                }
                if (entry.Target != labels[^1].Target)
                {
                    JumpTo(done);
                }
            }

            Mark(done);
            owner.EmitConstant(result!, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
