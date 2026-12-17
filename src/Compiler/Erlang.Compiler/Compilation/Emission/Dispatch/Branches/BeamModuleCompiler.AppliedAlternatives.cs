using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // An applied call can be repeated for selected tagged results. The
        // receiver and both operands must survive the first application.
        private bool TryEmitAppliedAlternatives(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable left, Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable right
                        ]
                            }, Value: Expr.Call select
                        } match,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable data,
                            Value: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call fetch, Right: var values } append
                        },
                        Expr.Case { Value: Expr.Call apply, Clauses: var rows }
                    ]
                    }
                }
            ] || !IsWildcard(left) || !IsWildcard(right) || !DistinctBindings(
                first,
                input,
                receiver,
                data
            )
                || ReadColumns(select) is not { } initial || ReadColumns(fetch) is not { } next
                || !TryFoldSourceConstant(values, out var suffix) || suffix is not Cons
                || ReadAppliedMember(
                    apply,
                    receiver,
                    first,
                    data
                ) is not { } method
                || rows.Count < 4 || rows[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable rest], Body: Expr.Variable same }
                || rest.Name != same.Name || !DistinctBindings(
                    first,
                    input,
                    receiver,
                    data,
                    rest
                ))
            {
                return false;
            }

            Atom? tag = null;
            var alternatives = new List<(Atom Key, Expr.Call Prepare, Term Option, Expr.Call Retry, Atom Member)>();
            foreach (var row in rows.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom outer }, Erlang.Pattern.Literal { Value: Atom key }
                ]
                        }], Body: Expr.Call retry
                    } || tag is not null && !tag.Equals(outer)
                    || alternatives.Any(a => a.Key.Equals(key))
                    || ReadFixedApply(retry) is not (Expr.Variable module, Expr.Literal { Value: Atom member },
                        [Expr.Variable arg, Expr.Call { Arguments: [Expr.Literal option, Expr.Variable value] } prepare])
                    || module.Name != receiver.Name || arg.Name != first.Name || value.Name != data.Name
                    || !BindColumnCall(ref prepare))
                {
                    return false;
                }

                tag = outer;
                alternatives.Add((key, prepare, option.Value, retry, member));
            }

            int done = Label();
            int wrong = Label();
            EmitFrameAllocation(2, 3);
            owner.InitStackSlot(0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            Prepare(initial, false);
            var previous = EmitBranchCall(select, location);
            SaveOutgoingX(0, 0);
            owner.EmitTupleCheck(0, 3, wrong);
            Prepare(next, true);
            previous = EmitBranchCall(fetch, previous);
            owner.EmitConstant(suffix, 1);
            previous = EmitBranchCall(FoldAppendCall(append), previous);
            EmitSavedTuplePart(
                0,
                1,
                YRegisterTag,
                1
            );
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(method, 3);
            ReloadOutgoingY(1, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitCallLine(apply, previous);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            owner.EmitRecordTest(
                done,
                XRegisterTag,
                0,
                tag!,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            var targets = alternatives.Select(_ => Label()).ToArray();
            owner.EmitMembershipSelect(1, done, alternatives.Select((a, i) => ((Term)a.Key, targets[i]))
                .OrderBy(pair => (Atom)pair.Item1, AtomDispatchOrder));
            for (int i = 0; i < alternatives.Count; i++)
            {
                Mark(targets[i]);
                var item = alternatives[i];
                ReloadOutgoingY(0, 1);
                EmitRangeTrim(1, 2);
                owner.EmitConstant(item.Option, 0);
                var at = EmitBranchCall(item.Prepare, owner.lastEmittedLine);
                ReloadOutgoingY(0, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(item.Member, 3);
                ReloadOutgoingY(1, 0);
                owner.EmitCallLine(item.Retry, at);
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            Mark(done);
            owner.EmitFrameReturn(3);
            EmitColumnMatchFailure(
                wrong,
                match,
                XRegisterTag,
                0
            );

            return true;

            Term[]? ReadColumns(Expr.Call call)
            {
                if (call.Arguments is not [Expr.Literal a, Expr.Literal b, Expr.Variable arg, Expr.Literal d, Expr.Literal e]
                    || arg.Name != input.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                return [a.Value, b.Value, d.Value, e.Value];
            }

            void Prepare(Term[] literals, bool saved)
            {
                owner.MoveRegister(
                    saved ? YRegisterTag : XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(literals[2], 3);
                owner.EmitConstant(literals[1], 1);
                owner.EmitConstant(literals[3], 4);
                if (saved)
                {
                    owner.InitStackSlot(1);
                }

                owner.EmitConstant(literals[0], 0);
            }
        }
    }
}
