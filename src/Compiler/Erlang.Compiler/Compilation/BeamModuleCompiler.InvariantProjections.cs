using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LiteralSpineFold(Atom Head, Atom Rejected, Expr.Call Recur);

        private LiteralSpineFold? ReadLiteralSpineFold(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable acc], Body: Expr.Variable result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [AliasPattern alias],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable prior], Body: Expr.Call
                    {
                        Arguments: [Expr.Variable rest, Expr.List
                        {
                            Items: [Expr.Variable head],
                            Tail: Expr.Variable previous
                        }]
                    } recur
                },
                { Guard: null, Patterns: [var a, var b], Body: Expr.Literal { Value: Atom error } }]
                || !IsEmptyListPattern(nil) || IsWildcard(acc) || result.Name != acc.Name
                || !TryReadPatternAlias(alias, out var variable, out var shape)
                || shape is not Erlang.Pattern.Literal { Value: Atom key } || !DistinctBindings(variable, tail, prior)
                || head.Name != variable.Name || rest.Name != tail.Name || previous.Name != prior.Name
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || !IndependentVariables([a, b]))
            {
                return null;
            }

            return new(key, error, recur);
        }

        private bool TryEmitLiteralSpineFold(FunctionDefinition function)
        {
            if (ReadLiteralSpineFold(function) is not { } fold)
            {
                return false;
            }

            int empty = Label();
            int error = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitColumnComparison(2, fold.Head, error);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(fold.Head);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(fold.Recur, location);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, error);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(error);
            owner.EmitLiteralReturn(fold.Rejected);

            return true;
        }

        // Track one projected field through the entire local call graph. Unchanged
        // updates preserve it. Every write must be a seed or a dominated refinement.
        private bool HasInvariantProjection(
            FunctionDefinition target,
            Expr.Call? preservedTail,
            Func<Expr, bool> acceptsSeed,
            Func<Expr, Clause, Expr, bool> acceptsWrite
        )
        {
            var visited = new HashSet<(string Name, int Arity, int Column, string Tag, int Width, int Field)>();
            bool seeded = false;
            bool complete = HasOnlyLocalCalls(
                target,
                1,
                (caller, call) =>
            {
                if (ReferenceEquals(call, preservedTail))
                {
                    return true;
                }
                if (call.Arguments[0] is not Expr.Variable input
                    || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause)
                {
                    return false;
                }

                for (int i = 0; i < clause.Patterns.Count; i++)
                {
                    var pattern = clause.Patterns[i];
                    if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out _, out var actual))
                    {
                        pattern = actual;
                    }
                    if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple)
                    {
                        continue;
                    }
                    for (int j = 1; j < tuple.Items.Count; j++)
                    {
                        if (tuple.Items[j] is Erlang.Pattern.Variable field && field.Name == input.Name && !IsWildcard(field))
                        {
                            return Visit(
                                caller,
                                i,
                                tag,
                                tuple.Items.Count,
                                j
                            );
                        }
                    }
                }

                return false;
            }
            );

            return complete && seeded;

            bool Visit(
                FunctionDefinition function,
                int column,
                Atom tag,
                int width,
                int field
            )
            {
                if (owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
                {
                    return false;
                }
                if (!visited.Add((function.Name, function.Arity, column, tag.Name, width, field)))
                {
                    return true;
                }

                return HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause)
                    {
                        return false;
                    }
                    Expr argument = call.Arguments[column];
                    if (ReadProviderTuple(argument) is { Items: [Expr.Literal label, ..] values }
                        && label.Value.Equals(tag) && values.Count == width && acceptsSeed(values[field]))
                    {
                        seeded = true;

                        return true;
                    }
                    if (argument is Expr.RecordUpdate update && update.Arity == width && update.Name == tag.Name)
                    {
                        var changes = update.Fields.Where(change => change.Index == field).ToArray();
                        if (changes.Length > 0)
                        {
                            if (changes is not [var written])
                            {
                                return false;
                            }
                            if (acceptsSeed(written.Value))
                            {
                                seeded = true;

                                return true;
                            }

                            return LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Case>().Any(decision =>
                                decision.Clauses.Any(arm => HasUnshadowedInvocation(arm, call)
                                    && acceptsWrite(decision.Value, arm, written.Value)));
                        }

                        argument = update.Value;
                    }

                    if (argument is not Expr.Variable input)
                    {
                        return false;
                    }
                    for (int i = 0; i < clause.Patterns.Count; i++)
                    {
                        var pattern = clause.Patterns[i];
                        if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out _))
                        {
                            pattern = binding;
                        }
                        if (pattern is Erlang.Pattern.Variable parameter && !IsWildcard(parameter) && parameter.Name == input.Name)
                        {
                            return Visit(
                                caller,
                                i,
                                tag,
                                width,
                                field
                            );
                        }
                    }

                    return false;
                }
                );
            }
        }

        private bool TryEmitInvariantSpineEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Literal done },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call action } test,
                            Expr.Call recur]
                    }
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(rest) || !MatchesVariables(recur.Arguments, rest)
                || recur.Function != function.Name || !HasOrdinaryClosedTryTarget(recur)
                || ReadEntryCall(action, []) is not { } plan
                || !HasInvariantProjection(
                    function,
                    recur,
                    IsNilExpression,
                    Validated
                ))
            {
                return false;
            }

            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 1);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitEntryCall(plan);
            EmitColumnComparison(0, expected.Value, invalid);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recur, 1, owner.lastEmittedLine);
            Mark(empty);
            owner.EmitLiteralReturn(done.Value);
            EmitColumnMatchFailure(
                invalid,
                test,
                XRegisterTag,
                0
            );

            return true;

            bool Validated(Expr source, Clause arm, Expr write)
            {
                return source is Expr.Call { Arguments.Count: 1 } wrapper && HasOrdinaryClosedTryTarget(wrapper)
                    && arm is { Guard: { } guard, Patterns: [Erlang.Pattern.Variable accepted] }
                    && write is Expr.Variable selected && selected.Name == accepted.Name && !IsWildcard(accepted)
                    && IsUnaryBif(guard, AutoImportNames.IsList, accepted)
                    && localFunctions[(wrapper.Function, 1)].Clauses is [
                        { Guard: null, Body: Expr.Call { Arguments: [_, var seed] } collect }]
                    && HasOrdinaryClosedTryTarget(collect) && IsNilExpression(seed)
                    && ReadLiteralSpineFold(localFunctions[(collect.Function, 2)]) is { } fold && fold.Head.Equals(key);
            }
        }

        private bool TryEmitInvariantApplyPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.Literal result },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable module,
                            Erlang.Pattern.Variable member]
                                }], Body: Expr.Call
                                {
                                    Module: ErlangModuleNames.Module,
                                    Function: AutoImportNames.Apply, DynamicRemote: false,
                                    Arguments: [Expr.Variable m, Expr.Variable f, var nil]
                                } call
                            }]
                        }
                    }]
                || input.Name != selector.Name || !DistinctBindings(input, module, member)
                || m.Name != module.Name || f.Name != member.Name || !IsNilExpression(nil)
                || !HasInvariantProjection(
                    function,
                    null,
                    expr => TryFoldSourceConstant(expr, out var value) && value.Equals(missing),
                    Validated
                ))
            {
                return false;
            }

            int absent = Label();
            owner.Op(IsTuple, LabelTag, absent);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedApply(
                call,
                0,
                0,
                location
            );
            Mark(absent);
            owner.EmitLiteralReturn(result.Value);

            return true;

            bool Validated(Expr source, Clause arm, Expr write)
            {
                return source is Expr.Variable candidate && write is Expr.Variable used && candidate.Name == used.Name
                    && arm is
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                        }]
                    }
                    && ReadConjuncts(guard) is [var a, var b] && !IsWildcard(left) && !IsWildcard(right)
                    && IsUnaryBif(a, AutoImportNames.IsAtom, left) && IsUnaryBif(b, AutoImportNames.IsAtom, right);
            }
        }
    }
}
