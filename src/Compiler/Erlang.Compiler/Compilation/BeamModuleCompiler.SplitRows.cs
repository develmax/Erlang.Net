using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasNoLiveCaptures(Expr.Fun closure, IEnumerable<Erlang.Pattern.Variable> visible)
        {
            var bindings = visible.Where(variable => !IsWildcard(variable)).Select(variable => variable.Name)
                .Distinct(StringComparer.Ordinal).ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            try
            {
                return ClosureCaptures.Capture(closure, bindings).Count == 0;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        private void EmitClosedArgumentPair(Expr.Fun closure)
        {
            owner.EmitClosureAllocation(0, 1, 1);
            var previous = variables;
            variables = new Dictionary<string, int>(StringComparer.Ordinal);
            EmitGeneralClosure(closure, heapChecked: true, destination: 1);
            variables = previous;
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitClosedPredicate(FunctionDefinition function)
        {
            if (function.Arity != 1 || !CanUseEntryTypeFacts() || function.IsInlineFailure)
            {
                return false;
            }
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable variable],
                    Body: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }
                }]
                && !IsWildcard(variable) && ReadInclusiveListIntegerBound(a, variable.Name, true) is long min
                && ReadInclusiveListIntegerBound(b, variable.Name, false) is long max && min <= max)
            {
                int reject = Label();
                owner.Op(IsGreaterOrEqual, LabelTag, reject);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(new Integer(min));
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                owner.LiteralOperand(new Integer(max));
                owner.EmitTypedRegister(0, AnyTypeBits, lower: min);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                Mark(reject);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));

                return true;
            }

            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: Expr.Literal seed },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument], Body: Expr.Call
                    {
                        Arguments: [
                    Expr.Fun { SelfName: null } closure, Expr.Variable input]
                    } run
                }]
                || !IsEmptyListPattern(empty) || IsWildcard(argument) || input.Name != argument.Name
                || !HasNoLiveCaptures(closure, [argument]) || !TryResolveOrdinaryCallTarget(run, out _))
            {
                return false;
            }

            int invoke = Label();
            owner.EmitNilTest(XRegisterTag, 0, invoke);
            owner.EmitLiteralReturn(seed.Value);
            Mark(invoke);
            EmitClosedArgumentPair(closure);
            EmitPreparedTail(run, location);

            return true;
        }

        private bool TryEmitTypedSingleton(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: null }], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable list], Body: Expr.Call
                    {
                        Arguments: [
                    Expr.Variable input, Expr.Literal argument]
                    } next
                }]
                || IsWildcard(element) || same.Name != element.Name || IsWildcard(list) || input.Name != list.Name
                || !TryResolveOrdinaryCallTarget(next, out _) || owner.IsDeclaredNative((function.Name, 1))
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, call) =>
                {
                    if (call.Arguments is not [Expr.List { Items.Count: > 0 } cons])
                    {
                        return false;
                    }
                    if (cons.Tail is null || IsNilExpression(cons.Tail))
                    {
                        return true;
                    }
                    if (cons.Tail is not Expr.Variable tail)
                    {
                        return false;
                    }

                    var row = caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, call));
                    if (row is null)
                    {
                        return false;
                    }
                    int parameter = FindAtomParameter(row.Patterns, tail.Name);

                    return parameter >= 0 && HasProperListEntry(caller, parameter, followForwarding: true);
                }
                ))
            {
                return false;
            }

            int more = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(IsNil, LabelTag, more);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(more);
            owner.EmitConstant(argument.Value, 1);
            EmitPreparedTail(next, location);

            return true;
        }

        private bool TryEmitSplitRows(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 3 || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, var skip, Erlang.Pattern.Variable first], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var nil], Tail: null }, var ignore,
                        Erlang.Pattern.Variable second], Body: Expr.Variable returned
                },
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable key],
                            Tail: Erlang.Pattern.Variable part
                        }], Tail: Erlang.Pattern.Variable rest
                    },
                        Erlang.Pattern.Variable stack, Erlang.Pattern.Variable carried],
                    Guard: Expr.GuardAlternatives { Items: var choices },
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable next, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable tail },
                            Expr.Variable unchanged]
                    } accumulate
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: Erlang.Pattern.Variable rows },
                            Erlang.Pattern.Variable buffer, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable whole, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable prior }]
                            } fold
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Variable left, Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker], Tail: Erlang.Pattern.Variable right }]
                            },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.SplitWith,
                                DynamicRemote: false, Arguments: [Expr.Fun { SelfName: null } predicate, Expr.Variable source]
                            } split
                        } check,
                            Expr.Call
                        {
                            Arguments: [Expr.Variable again, var seed, Expr.Call
                            {
                                Arguments: [
                                Expr.Call { Arguments: [Expr.Call prepare] } map, Expr.Call trim, Expr.Variable saved]
                            } combine]
                        } recurse]
                    }
                }]
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(nil)
                || !IndependentVariables([skip], first) || !IndependentVariables([ignore], second)
                || IsWildcard(first) || IsWildcard(second) || first.Name != same.Name || second.Name != returned.Name
                || !DistinctBindings(
                    key,
                    part,
                    rest,
                    stack,
                    carried
                ) || next.Name != rest.Name || item.Name != part.Name
                || tail.Name != stack.Name || unchanged.Name != carried.Name || choices.Count < 2
                || choices.Any(test => test is not Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual,
                    Left: Expr.Variable selector, Right: Expr.Literal { Value: Integer }
                } || selector.Name != key.Name)
                || !DistinctBindings(
                    row,
                    rows,
                    buffer,
                    state,
                    whole,
                    left,
                    right
                ) || current.Name != row.Name || prior.Name != buffer.Name
                || source.Name != whole.Name || again.Name != rows.Name || !IsNilExpression(seed)
                || !MatchesVariables(prepare.Arguments, left) || !MatchesVariables(trim.Arguments, right) || saved.Name != state.Name
                || !HasNoLiveCaptures(predicate, [row, rows, buffer, state, whole])
                || new[] { accumulate, fold, prepare, map, trim, combine, recurse }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int continuation = Label();
            int testEmpty = Label();
            int process = Label();
            int end = Label();
            int done = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(3, testEmpty);
            owner.EmitListParts(
                3,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            for (int i = 0; i < choices.Count; i++)
            {
                bool last = i == choices.Count - 1;
                owner.Op(last ? NumericEqualTest : NumericNotEqualTest, LabelTag, last ? process : continuation);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(((Expr.Literal)((Expr.Binary)choices[i]).Right).Value);
            }
            Mark(continuation);
            EmitOwnedRecordHeap(ConsHeapWords, 6);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 1, 1);
            EmitPreparedTail(accumulate, location);
            Mark(testEmpty);
            owner.EmitNilTest(XRegisterTag, 3, process);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            Mark(process);
            EmitFrameAllocation(4, 3, ConsHeapWords);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 0);
            var at = EmitBranchCall(fold, location);
            EmitClosedArgumentPair(predicate);
            at = EmitBranchCall(split, at);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitNonemptyList(1, invalid);
            owner.EmitListParts(
                1,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(marker.Value);
            owner.EmitTuplePart(0, 0, 0);
            at = EmitBranchCall(prepare, at);
            at = EmitBranchCall(map, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(trim, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(combine, at);
            owner.EmitConstant(Nil.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(recurse, 1, at);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            EmitRowFailure(
                invalid,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
