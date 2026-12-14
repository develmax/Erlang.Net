using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // An intermediate result is inserted before the final argument
        // and also returned as the second element of the final product.
        // Split the X0 lifetime at the swap: the original X0 is last read
        // before its Y slot takes ownership of the new result.
        private bool TryEmitInsertedProductArgument(FunctionDefinition function)
        {
            int count = function.Arity;
            if (!CanEmitClosedTryTuple(function) || count < 2 || count + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable first, ..]
                            } build
                        },
                                Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call consume },
                                Expr.Tuple { Items: [Expr.Variable output, Expr.Variable retained] }]
                    }
                } row]
                || !IndependentVariables(row.Patterns, item, result) || row.Patterns.Any(IsWildcard)
                || IsWildcard(item) || IsWildcard(result) || first.Name != source.Name || output.Name != result.Name
                || retained.Name != item.Name || build.Arguments.Count >= FirstReservedXRegister
                || !BindColumnCall(ref build) || !BindColumnCall(ref consume)
                || ReadConstantArguments(build.Arguments.Skip(1)) is not { } constants)
            {
                return false;
            }

            var actual = row.Patterns.Cast<Erlang.Pattern.Variable>().ToList();
            actual.Insert(count - 1, item);
            if (!MatchesVariables(consume.Arguments, actual.ToArray()))
            {
                return false;
            }

            EmitBranchFrame(count, 0);
            for (int index = constants.Length - 1; index >= 0; index--)
            {
                owner.EmitConstant(constants[index], index + 1);
            }

            var at = EmitBranchCall(build, location);
            int last = count - 1;
            for (int slot = 1; slot < last; slot++)
            {
                ReloadOutgoingY(slot, last - slot);
            }

            ReloadOutgoingY(last, last);
            SaveOutgoingX(0, last);
            ReloadOutgoingY(0, count);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, last);
            EmitRangeTrim(last, 1);
            EmitBranchCall(consume, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }

        // Evaluate only successful pure constructors over earlier literal
        // bindings. Replacing the known operands before constant folding
        // also exposes arithmetic inside list and tuple constructors.
        private static bool TryFoldBoundConstructor(
            Expr expression,
            IReadOnlyDictionary<string, Term> constants,
            out Term value
        )
        {
            if (constants.Count == 0)
            {
                return TryFoldSourceConstant(expression, out value);
            }

            var prepared = BeamTargetedInlining.Rewrite(
                expression,
                operand =>
                operand is Expr.Variable variable && constants.TryGetValue(variable.Name, out var literal)
                    ? new Expr.Literal(literal)
                    : operand
            );

            return TryFoldSourceConstant(prepared, out value);
        }

        // The first result crosses all effects. The second is consumed
        // exactly once, and a retained input supplies later effects.
        // Evacuate the last argument into a dead slot before the first
        // trim, then compact again when the nested conversion consumes it.
        private bool TryEmitRetainedProductEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable parent, Erlang.Pattern.Variable label,
                        Erlang.Pattern.Variable retained, Erlang.Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable root, Value: Expr.Call make },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable child, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable receiver, .., Expr.Variable text]
                            } construct
                        },
                            _, ..,
                            Expr.Call { Arguments: [Expr.Variable target, Expr.Call transform] } apply,
                            Expr.Variable result]
                    } sequence
                } row]
                || !DistinctBindings(
                    parent,
                    label,
                    retained,
                    extra,
                    root,
                    child
                )
                || root.Name != result.Name || receiver.Name != parent.Name || text.Name != label.Name
                || target.Name != retained.Name || !MatchesVariables(transform.Arguments, extra)
                || construct.Arguments.Count >= FirstReservedXRegister || ReadImmediateAction(make) is not { } initial
                || ReadConstantArguments(construct.Arguments.Skip(1).SkipLast(1)) is not { } prefix
                || !BindColumnCall(ref construct) || !BindColumnCall(ref transform) || !BindColumnCall(ref apply))
            {
                return false;
            }

            var bound = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(name => name.Name)
                .Append(root.Name).Append(child.Name).ToHashSet(StringComparer.Ordinal);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            var effects = new List<(Expr.Call Call, Term[] Values)>();
            foreach (var statement in sequence.Items.Skip(2).SkipLast(2))
            {
                if (statement is Expr.Match { Pattern: Erlang.Pattern.Variable name } match && !IsWildcard(name))
                {
                    if (!bound.Add(name.Name) || !TryFoldBoundConstructor(match.Value, constants, out var constant))
                    {
                        return false;
                    }

                    constants.Add(name.Name, constant);
                    continue;
                }

                if (DiscardedEffect(statement) is not Expr.Call
                    {
                        Arguments: [Expr.Variable first, Expr.Variable second, ..]
                    } effect || effect.Arguments.Count >= FirstReservedXRegister || !BindColumnCall(ref effect)
                    || first.Name != root.Name || second.Name != (effects.Count == 0 ? child.Name : retained.Name))
                {
                    return false;
                }

                var values = new Term[effect.Arguments.Count - 2];
                for (int index = 0; index < values.Length; index++)
                {
                    if (!TryFoldBoundConstructor(effect.Arguments[index + 2], constants, out values[index]))
                    {
                        return false;
                    }
                }

                effects.Add((effect, values));
            }

            if (effects.Count == 0)
            {
                return false;
            }

            EmitBranchFrame(4, 0);
            var at = EmitImmediateAction(initial, location);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, prefix.Length + 1);
            for (int i = prefix.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(prefix[i], i + 1);
            }

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            at = EmitBranchCall(construct, at);
            for (int index = 0; index < effects.Count; index++)
            {
                var step = effects[index];
                if (index == 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    ReloadOutgoingY(0, 1);
                }

                for (int i = step.Values.Length - 1; i >= 0; i--)
                {
                    owner.EmitConstant(step.Values[i], i + 2);
                }

                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(step.Call, at);
            }

            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(transform, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(apply, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
