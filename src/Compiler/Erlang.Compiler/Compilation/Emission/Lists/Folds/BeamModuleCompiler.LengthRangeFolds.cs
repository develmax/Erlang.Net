using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Propagate the range of length/1 through small local folds. Recursion
        // can preserve it, but every incoming edge (including non-loop callers)
        // must independently introduce a bounded integer or preserve a proven one.
        private bool HasListLengthRangeInput(FunctionDefinition function, int column)
        {
            var visited = new HashSet<(string Function, int Arity, int Column)>();

            return Input(function, column);

            bool Input(FunctionDefinition target, int index)
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                    return false;

                if (!visited.Add((target.Name, target.Arity, index)))
                    return true;

                return HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    (caller, site) =>
                {
                    foreach (var row in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(row, site))
                            continue;

                        var prefix = new List<Expr>();
                        foreach (var sequence in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Sequence>())
                        {
                            int use = Array.FindIndex(sequence.Items.ToArray(), element =>
                                LocalFunctionEntries.Walk(element).Any(nested => ReferenceEquals(nested, site)));
                            if (use > 0)
                                prefix.AddRange(sequence.Items.Take(use));
                        }

                        return Bounded(
                            site.Arguments[index],
                            caller,
                            row,
                            prefix
                        );
                    }

                    return false;
                }
                );
            }

            bool Bounded(
                Expr value,
                FunctionDefinition target,
                Clause row,
                IReadOnlyList<Expr> prefix
            )
            {
                switch (value)
                {
                    case Expr.Literal { Value: Integer literal }:
                        return literal.Value >= 0 && literal.Value <= ListLengthTypeMaximum;
                    case Expr.Call { Function: AutoImportNames.Length, Arguments.Count: 1 } test when owner.ResolvesErlangBif(test):
                        return true;
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var helper):
                        return !owner.IsDeclaredNative((helper.Name, helper.Arity))
                            && (!visited.Add((helper.Name, helper.Arity, -1))
                                || helper.Clauses.All(arm => Bounded(
                                    arm.Body,
                                    helper,
                                    arm,
                                    []
                                )));
                    case Expr.If test:
                        return test.Clauses.All(arm => Bounded(
                            arm.Body,
                            target,
                            row,
                            prefix
                        ));
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => Bounded(
                            arm.Body,
                            target,
                            row,
                            prefix
                        ));
                    case Expr.Sequence { Items.Count: > 0 } block:
                        return Bounded(
                            block.Items[^1],
                            target,
                            row,
                            [.. prefix, .. block.Items.SkipLast(1)]
                        );
                    case Expr.Variable variable:
                        for (int i = prefix.Count - 1; i >= 0; i--)
                        {
                            if (prefix[i] is Expr.Match { Pattern: Erlang.Pattern.Variable name } match && name.Name == variable.Name)
                                return Bounded(
                                    match.Value,
                                    target,
                                    row,
                                    prefix.Take(i).ToArray()
                                );
                        }

                        int position = Array.FindIndex(row.Patterns.ToArray(), input =>
                            input is Erlang.Pattern.Variable name && !IsWildcard(name) && name.Name == variable.Name);

                        return position >= 0 && Input(target, position);
                    default:
                        return false;
                }
            }
        }

        private Expr.Call? ReadAtomListLength(Expr value, Erlang.Pattern.Variable input) =>
            value is Expr.Call
            {
                Function: AutoImportNames.Length, Arguments: [
                Expr.Call { Function: AutoImportNames.AtomToList } convert]
            } read
            && owner.ResolvesErlangBif(read) && owner.ResolvesErlangBif(convert) && MatchesVariables(convert.Arguments, input)
                ? convert : null;

        private BeamSourceLocation EmitAtomListLength(Expr.Call convert)
        {
            var at = EmitBranchCall(convert, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 0);

            return at;
        }

        private bool TryEmitLengthExtremum(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable last], Body: Expr.Variable end },
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable key,
                            Erlang.Pattern.Variable ignored]
                        }], Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable best],
                    Guard: { } guard, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable length, Value: var measure },
                            Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable left, Right: Expr.Variable right },
                                Body: Expr.Call replace
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call keep }]
                        }]
                    }
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(last) || last.Name != end.Name
                || !DistinctBindings(
                    key,
                    rest,
                    best,
                    length
                ) || !IndependentVariables(
                    [ignored],
                    key,
                    rest,
                    best,
                    length
                )
                || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, key) || ReadAtomListLength(measure, key) is not { } convert
                || left.Name != length.Name || right.Name != best.Name || !MatchesVariables(replace.Arguments, rest, length)
                || !MatchesVariables(keep.Arguments, rest, best)
                || !TryResolveOrdinaryCallTarget(replace, out _) || !TryResolveOrdinaryCallTarget(keep, out _)
                || !HasListLengthRangeInput(function, 1))
                return false;

            int retain = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitTupleArityGuard(2, 2, failure);
            owner.EmitTuplePart(2, 0, 2);
            EmitProjectionTest(IsAtom, 2, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitAtomListLength(convert);
            owner.Op(IsLess, LabelTag, retain);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum,
                YRegisterTag
            );
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(replace, 2, at);
            Mark(retain);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(keep, 2, at);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGuardedLengthResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || !CanUseEntryTypeFacts() || function.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable result, Value: var producer },
                            Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Greater,
                                        Left: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable measured] } length,
                                        Right: Expr.Literal { Value: Integer threshold }
                                    },
                                    Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append,
                                        Left: Expr.Call { Arguments: [Expr.Variable source, ..] } transform,
                                        Right: var suffix
                                    }
                                },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Variable fallback
                                }
                                ]
                            }
                        ]
                        }
                    }]
                || !DistinctBindings(input, result) || measured.Name != result.Name
                || source.Name != result.Name || fallback.Name != result.Name
                || threshold.Value < 0 || threshold.Value >= ListLengthTypeMaximum
                || !owner.ResolvesErlangBif(length) || !TryResolveOrdinaryCallTarget(transform, out _)
                || transform.Arguments.Count >= FirstReservedXRegister || !TryFoldSourceConstant(suffix, out var end))
            {
                return false;
            }

            Term? appended = null;
            if (producer is Expr.Binary { Operator: ErlangOperators.Append } append)
            {
                if (!TryFoldSourceConstant(append.Right, out var literal) || literal is not Cons)
                {
                    return false;
                }

                Term tail = literal;
                while (tail is Cons cell)
                {
                    tail = cell.Tail;
                }

                if (tail is not Nil)
                {
                    return false;
                }

                appended = literal;
                producer = append.Left;
            }

            if (producer is not Expr.Call call || !MatchesVariables(call.Arguments, input)
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var arguments = new List<Term>();
            foreach (Expr argument in transform.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(argument, out var value))
                {
                    return false;
                }

                arguments.Add(value);
            }

            int retain = Label();
            EmitFrameAllocation(arity: 1, size: 0);
            var at = EmitBranchCall(call, location);
            if (appended is not null)
            {
                owner.EmitConstant(appended, 1);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.EmitCallLine(length, at);
                at = CallLocation(length, at);
            }

            // Successful append to a proper literal proves the complete
            // list. Otherwise a failed length guard returns the input.
            owner.Op(GcBifOne, LabelTag, appended is null ? retain : 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, length.Function, 1));
            if (appended is null)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, ProperListTypeBits);
            }

            owner.Operand(XRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, retain);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(new Integer(threshold.Value + 1));
            for (int i = arguments.Count; i > 0; i--)
            {
                owner.EmitConstant(arguments[i - 1], i);
            }

            EmitBranchCall(transform, at);
            owner.EmitConstant(end, 1);
            EmitAppendTail(0);
            Mark(retain);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitLengthDifference(FunctionDefinition function)
        {
            if (TryEmitGuardedLengthResult(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable maximum],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Plus, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable value, Right: var length
                            } difference, Right: var shift
                        } sum, var pad]
                    } tail
                }]
                || !DistinctBindings(item, maximum) || value.Name != maximum.Name || ReadAtomListLength(length, item) is not { } convert
                || !TryFoldSourceConstant(shift, out var offset) || !TryFoldSourceConstant(pad, out var literal)
                || !TryResolveOrdinaryCallTarget(tail, out _) || !HasListLengthRangeInput(function, 1))
                return false;

            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitAtomListLength(convert);
            owner.EmitArithmeticLine(difference.SourceLine, ref at);
            EmitCheckedArithmetic(difference.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum,
                YRegisterTag
            );
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(sum.SourceLine, ref at);
            EmitCheckedArithmetic(sum.Operator, 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                -ListLengthTypeMaximum,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(offset);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(literal, 1);
            EmitProtectedProjectionTail(tail, 1, at);

            return true;
        }

        private bool TryEmitAugmentedTupleFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable skip, Erlang.Pattern.Variable last], Body: Expr.Call finish },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items.Count: > 0 } tuple],
                        Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable context, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call process },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable tail, Expr.Variable same, Expr.List
                            {
                                Items: [Expr.Tuple result], Tail: Expr.Variable prior
                            }]
                        } next]
                    }
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(last) || !IndependentVariables([skip], last)
                || !MatchesVariables(finish.Arguments, last) || !DistinctBindings(
                    rest,
                    context,
                    acc,
                    computed
                )
                || !IndependentVariables(
                    tuple.Items,
                    rest,
                    context,
                    acc,
                    computed
                ) || tuple.Items.Any(IsWildcard)
                || tuple.Items.Count + 3 >= FirstReservedXRegister
                || !MatchesVariables(process.Arguments, (Erlang.Pattern.Variable)tuple.Items[0], context)
                || tail.Name != rest.Name || same.Name != context.Name || prior.Name != acc.Name
                || !MatchesVariables(result.Items, [.. tuple.Items.Cast<Erlang.Pattern.Variable>(), computed])
                || !new[] { finish, process, next }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int width = tuple.Items.Count;
            int frame = width + 3;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, width, failure);
            EmitFrameAllocation(5, frame);
            SaveOutgoingX(4, width);
            SaveOutgoingX(2, width + 1);
            SaveOutgoingX(1, width + 2);
            for (int i = 0; i < width; i++)
                SaveRequestField(3, i, width - i - 1);

            ReloadOutgoingY(width - 1, 0);
            var at = EmitBranchCall(process, location);
            EmitOwnedRecordHeap(result.Items.Count + 1 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            for (int i = width - 1; i >= 0; i--)
                owner.Operand(YRegisterTag, i);

            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, width + 1);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(width + 2, 1);
            ReloadOutgoingY(width, 0);
            EmitProtectedProjectionTail(next, frame, at);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(finish, location);

            return true;
        }
    }
}
