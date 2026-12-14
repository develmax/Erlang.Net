using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A local producer can replace a case failure with a final default
        // only if all normal exits are covered. Check the entire value, not
        // just its tuple width or first tag. Unknown returns invalidate it.
        private bool HasLocalLiteralExits(Expr.Call call, HashSet<Term> expected)
        {
            if (ReadClosedLocalExits(call) is not { } exits)
            {
                return false;
            }

            var returns = new HashSet<Term>();
            foreach (var exit in exits)
            {
                if (!TryFoldSourceConstant(exit, out var item) || !expected.Contains(item))
                {
                    return false;
                }
                returns.Add(item);
            }

            return returns.SetEquals(expected);
        }

        // Follow normal exits only. Repeated edges are not witnesses of a
        // successful return, and a direct native implementation is opaque.
        private List<Expr>? ReadClosedLocalExits(Expr.Call call, bool forwardIdentity = false)
        {
            if (!CanUseEntryTypeFacts() || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            var seen = new HashSet<(string, int)>();
            var returns = new List<Expr>();
            var pending = new Stack<Expr>();
            pending.Push(call);
            while (pending.TryPop(out var value))
            {
                switch (value)
                {
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push(sequence.Items[^1]);
                        break;
                    case Expr.Block block:
                        pending.Push(block.Body);
                        break;
                    case Expr.Case choice:
                        foreach (var branch in choice.Clauses)
                        {
                            // An identity arm returns the scrutinee. Using the
                            // full domain of the input is a conservative union.
                            bool identity = forwardIdentity && branch is
                            {
                                Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Variable result
                            } && !IsWildcard(bound) && bound.Name == result.Name;
                            pending.Push(identity ? choice.Value : branch.Body);
                        }

                        break;
                    case Expr.If conditional:
                        Push(conditional.Clauses);
                        break;
                    case Expr.Call edge when HasOrdinaryClosedTryTarget(edge):
                        var signature = (edge.Function, edge.Arguments.Count);
                        if (seen.Add(signature))
                        {
                            Push(localFunctions[signature].Clauses);
                        }

                        break;
                    default:
                        returns.Add(value);
                        break;
                }
            }

            return returns.Count > 0 ? returns : null;

            void Push(IReadOnlyList<Clause> rows)
            {
                foreach (var row in rows)
                {
                    pending.Push(row.Body);
                }
            }
        }

        // Partition a finite result by shape, then select the varying
        // coordinate of the pairs. Build the continuation before assigning
        // frame slots so only inputs demanded on a live edge are kept.
        private bool TryEmitFiniteReplyPaths(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is < 2 or >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call make },
                                Expr.Case decision]
                    }
                } row]
                || !IndependentVariables(row.Patterns, key) || IsWildcard(key) || row.Patterns.Any(IsWildcard)
                || !BindColumnCall(ref make))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var prefix = inputs[..^1];
            if (!MatchesVariables(make.Arguments, prefix))
            {
                return false;
            }

            Expr.Case choice = decision;
            Expr.Call? gate = null;
            Action<int>? rejected = null;
            if (decision is
                {
                    Value: Expr.Call { DynamicRemote: false, Arguments: [] } probe,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Tuple { Items: [var marker, var reason, Expr.Call current] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Case nested
                    }]
                } && TryFoldSourceConstant(marker, out var tag) && TryFoldSourceConstant(reason, out var code)
                && IsImmediateBif(current))
            {
                if (owner.ResolvesErlangBif(probe) && IsSafeExternalBif(probe.Function, 0))
                {
                    probe = probe with
                    {
                        Module = ErlangModuleNames.Module
                    };
                }
                else if (!BindColumnCall(ref probe))
                {
                    return false;
                }

                choice = nested;
                gate = probe;
                rejected = size =>
                {
                    EmitOwnedRecordHeap(4, 0);
                    EmitNullaryValue(current, 0);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(tag);
                    owner.LiteralOperand(code);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(size);
                };
            }

            if (choice.Value is not Expr.Call lookup || !MatchesVariables(lookup.Arguments, key)
                || !HasOrdinaryClosedTryTarget(lookup) || choice.Clauses.Count < 3)
            {
                return false;
            }

            var expected = new HashSet<Term>();
            var pairs = new SortedDictionary<Atom, Action<BeamSourceLocation, int>>(AtomDispatchOrder);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [key.Name] = 0 };
            Action<BeamSourceLocation, int>? scalar = null;
            Atom? common = null;
            bool? keepInputs = null;
            foreach (var branch in choice.Clauses)
            {
                if (branch.Guard is not null || ReadExit(branch.Body) is not { } emit)
                {
                    return false;
                }

                if (branch.Patterns is [Erlang.Pattern.Literal { Value: Atom atom }] && scalar is null)
                {
                    scalar = emit;
                    expected.Add(atom);
                }
                else if (branch.Patterns is [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Literal { Value: Atom second }]
                }]
                    && (common ??= first).Equals(first) && pairs.TryAdd(second, emit))
                {
                    expected.Add(Term.Tuple(first, second));
                }
                else
                {
                    return false;
                }
            }

            if (scalar is null || keepInputs is null || !HasLocalLiteralExits(lookup, expected))
            {
                return false;
            }

            int frame = keepInputs.Value ? inputs.Length + 1 : 2;
            if (keepInputs.Value)
            {
                EmitBranchFrame(inputs.Length, 1);
            }
            else
            {
                EmitFrameAllocation(inputs.Length, frame);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(prefix.Length, 1);
            }

            var at = EmitBranchCall(make, location);
            SaveOutgoingX(0, 0);
            int disabled = 0;
            int invalid = 0;
            if (gate is not null)
            {
                if (gate.Module == ErlangModuleNames.Module && IsSafeExternalBif(gate.Function, 0))
                {
                    Call(gate.Module, gate.Function, 0);
                }
                else
                {
                    at = EmitBranchCall(gate, at);
                }

                disabled = Label();
                invalid = Label();
                EmitBooleanSelector(Label(), disabled, invalid);
                ReloadOutgoingY(0, 0);
            }

            at = EmitBranchCall(lookup, at);
            int singleton = Label();
            owner.Op(IsTuple, LabelTag, singleton);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            if (pairs.Count == 2)
            {
                int last = Label();
                owner.EmitAtomTest(0, pairs.Last().Key.Name, last);
                pairs.Last().Value(at, frame);
                Mark(last);
                pairs.First().Value(at, frame);
            }
            else
            {
                var arms = pairs.Select(item => (item.Key, Target: Label(), Emit: item.Value)).ToArray();
                EmitAtomMatrixSelection(0, arms[0].Target, arms.Skip(1).Select(arm => (arm.Key, arm.Target)));
                foreach (var arm in arms.Reverse())
                {
                    Mark(arm.Target);
                    arm.Emit(at, frame);
                }
            }

            Mark(singleton);
            scalar(at, frame);
            if (rejected is not null)
            {
                Mark(disabled);
                rejected(frame);
                EmitBinaryCaseFailure(decision, invalid, 0);
            }

            return true;

            Action<BeamSourceLocation, int>? ReadExit(Expr body)
            {
                if (ReadCallArgumentConstructions(
                    [body],
                    -1,
                    saved,
                    inputs: new Dictionary<string, int>(StringComparer.Ordinal)
                ) is { } result)
                {
                    return (_, size) =>
                    {
                        EmitCallArgumentConstructions(result, -1);
                        owner.EmitFrameReturn(size);
                    };
                }

                if (body is not Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call prepare },
                            Expr.Call tail]
                    } || !DistinctBindings([.. inputs, key, bound]) || !BindColumnCall(ref prepare)
                    || !BindColumnCall(ref tail) || !MatchesVariables(prepare.Arguments, inputs[^1]))
                {
                    return null;
                }

                bool original = MatchesVariables(tail.Arguments, [.. prefix, bound]);
                if (!original && !MatchesVariables(tail.Arguments, key, bound)
                    || keepInputs.HasValue && original != keepInputs.Value)
                {
                    return null;
                }

                keepInputs = original;

                return (previous, _) =>
                {
                    ReloadOutgoingY(1, 0);
                    if (!original)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                    }

                    int count = original ? prefix.Length : 1;
                    EmitRangeTrim(original ? 2 : 1, count);
                    var line = EmitBranchCall(prepare, previous);
                    for (int index = count - 1; index > 0; index--)
                    {
                        ReloadOutgoingY(count - 1 - index, index);
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        count
                    );
                    ReloadOutgoingY(count - 1, 0);
                    EmitProtectedProjectionTail(tail, count, line);
                };
            }
        }
    }
}
