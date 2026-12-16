using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedKeyLookup(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable key, ..] parameters,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call
                        {
                            DynamicRemote: false, Module: ListModuleNames.Module,
                            Function: ListModuleNames.KeyFind, Arguments: [Expr.Variable searched,
                                Expr.Literal { Value: Integer index }, Expr.Variable list]
                        } lookup,
                        Clauses: [var left, var right],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var x, var y, var z] }],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Error, Arguments: [Expr.Literal reason,
                                    Expr.List { Items: var originals, Tail: null }]
                                } raise
                            }]
                    }
                }]
                || searched.Name != key.Name || list.Name != source.Name || !index.Value.IsOne || lookup.SourceLine <= 0
                || parameters.Count is not (2 or 3) || parameters.Any(p => p is not Erlang.Pattern.Variable)
                || !IsWildcard(x) || !IsWildcard(y) || !IsWildcard(z) || !owner.ResolvesErlangBif(raise)
                || ReadAtomEntryType(function, 1) != AtomTypeBits)
            {
                return false;
            }
            var names = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (left.Patterns is [Erlang.Pattern.Literal])
            {
                (left, right) = (right, left);
            }
            if (!MatchesVariables(originals, names)
                || left is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable matched, Erlang.Pattern.Variable value]
                    }], Body: Expr.Variable result
                }
                || matched.Name != key.Name || result.Name != value.Name || !DistinctBindings([.. names, value])
                || right is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }] })
            {
                return false;
            }
            int arity = names.Length;
            Action fallback;
            if (arity == 3 && right.Body is Expr.Variable arg && arg.Name == names[2].Name)
            {
                fallback = () => ReloadOutgoingY(0, 0);
            }
            else if (TryFoldSourceConstant(right.Body, out var literal))
            {
                fallback = () => owner.EmitConstant(literal, 0);
            }
            else
            {
                return false;
            }

            int empty = Label();
            int caught = Label();
            int invalid = Label();
            EmitBranchFrame(arity, 0, 1);
            owner.Op(TryEnter, YRegisterTag, arity);
            owner.Operand(LabelTag, caught);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(index, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(TryEnd, YRegisterTag, arity);
            owner.Op(IsTuple, LabelTag, empty);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.EmitTypedRegister(1, AtomTypeBits);
            owner.EmitTypedRegister(arity - 2, AtomTypeBits, registerTag: YRegisterTag);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(arity + 1);
            Mark(empty);
            fallback();
            owner.EmitFrameReturn(arity + 1);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, arity);
            EmitOwnedRecordHeap(arity * ConsHeapWords, 0);
            for (int slot = 0; slot < arity; ++slot)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), slot == 0 ? null : 0, slot + 1 == arity ? 1 : 0);
            }
            owner.EmitConstant(reason.Value, 0);
            EmitBranchTail(raise with { Module = ErlangModuleNames.Module }, arity + 1, location);
            Mark(invalid);
            owner.EmitLine(at);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitGuardedNegationChain(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call { Function: AutoImportNames.IsInteger } test,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Less, Left: Expr.Variable compared,
                            Right: Expr.Literal { Value: Integer limit }
                        }
                    },
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Literal prefix, Expr.Call
                        {
                            Arguments: [
                            Expr.Unary { Operator: ErlangOperators.Minus, Operand: Expr.Variable number } negate]
                        } inner]
                    } outer
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Variable original }]
                || IsWildcard(input) || IsWildcard(any) || any.Name != original.Name || !MatchesVariables(test.Arguments, input)
                || !owner.ResolvesErlangBif(test) || compared.Name != input.Name || number.Name != input.Name
                || TermOrderLowerBound(limit) is not long exclusive || exclusive == long.MinValue
                || !TryResolveOrdinaryCallTarget(inner, out _) || !TryResolveOrdinaryCallTarget(outer, out _))
            {
                return false;
            }
            long upper = exclusive - 1;
            int pass = Label();
            owner.Op(IsInteger, LabelTag, pass);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, pass);
            owner.LiteralOperand(new Integer(upper));
            owner.EmitTypedRegister(0, IntegerTypeBits);
            var at = location;
            owner.EmitArithmeticLine(negate.SourceLine, ref at);
            EmitUnaryGc(negate.Operator, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits, upper: upper);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 0);
            at = EmitBranchCall(inner, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            EmitRetiredBranch(outer, 0, at);
            Mark(pass);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitPairConjunction(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                        }], Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Call predicate, Right: Expr.Call next }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Variable tested, Right: var constant
                    }
                }]
                || !DistinctBindings(a, b, rest) || IsWildcard(other) || other.Name != tested.Name || !TryFoldSourceConstant(constant, out var fallback)
                || !MatchesVariables(predicate.Arguments, a, b) || !MatchesVariables(next.Arguments, rest)
                || !TryResolveOrdinaryCallTarget(predicate, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || !BooleanResult(predicate, []))
            {
                return false;
            }
            int stop = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitTupleCheck(1, 2, done);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            var at = EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, stop);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(next, 1, at);
            Mark(stop);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(fallback);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            bool BooleanResult(Expr expression, HashSet<(string, int)> active)
            {
                // Short-circuiting returns a boolean or the right operand. The
                // left operand's error edge remains inside the original call.
                if (expression is Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } logical)
                {
                    return BooleanResult(logical.Right, active);
                }
                if (expression is Expr.Call
                    {
                        Function: AutoImportNames.IsBinary or AutoImportNames.IsList,
                        Arguments.Count: 1
                    } test && owner.ResolvesErlangBif(test))
                {
                    return true;
                }
                if (expression is not Expr.Call { Module: null, DynamicRemote: false } call)
                {
                    return HasBooleanExit(expression, []);
                }
                var key = (call.Function, call.Arguments.Count);
                if (owner.IsDeclaredNative(key) || !localFunctions.TryGetValue(key, out var target))
                {
                    return HasBooleanExit(expression, []);
                }
                if (!active.Add(key))
                {
                    return true;
                }
                bool proven = target.Clauses.All(row => BooleanResult(row.Body, active));
                active.Remove(key);

                return proven;
            }
        }
    }
}
