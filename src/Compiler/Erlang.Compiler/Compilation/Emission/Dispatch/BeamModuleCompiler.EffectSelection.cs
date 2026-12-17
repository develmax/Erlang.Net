using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEffectSelection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Arity == 1)
            {
                return TryEmitReplacedFieldTail(function, failure);
            }
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable subject, ..],
                    Body: Expr.Sequence { Items: [Expr.Case { Value: Expr.Variable key } choice, Expr.Literal done] }
                } clause]
                || key.Name != subject.Name || !IndependentVariables(clause.Patterns) || clause.Patterns.Any(IsWildcard))
            {
                return false;
            }

            var slots = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select((p, i) => (p.Name, i)).ToDictionary(x => x.Name, x => x.i);
            var effects = new SortedDictionary<Atom, (Expr.Call? Call, int[] Inputs)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var branch in choice.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }] })
                {
                    return false;
                }

                if (branch.Body is Expr.Literal)
                {
                    if (!effects.TryAdd(tag, (null, [])))
                    {
                        return false;
                    }

                    continue;
                }

                if (branch.Body is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                var input = new int[call.Arguments.Count];
                var written = new HashSet<int>();
                for (int i = 0; i < input.Length; i++)
                {
                    if (call.Arguments[i] is not Expr.Variable variable || !slots.TryGetValue(variable.Name, out input[i])
                        || written.Contains(input[i]))
                    {
                        return false;
                    }
                    if (input[i] != i)
                    {
                        written.Add(i);
                    }
                }

                if (!effects.TryAdd(tag, (call, input)))
                {
                    return false;
                }
            }

            if (effects.Count < 2 || effects.Values.All(x => x.Call is null))
            {
                return false;
            }

            var calls = effects.Reverse().Where(x => x.Value.Call is not null).ToArray();
            var labels = calls.ToDictionary(x => x.Key, _ => Label());
            int join = Label();
            int bad = Label();
            EmitFrameAllocation(function.Arity, 0);
            EmitAtomMatrixSelection(0, bad, effects.Keys.Select(tag => (tag, labels.GetValueOrDefault(tag, join))));
            for (int i = 0; i < calls.Length; i++)
            {
                var (tag, effect) = calls[i];
                Mark(labels[tag]);
                for (int j = 0; j < effect.Inputs.Length; j++)
                {
                    if (effect.Inputs[j] != j)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            effect.Inputs[j],
                            XRegisterTag,
                            j
                        );
                    }
                }

                EmitBranchCall(effect.Call!, location);
                if (i + 1 < calls.Length)
                {
                    JumpTo(join);
                }
            }

            Mark(join);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn();
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitReplacedFieldTail(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable single] }],
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Tuple { Items: [Expr.Variable original, var suffix] }]
                            } first
                        },
                        Expr.Call consume, Expr.Literal answer]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple tuple], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Tuple { Items: [Expr.Variable key, var data] }]
                            } second
                        },
                    Expr.Call { Module: null, DynamicRemote: false } finish]
                    }
                }]
                || !DistinctBindings(single, result) || original.Name != single.Name || !MatchesVariables(consume.Arguments, result)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out var left) || !AttributeLiteral.TryNormalizeConstant(data, out var right)
                || tuple.Items.Count < 3 || IsWildcard(saved) || !IndependentVariables(tuple.Items, saved) || tuple.Items.Any(IsWildcard)
                || tuple.Items[1] is not Erlang.Pattern.Variable replace || key.Name != replace.Name
                || !MatchesVariables(finish.Arguments, tuple.Items.Cast<Erlang.Pattern.Variable>().Select((p, i) => i == 1 ? saved : p).ToArray())
                || !entries.TryGetValue((finish.Function, tuple.Items.Count), out int entry)
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return false;
            }

            int width = tuple.Items.Count;
            int wide = Label();
            int small = Label();
            owner.EmitTupleArityDispatch(failure, [(2, small), (width, wide)]);
            Mark(wide);
            EmitFrameAllocation(1, 1, 3);
            SaveOutgoingX(0, 0);
            ReadField(second, right);
            for (int i = 0; i < width; i++)
            {
                if (i != 1)
                {
                    EmitSavedTuplePart(
                        0,
                        i,
                        XRegisterTag,
                        i == 0 ? 1 : i
                    );
                }
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, width, entry), width, 1);
            Mark(small);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, tag.Name, failure);
            EmitFrameAllocation(1, 0, 3);
            EmitBranchCall(consume, ReadField(first, left));
            owner.EmitConstant(answer.Value, 0);
            owner.EmitFrameReturn();

            return true;

            BeamSourceLocation ReadField(Expr.Call call, Term constant)
            {
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(constant);

                return EmitBranchCall(call, location);
            }
        }
    }
}
