using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCallbackResults(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [{ Patterns: [var parameter, Erlang.Pattern.Variable state], Guard: null, Body: Expr.Sequence body }]
                || IsWildcard(state))
            {
                return false;
            }

            if (parameter is Erlang.Pattern.Tuple tuple && tuple.Items.Count >= 2
                && ReadIndependentFields(tuple, [state.Name]) is { } fields && fields.Count == tuple.Items.Count
                && body.Items is [Expr.Call { Arguments: [var format, Expr.List { Tail: null } arguments] } effect,
                    Expr.Tuple { Items: [Expr.Literal label, Expr.Variable returned] }]
                && returned.Name == state.Name && AttributeLiteral.TryNormalizeConstant(format, out var message)
                && TryResolveOrdinaryCallTarget(effect, out _) && arguments.Items.Count == tuple.Items.Count
                && arguments.Items.All(x => x is Expr.Variable v && fields.ContainsKey(v.Name))
                && arguments.Items.Cast<Expr.Variable>().Select(v => v.Name).Distinct().Count() == fields.Count)
            {
                int width = tuple.Items.Count;
                EmitTupleArityGuard(0, width, failure);
                EmitFrameAllocation(2, 1, width * ConsHeapWords);
                SaveOutgoingX(1, 0);
                for (int i = 0; i < width; i++)
                {
                    owner.EmitTuplePart(0, i, (i + 1) % width);
                }

                int? tail = null;
                for (int i = width - 1; i >= 0; i--)
                {
                    int src = (fields[((Expr.Variable)arguments.Items[i]).Name] + 1) % width;
                    int dest = i == 0 ? 1 : src;
                    EmitBranchCons(() => owner.Operand(XRegisterTag, src), tail, dest);
                    tail = dest;
                }

                owner.EmitConstant(message, 0);
                EmitBranchCall(effect, location);
                EmitSavedStateResult(label.Value, 1, 0);

                return true;
            }

            if (!CanUseEntryTypeFacts() || parameter is not Erlang.Pattern.Variable input || !DistinctBindings(input, state)
                || body.Items is not [.., Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable reply]
                    },
                    Value: Expr.Call { Module: null, DynamicRemote: false } run
                }, Expr.Tuple { Items: [Expr.Literal tag, ..] } output]
                || !MatchesVariables(run.Arguments, input, state) || !localFunctions.TryGetValue((run.Function, 2), out var target)
                || !ProvesStructuralValue(target, -1, new RequiredTuple(2, expected)))
            {
                return false;
            }

            if (body.Items.Count == 2 && IsWildcard(reply) && output.Items is [_, Expr.Variable last] && last.Name == state.Name)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitBranchCall(run, location);
                EmitSavedStateResult(tag.Value, 1, 0);

                return true;
            }

            if (body.Items is not [Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Literal response }, _, _]
                || !DistinctBindings(
                    input,
                    state,
                    saved,
                    reply
                ) || output.Items is not [_, Expr.Variable answer, Expr.Variable next]
                || answer.Name != saved.Name || next.Name != reply.Name)
            {
                return false;
            }

            EmitFrameAllocation(2, 0);
            EmitBranchCall(run, location);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.LiteralOperand(response.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private void EmitSavedStateResult(Term tag, int slots, int value)
        {
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, value);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitPrefixedEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Guard: null, Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable left, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: var prefix, Right: Expr.Variable first
                                } append
                            },
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable right, Value: Expr.List
                                {
                                    Items: [Expr.Call
                                    {
                                        Function: AutoImportNames.Node,
                                        Arguments.Count: 0
                                    } node], Tail: Expr.Variable second
                                }
                            },
                    .., Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal id] } read, Clauses: [
                                { Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Guard: null, Body: var miss },
                                { Patterns: [Erlang.Pattern.Variable target], Guard: null, Body: Expr.Call final }]
                            }]
                        } body
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    left,
                    right,
                    target
                ) || first.Name != a.Name || second.Name != b.Name
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var subject) || !owner.ResolvesErlangBif(node)
                || !TryResolveOrdinaryCallTarget(read, out _) || !MatchesVariables(
                    final.Arguments,
                    target,
                    left,
                    right
                )
                || !TryResolveOrdinaryCallTarget(final, out _)
                || !(miss is Expr.Literal || miss is Expr.Call fallback && AcceptsPair(fallback)))
            {
                return false;
            }

            Expr.Call? plain = null;
            Expr.Case? decision = null;
            if (body.Items.Count == 4)
            {
                if (body.Items[2] is Expr.Call single && AcceptsPair(single))
                {
                    plain = single;
                }
                else if (body.Items[2] is Expr.Case { Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal, Expr.Literal] } check } select
                    && TryResolveOrdinaryCallTarget(check, out _) && ReadBooleanBranches(select, out var yes, out var no)
                    && yes is Expr.Call positive && no is Expr.Call negative && AcceptsPair(positive) && AcceptsPair(negative))
                {
                    decision = select;
                }
                else
                {
                    return false;
                }
            }
            else if (body.Items.Count != 3)
            {
                return false;
            }

            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(subject, 0);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, node.Function, 0));
            owner.Operand(XRegisterTag, 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            int bad = 0;
            int other;
            if (plain is not null)
            {
                ReloadOutgoingY(1, 1);
                at = EmitBranchCall(plain, at);
                other = Label();
            }
            else if (decision is not null)
            {
                int accepted = Label();
                int rejected = Label();
                int join = Label();
                other = Label();
                bad = Label();
                var test = (Expr.Call)decision.Value;
                foreach (int i in new[] { 1, 2, 0 })
                {
                    owner.EmitConstant(((Expr.Literal)test.Arguments[i]).Value, i);
                }

                at = EmitBranchCall(test, at);
                EmitBooleanSelector(accepted, rejected, bad);
                LoadPair();
                EmitBranchCall((Expr.Call)decision.Clauses[0].Body, at);
                JumpTo(join);
                Mark(rejected);
                LoadPair();
                at = EmitBranchCall((Expr.Call)decision.Clauses[1].Body, at);
                Mark(join);
            }
            else
            {
                other = Label();
            }

            owner.EmitConstant(id.Value, 0);
            at = EmitBranchCall(read, at);
            owner.EmitAtomTest(0, sentinel.Name, other);
            if (miss is Expr.Literal literal)
            {
                owner.EmitConstant(literal.Value, 0);
                owner.EmitFrameReturn(2);
            }
            else
            {
                LoadPair();
                EmitBranchTail((Expr.Call)miss, 2, at);
            }

            Mark(other);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            EmitBranchTail(final, 2, at);
            if (decision is not null)
            {
                Mark(bad);
                EmitCaseEnd(CaseSourceLocation(decision));
            }

            return true;

            bool AcceptsPair(Expr.Call call) => MatchesVariables(call.Arguments, left, right) && TryResolveOrdinaryCallTarget(call, out _);

            void LoadPair()
            {
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
            }
        }
    }
}
