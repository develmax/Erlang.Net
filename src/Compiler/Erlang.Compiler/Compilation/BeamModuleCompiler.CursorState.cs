using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCursorState(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity is not (2 or 3) || function.IsInlineFailure
                || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 2 && function.Clauses is [{ Body: Expr.Case }])
                return TryEmitCursorDependency(function, function);

            if (function.Clauses.Count != 2 || function.Clauses[0].Guard is not null
                || function.Clauses[0].Patterns[0] is not (Erlang.Pattern.Tuple or Erlang.Pattern.Literal { Value: Atom }))
                return false;

            return localFunctions.Values.Any(candidate => candidate.Arity == 2
                && candidate.Clauses is [{ Body: Expr.Case }] && TryEmitCursorDependency(candidate, function));
        }

        private bool TryEmitCursorDependency(FunctionDefinition loop, FunctionDefinition requested)
        {
            if (loop.IsInlineFailure || owner.IsDeclaredNative((loop.Name, 2))
                || loop.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable source,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable position, Erlang.Pattern.Variable acc] }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } read,
                            Clauses:
                            [
                            {
                                Guard: null, Patterns: [AliasPattern end],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom success }, Expr.Call
                                    {
                                        Arguments: [Expr.List { Items: [Expr.Tuple final], Tail: Expr.Variable values }]
                                    } reverse]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Variable token, Erlang.Pattern.Variable remaining] }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable next, Expr.Call { Module: null, DynamicRemote: false } step]
                                } recur
                            },
                            {
                                Patterns: [Erlang.Pattern.Variable reason], Guard: var guard,
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom failed }, Expr.Tuple details] }
                            }
                            ]
                        }
                    }
                ]
                || !TryReadPatternAlias(end, out var name, out var literal)
                || literal is not Erlang.Pattern.Literal { Value: Atom terminal }
                || !DistinctBindings(
                    source,
                    position,
                    acc,
                    name
                ) || !MatchesVariables(read.Arguments, source)
                || !MatchesVariables(final.Items, name, position) || values.Name != acc.Name
                || !TryResolveOrdinaryCallTarget(reverse, out _)
                || !DistinctBindings(
                    source,
                    position,
                    acc,
                    token,
                    remaining
                )
                || recur.Function != loop.Name || next.Name != remaining.Name || !MatchesVariables(
                    step.Arguments,
                    token,
                    position,
                    acc
                )
                || !DistinctBindings(
                    source,
                    position,
                    acc,
                    reason
                ) || !IsUnaryEntryTest(guard, AutoImportNames.IsList, reason)
                || !MatchesVariables(
                    details.Items,
                    reason,
                    source,
                    position
                )
                || !localFunctions.TryGetValue((step.Function, 3), out var change)
                || change.IsInlineFailure || owner.IsDeclaredNative((change.Name, 3))
                || change.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable count, Erlang.Pattern.Variable list],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Variable previous,
                            Right: Expr.Literal { Value: Integer amount }
                        } increment, Expr.Variable unchanged]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable index, Erlang.Pattern.Variable output],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Variable retained,
                            Expr.List { Items: [Expr.Call { Module: null, DynamicRemote: false } transform], Tail: Expr.Variable rest }]
                    }
                }
                ]
                || !DistinctBindings(count, list) || previous.Name != count.Name || unchanged.Name != list.Name || amount.Value.Sign < 0
                || !DistinctBindings(item, index, output) || retained.Name != index.Name || rest.Name != output.Name
                || !MatchesVariables(transform.Arguments, item, index)
                || !localFunctions.TryGetValue((transform.Function, 2), out var insert)
                || !(requested.Name == loop.Name && requested.Arity == loop.Arity) && !(requested.Name == change.Name && requested.Arity == change.Arity) && !(requested.Name == insert.Name && requested.Arity == insert.Arity))
                return false;

            // Every successful loop step returns a pair with a monotonically
            // increasing integer in field zero. Only nonrecursive seeds supply
            // an initial lower bound. Unknown callers cancel the optimization.
            long? lower = null;
            if (!HasOnlyLocalCalls(
                loop,
                2,
                (_, site) =>
                {
                    if (ReferenceEquals(site, recur))
                        return true;

                    if (!TryFoldSourceConstant(site.Arguments[1], out var seed)
                        || seed is not TupleTerm { Items: [Integer n, _] } || n.Value < long.MinValue || n.Value > long.MaxValue)
                        return false;

                    lower = Math.Min(lower ?? long.MaxValue, (long)n.Value);

                    return true;
                }
            ) || !lower.HasValue
                || !HasOnlyLocalCalls(change, 3, (_, site) => ReferenceEquals(site, step))
                || !localFunctions.TryGetValue((read.Function, 1), out var split)
                || owner.IsDeclaredNative((split.Name, 1)) || split.IsInlineFailure
                || !HasCursorResult(split, terminal))
                return false;

            if ((requested.Name == insert.Name && requested.Arity == insert.Arity))
                return HasOnlyLocalCalls(insert, 2, (_, site) => ReferenceEquals(site, transform)) && TryEmitCursorInsertion(insert);

            if ((requested.Name == change.Name && requested.Arity == change.Arity))
            {
                int normal = Label();
                owner.EmitAtomTest(
                    0,
                    marker.Name,
                    normal,
                    AtomTypeBits | TupleTypeBits
                );
                var at = location;
                owner.EmitArithmeticLine(increment.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
                owner.EmitTypedRegister(1, IntegerTypeBits, lower: lower);
                owner.LiteralOperand(amount);
                owner.Operand(XRegisterTag, 0);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(normal);
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                EmitBranchCall(transform, location);
                EmitOwnedRecordHeap(5, 1);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0,
                    0
                );
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            int nonPair = Label();
            int issue = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var site = EmitBranchCall(read, location);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            owner.Op(IsTuple, LabelTag, nonPair);
            owner.EmitTypedRegister(0, AtomTypeBits | ConsTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 0, 3);
            SaveRequestField(0, 1, 1);
            EmitRangeTrim(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            var stepSite = EmitBranchCall(step, site);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recur, 1, stepSite);
            Mark(nonPair);
            owner.EmitAtomTest(
                0,
                terminal.Name,
                issue,
                AtomTypeBits | ConsTypeBits
            );
            EmitOwnedRecordHeap(5, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(terminal);
            owner.Operand(XRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                2,
                0
            );
            EmitRangeTrim(2, 0);
            EmitBranchCall(reverse, site);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(success, 0);
            owner.EmitFrameReturn(0);
            Mark(issue);
            EmitOwnedRecordHeap(7, 2);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitWrappingPair(failed, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitCursorInsertion(FunctionDefinition insert)
        {
            if (insert.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }, Erlang.Pattern.Variable field],
                    Body: Expr.Tuple triple
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value],
                    Body: Expr.Tuple pair
                }
                ]
                || !DistinctBindings(left, field, right) || !MatchesVariables(
                    triple.Items,
                    left,
                    field,
                    right
                )
                || !DistinctBindings(key, value) || !MatchesVariables(pair.Items, key, value))
                return false;

            int single = Label();
            owner.Op(IsTuple, LabelTag, single);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(single);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        // Successful results form a closed union: end atom, a nonempty
        // reason list, or a pair whose key is an atom or another pair.
        private bool HasCursorResult(FunctionDefinition split, Atom end)
        {
            var pending = new HashSet<(string, int)>();

            return split.Clauses.All(row => Result(row.Body, null, null));

            bool Result(Expr body, string? bound, Expr? value)
            {
                switch (body)
                {
                    case Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } again:
                        return again.Function == split.Name;
                    case Expr.Tuple { Items: [var key, _] }:
                        return key is Expr.Variable v && v.Name == bound ? value is not null && Key(value) : Key(key);
                    case Expr.Case branch:
                        bool atom = Key(branch.Value, onlyAtoms: true);

                        return branch.Clauses.All(row => row.Patterns is [Erlang.Pattern.Variable parameter] && atom
                            ? Result(row.Body, parameter.Name, branch.Value) : Result(row.Body, null, null));
                    case Expr.Sequence { Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var input }, var output] }:
                        return !IsWildcard(name) && Result(output, name.Name, input);
                    case Expr.Sequence { Items: [.., var last] }:
                        return Result(last, null, null);
                    default:
                        return TryFoldSourceConstant(body, out var literal)
                            && (literal is Atom word && word.Name == end.Name || literal is Cons);
                }
            }

            bool Key(Expr expression, bool onlyAtoms = false)
            {
                switch (expression)
                {
                    case Expr.Literal { Value: Atom }:
                        return true;
                    case Expr.Tuple { Items.Count: 2 }:
                        return !onlyAtoms;
                    case Expr.Try { After: null, Clauses.Count: 0 } attempt:
                        return Key(attempt.Body, onlyAtoms) && attempt.Catches.All(row => Key(row.Body, onlyAtoms));
                    case Expr.Call { Function: AutoImportNames.ListToAtom, Arguments.Count: 1 } convert when owner.ResolvesErlangBif(convert):
                        return true;
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var target = (call.Function, call.Arguments.Count);
                        if (owner.IsDeclaredNative(target) || !localFunctions.TryGetValue(target, out var local)
                            || local.IsInlineFailure || !pending.Add(target))
                            return false;

                        bool fits = local.Clauses.All(row => Key(row.Body, onlyAtoms));
                        pending.Remove(target);

                        return fits;
                    default:
                        return false;
                }
            }
        }
    }
}
