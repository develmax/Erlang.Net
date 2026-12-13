using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitBoundMapResult(function) || TryEmitPreparedPairResult(function),
                1 => TryEmitBoundClauseResults(function, failure) || TryEmitSelfFallback(function),
                2 => TryEmitTupleTagGuard(function) || TryEmitRetainedTupleCalls(function, failure) || TryEmitFlagEffects(function),
                _ => false
            };
        }

        private static Term? ReadBoundResult(Expr expression)
        {
            if (expression is not Expr.Sequence block || block.Items.Count < 2)
            {
                return null;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var item in block.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var source }
                    || IsWildcard(variable) || !AttributeLiteral.TryNormalizeConstant(source, out var value, bindings)
                    || !bindings.TryAdd(variable.Name, value))
                {
                    return null;
                }
            }

            return AttributeLiteral.TryNormalizeConstant(block.Items[^1], out var constant, bindings) ? constant : null;
        }

        private bool TryEmitBoundClauseResults(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var first },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var second }]
                || ReadClosedListPattern(empty) is not Nil || ReadBoundResult(first) is not { } initial
                || ReadBoundResult(second) is not { } alternative)
            {
                return false;
            }

            int nil = Label();
            EmitProjectionTest(IsAtom, 0, nil);
            owner.EmitAtomTest(
                0,
                key.Name,
                failure,
                AtomTypeBits
            );
            owner.EmitLiteralReturn(alternative);
            Mark(nil);
            EmitProjectionTest(IsNil, 0, failure);
            owner.EmitLiteralReturn(initial);

            return true;
        }

        private bool TryEmitBoundMapResult(FunctionDefinition function)
        {
            if (function.Clauses is [{ Guard: null, Body: Expr.Sequence { Items: [.., Expr.Map { Base: null }] } block }]
                && ReadBoundResult(block) is { } closed)
            {
                owner.EmitLiteralReturn(closed);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call { Arguments: [] } produce },
                        Expr.Map { Base: Expr.Variable input, Fields.Count: > 0 } update]
                    }
                }]
                || IsWildcard(value) || value.Name != input.Name || !TryResolveOrdinaryCallTarget(produce, out _)
                || update.FailureSourceLine <= 0)
            {
                return false;
            }

            var fields = new SortedDictionary<Atom, Term>(MapKeyOrder);
            foreach (var field in update.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } }
                    || !TryFoldSourceConstant(field.Value, out var literal) || !fields.TryAdd(key, literal))
                {
                    return false;
                }
            }

            int bad = Label();
            EmitFrameAllocation(0, 0);
            EmitBranchCall(produce, location);
            EmitMapTypeTest(0, bad);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                fields.Count
            );
            foreach (var (key, literal) in fields)
            {
                owner.LiteralOperand(key);
                owner.LiteralOperand(literal);
            }

            owner.EmitFrameReturn(0);
            Mark(bad);
            EmitBadMapTuple(0);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;
        }

        private (Integer Index, Atom Key)? ReadConjunctiveTag(Expr? guard, Erlang.Pattern.Variable parameter)
        {
            if (guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso, Left: var type, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer index }, Expr.Variable input]
                        } part,
                        Right: Expr.Literal { Value: Atom key }
                    }
                } && !IsWildcard(parameter) && input.Name == parameter.Name && owner.ResolvesErlangBif(part)
                && IsUnaryEntryTest(type, AutoImportNames.IsTuple, parameter))
            {
                return (index, key);
            }

            return null;
        }

        private void EmitConjunctiveTag((Integer Index, Atom Key) tag, int source, int failure)
        {
            EmitProjectionTest(IsTuple, source, failure);
            EmitElementInstruction(failure);
            owner.LiteralOperand(tag.Index);
            owner.EmitTypedRegister(source, TupleTypeBits);
            owner.Operand(XRegisterTag, source);
            owner.EmitAtomTest(source, tag.Key.Name, failure);
        }

        private bool TryEmitTupleTagGuard(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state], Guard: var guard,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable other],
                    Body: Expr.Variable fallback
                } last]
                || !HasUnconditionalParameters(last) || IsWildcard(other) || fallback.Name != other.Name
                || !DistinctBindings(input, state) || state.Name != result.Name
                || ReadConjunctiveTag(guard, input) is not { } selector)
            {
                return false;
            }

            int bad = Label();
            EmitConjunctiveTag(selector, 0, bad);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(tag, 1);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitPreparedPairResult(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal first, Expr.Call { Arguments: [] } prepare] } action,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable data]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom a }, Expr.Variable result] }
                        },
                        {
                            Guard: var guard, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable reason, Erlang.Pattern.Variable extra]
                                }]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom b }, Expr.Variable failure] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged }]
                    }
                }]
                || IsWildcard(data) || data.Name == unused.Name || result.Name != data.Name || !DistinctBindings(reason, extra)
                || reason.Name != failure.Name || IsWildcard(other) || other.Name != unchanged.Name
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(action, out _)
                || ReadConjunctiveTag(guard, extra) is not { } selector)
            {
                return false;
            }

            int triple = Label();
            int pair = Label();
            int bad = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(first.Value, 0);
            EmitBranchCall(action, at);
            owner.EmitTupleArityDispatch(bad, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, ok.Name, bad);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 2, 0);
            EmitWrappingPair(a, 0);
            owner.EmitFrameReturn(0);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, error.Name, bad);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, bad);
            owner.EmitTuplePart(1, 1, 2);
            EmitConjunctiveTag(selector, 2, bad);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 0, 0);
            EmitWrappingPair(b, 0);
            owner.EmitFrameReturn(0);
            Mark(bad);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitSelfFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal option] } lookup
                        },
                            Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: Expr.Literal marker
                                },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call project,
                                    Right: Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self
                                }
                            }
                        } decision]
                    }
                }]
                || !DistinctBindings(input, saved) || saved.Name != tested.Name || !MatchesVariables(project.Arguments, saved)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(project, out _)
                || !owner.ResolvesErlangBif(self) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence { Items: [var effect, Expr.Literal result] }
                || DiscardedCall(effect) is not { Arguments: [Expr.Variable argument, Expr.Literal mode] } perform
                || argument.Name != input.Name || !TryResolveOrdinaryCallTarget(perform, out _)
                || no is not Expr.Call fallback || !MatchesVariables(fallback.Arguments, saved, input)
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            int same = Label();
            int different = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(option.Value, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, same);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            at = EmitBranchCall(project, at);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, self.Function, 0));
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, different);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(1, PidTypeBits);
            Mark(same);
            owner.EmitConstant(mode.Value, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(perform, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(different);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(fallback, 2, at);

            return true;
        }

        private bool TryEmitFlagEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable],
                    Body: Expr.Sequence { Items: [var first, Expr.Tuple { Items: [Expr.Literal tag, var reference] }] }
                },
                {
                    Guard: null, Body: Expr.Sequence { Items: [var second, Expr.Literal fallback] }
                } other]
                || !HasUnconditionalParameters(other) || ReadExternalFunctionLiteral(reference) is not { } target
                || DiscardedCall(first) is not { Arguments: [Expr.Literal key, Expr.Literal value] } direct
                || DiscardedCall(second) is not
                { Arguments: [Expr.Literal next, Expr.Call { Arguments: [Expr.Literal argument] } prepare] } indirect
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !SupportsFixedEffect(direct) || !SupportsFixedEffect(indirect))
            {
                return false;
            }

            int ordinary = Label();
            owner.EmitAtomTest(0, marker.Name, ordinary);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(value.Value, 1);
            owner.EmitConstant(key.Value, 0);
            EmitBranchCall(direct, location);
            owner.EmitConstant(Term.Tuple(tag.Value, target), 0);
            owner.EmitFrameReturn(0);
            Mark(ordinary);
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument.Value, 0);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(next.Value, 0);
            EmitBranchCall(indirect, at);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool SupportsFixedEffect(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out _) || call is { DynamicRemote: false, Module: ErlangModuleNames.Module }
                && !IsControlTransfer(call.Function, call.Arguments.Count);

        private sealed record TupleEffectRow(
            Atom Key,
            Expr.Call Action,
            Term? Prefix,
            Term? Options
        );

        private bool TryEmitRetainedTupleCalls(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new SortedDictionary<int, TupleEffectRow>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key }, ..]
                        } tuple, Erlang.Pattern.Variable state],
                        Body: Expr.Sequence { Items: [var operation, Expr.Variable result] }
                    }
                    || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                    || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable) || result.Name != state.Name)
                {
                    return false;
                }

                var parameters = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([state, .. parameters]))
                {
                    return false;
                }

                TupleEffectRow plan;
                if (DiscardedCall(operation) is { Arguments: [Expr.List { Tail: null } arguments] } consume
                    && MatchesVariables(arguments.Items, parameters) && TryResolveOrdinaryCallTarget(consume, out _))
                {
                    plan = new(
                        key,
                        consume,
                        null,
                        null
                    );
                }
                else if (operation is Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable first] }, Expr.Variable second, var extra]
                    } action,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Literal }]
                } && parameters.Length == 2 && parameters[0].Name == first.Name && parameters[1].Name == second.Name
                    && (IsWildcard(ignored) || DistinctBindings([state, ignored, .. parameters]))
                    && TryFoldSourceConstant(extra, out var options) && SupportsFixedEffect(action))
                {
                    plan = new(
                        key,
                        action,
                        tag.Value,
                        options
                    );
                }
                else
                {
                    return false;
                }

                if (!rows.TryAdd(tuple.Items.Count, plan))
                {
                    return false;
                }
            }

            var branches = rows.Reverse().Select(row => (Arity: row.Key, Row: row.Value, Entry: Label())).ToArray();
            owner.EmitTupleArityDispatch(failure, branches.Reverse().Select(branch => (branch.Arity, branch.Entry)).ToArray());
            foreach (var (arity, row, label) in branches)
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, row.Key.Name, failure);
                EmitFrameAllocation(2, 1, row.Prefix is null ? (arity - 1) * 2 : 3);
                SaveOutgoingX(1, 0);
                if (row.Prefix is null)
                {
                    for (int index = 1; index < arity; index++)
                    {
                        owner.EmitTuplePart(0, index, index + 1 == arity ? 0 : index);
                    }

                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    for (int index = arity - 2; index > 0; index--)
                    {
                        EmitFormatCons(
                            XRegisterTag,
                            index,
                            XRegisterTag,
                            0,
                            0
                        );
                    }
                }
                else
                {
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(row.Prefix);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(0, 2, 0);
                    owner.EmitConstant(row.Options!, 2);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitBranchCall(row.Action, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            }

            return true;
        }
    }
}
