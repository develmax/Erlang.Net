using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionalPredicate(Expr.Call Test, Expr.Binary? Continuation);

        // For (not P(X) orelse Override) andalso Rest the left operand
        // must be boolean. The final orelse instead produces the selector
        // itself, so a non-boolean there takes the case_clause edge.
        private OptionalPredicate[]? ReadOptionalPredicates(
            Expr expression,
            Erlang.Pattern.Variable operand,
            Erlang.Pattern.Variable[] inputs
        )
        {
            var result = new List<OptionalPredicate>();
            foreach (var flag in inputs)
            {
                var continuation = expression as Expr.Binary;
                Expr term = expression;
                if (continuation is { Operator: ErlangOperators.AndAlso })
                {
                    term = continuation.Left;
                    expression = continuation.Right;
                }
                else
                {
                    continuation = null;
                }

                if (term is not Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call test },
                        Right: Expr.Variable alternative
                    }
                    || alternative.Name != flag.Name || !MatchesVariables(test.Arguments, operand)
                    || !HasLocalLiteralExits(test, [Term.A(ErlangBooleanAtoms.True), Term.A(ErlangBooleanAtoms.False)])
                    || (continuation is null) != (result.Count == inputs.Length - 1))
                {
                    return null;
                }

                result.Add(new(test, continuation));
            }

            return result.ToArray();
        }

        private BeamSourceLocation EmitOptionalPredicates(
            OptionalPredicate[] tests,
            int input,
            int frame,
            int accepted,
            int rejected,
            int unhandled,
            BeamSourceLocation previous
        )
        {
            var yes = Term.A(ErlangBooleanAtoms.True);
            var no = Term.A(ErlangBooleanAtoms.False);
            for (int index = 0; index < tests.Length; index++)
            {
                var gate = tests[index];
                int slot = input - 2 - index;
                int pass = gate.Continuation is null ? accepted : Label();
                int invalid = gate.Continuation is null ? unhandled : Label();
                ReloadOutgoingY(input, 0);
                previous = EmitBranchCall(gate.Test, previous);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, pass);
                owner.Op(SelectValue, YRegisterTag, slot);
                owner.EmitMembershipSelectTable(invalid, [(no, rejected), (yes, pass)]);
                if (gate.Continuation is { } expression)
                {
                    Mark(invalid);
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(Term.A(ErlangErrorReasons.BadArgument));
                    owner.Operand(YRegisterTag, slot);
                    if (expression.SourceLine > 0)
                    {
                        previous = new(expression.PreprocessorFile ?? location.File, expression.SourceLine);
                        owner.EmitLine(previous);
                    }
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                    owner.Operand(BeamWire.UnsignedTag, frame);
                    Mark(pass);
                    owner.EmitSlotKills([slot]);
                }
            }

            return previous;
        }

        private Action<BeamSourceLocation>? PlanAccumulatedEffect(
            Expr body,
            HashSet<string> bound,
            Erlang.Pattern.Variable original,
            Erlang.Pattern.Variable key,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable[] inputs
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable product, Value: Expr.Call transform },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name,
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Call convert,
                            Right: Expr.Variable tail
                        } append
                    },
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable attributes,
                        Value: Expr.List { Tail: null, Items: [Expr.Tuple { Items: [var marker, Expr.Call describe] }] }
                    },
                        Expr.Call effect, Expr.Tuple { Items: [Expr.Call collect, Expr.Variable carry] }]
                }
                || !BindOnce(
                    new HashSet<string>(bound),
                    product,
                    name,
                    attributes
                )
                || !MatchesVariables(transform.Arguments, item, inputs[^1]) || !BindColumnCall(ref transform)
                || !MatchesVariables(convert.Arguments, original) || tail.Name != inputs[1].Name
                || !TryFoldSourceConstant(marker, out var tag) || !MatchesVariables(describe.Arguments, item)
                || !BindColumnCall(ref describe)
                || !MatchesVariables(
                    effect.Arguments,
                    product,
                    inputs[0],
                    name,
                    attributes
                ) || !BindColumnCall(ref effect)
                || !MatchesVariables(collect.Arguments, key, inputs[3]) || !BindColumnCall(ref collect)
                || carry.Name != inputs[^2].Name)
            {
                return null;
            }

            if (convert.Function == AutoImportNames.AtomToList && owner.ResolvesErlangBif(convert))
            {
                convert = convert with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref convert))
            {
                return null;
            }

            return previous =>
            {
                // Keep carry, product, collection, item, suffix, context
                // and key in the high suffix until each final consumer.
                int count = inputs.Length - 6;
                int frame = inputs.Length + 3;
                ReloadOutgoingY(2, 1);
                owner.EmitSlotKills([2, 4]);
                EmitRangeTrim(1, frame - 1);
                ReloadOutgoingY(count + 4, 0);
                var at = EmitBranchCall(transform, previous);
                SaveOutgoingX(0, count + 2);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, frame - 3);
                at = EmitBranchCall(convert, at);
                ReloadOutgoingY(count + 3, 1);
                owner.EmitSlotKills([count + 3]);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                SaveOutgoingX(0, count + 3);
                ReloadOutgoingY(count + 2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    count + 2
                );
                EmitRangeTrim(count, 6);
                at = EmitBranchCall(describe, at);
                EmitOwnedRecordHeap(5, 1);
                EmitMatchedPair(tag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 3);
                ReloadOutgoingY(3, 2);
                ReloadOutgoingY(4, 1);
                ReloadOutgoingY(0, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    4
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    3
                );
                EmitRangeTrim(3, 3);
                at = EmitBranchCall(effect, at);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 1);
                EmitBranchCall(collect, at);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private Action<BeamSourceLocation>? PlanAccumulatedFailure(
            Clause row,
            HashSet<string> bound,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable collection,
            int frame
        )
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable failure],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [var prefix,
                                Expr.List { Tail: null, Items: [Expr.Variable source, Expr.Variable error, ..] } arguments]
                        } report,
                            Expr.Tuple { Items: [Expr.Variable returned, var constant] }]
                    }
                }
                || IsWildcard(failure) || bound.Contains(failure.Name)
                || returned.Name != collection.Name || source.Name != context.Name || error.Name != failure.Name
                || !TryFoldSourceConstant(prefix, out var message) || !TryFoldSourceConstant(constant, out var value)
                || ReadProductConstants(arguments.Items.Skip(2)) is not { } suffix || !BindColumnCall(ref report))
            {
                return null;
            }

            return at =>
            {
                EmitOwnedRecordHeap(4, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(Cons.From(suffix));
                owner.Operand(XRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    frame - 5,
                    YRegisterTag,
                    frame - 1
                );
                EmitRangeTrim(frame - 1, 1);
                owner.EmitConstant(message, 0);
                EmitBranchCall(report, at);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(value);
                owner.EmitFrameReturn(1);
            };
        }

        private bool TryEmitOptionalPredicateFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity is < 9 or >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable original, Erlang.Pattern.Variable left,
                            Erlang.Pattern.Variable right]
                    }, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call make },
                                Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call probe] } },
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom accepted },
                                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable item] }]
                                }],
                                Body: Expr.Sequence { Items: [Expr.Call before, Expr.Case select] }
                            }, var fallback]
                        }]
                    }
                } row]
                || row.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable)
                || !tag.Equals(accepted) || !MatchesVariables(make.Arguments, right, left) || !BindColumnCall(ref make)
                || !ReadBooleanBranches(select, out var yes, out var no)
                || no is not Expr.Tuple { Items: [Expr.Variable current, Expr.Variable held] })
            {
                return false;
            }

            var inputs = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var bound = new HashSet<string>();
            int frame = function.Arity + 2;
            if (!BindOnce(bound, inputs) || !BindOnce(
                bound,
                original,
                left,
                right,
                context
            )
                || !MatchesVariables(
                    probe.Arguments,
                    context,
                    inputs[2],
                    inputs[^1]
                ) || !BindColumnCall(ref probe)
                || PlanAccumulatedFailure(
                    fallback,
                    bound,
                    context,
                    inputs[3],
                    frame
                ) is not { } report
                || !BindOnce(bound, key, item) || !MatchesVariables(
                    before.Arguments,
                    key,
                    original,
                    context
                )
                || !BindColumnCall(ref before) || current.Name != inputs[3].Name || held.Name != inputs[^2].Name
                || ReadOptionalPredicates(select.Value, item, inputs[4..^2]) is not { } tests
                || PlanAccumulatedEffect(
                    yes,
                    bound,
                    original,
                    key,
                    item,
                    inputs
                ) is not { } act)
            {
                return false;
            }

            int handler = frame - 1;
            int data = frame - 4;
            int caught = Label();
            int miss = Label();
            int keep = Label();
            int run = Label();
            int bad = Label();
            EmitTupleArityGuard(0, 3, failure);
            EmitFrameAllocation(function.Arity, frame);
            owner.EmitSlotKills([0, handler]);
            for (int i = function.Arity - 1; i >= 1; i--)
            {
                SaveOutgoingX(i, handler - i);
            }
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 0);
            var at = EmitBranchCall(make, location);
            SaveOutgoingX(0, 0);
            owner.Op(CatchEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, caught);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(data, 1);
            owner.EmitSlotKills([data]);
            at = EmitBranchCall(probe, at);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(tag, 0);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, handler);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                miss
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, miss);
            EmitSavedTupleField(
                XRegisterTag,
                1,
                0,
                handler
            );
            EmitSavedTupleField(
                XRegisterTag,
                1,
                1,
                data
            );
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([0]);
            ReloadOutgoingY(handler, 0);
            at = EmitBranchCall(before, at);
            at = EmitOptionalPredicates(
                tests,
                data,
                frame,
                run,
                keep,
                bad,
                at
            );
            Mark(keep);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, data - 1);
            owner.Operand(YRegisterTag, 3);
            owner.EmitFrameReturn(frame);
            Mark(run);
            act(at);
            Mark(miss);
            report(at);
            Mark(bad);
            if (CaseSourceLocation(select) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, YRegisterTag, 4);

            return true;
        }
    }
}
