using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAlternativeProjections(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitProjectedTupleChoice(function),
                2 => TryEmitGuardedCapturedArgument(function, failure),
                3 => TryEmitTaggedComparisonChoice(function, failure),
                _ => false
            };
        }

        // Project only the fields needed by either arm. The identity path keeps x0
        // until the common record test succeeds.
        private bool TryEmitProjectedTupleChoice(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple first], Body: Expr.Variable projection
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple other], Body: var construction
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Variable returned
                }
                ]
                || IsWildcard(input) || input.Name != returned.Name || first.Items.Count != other.Items.Count
                || first.Items.Count < 3 || first.Items[0] is not Erlang.Pattern.Literal { Value: Atom marker }
                || ReadEventRecord(other) is not { Fields.Count: 2 } fields || fields.Tag.Name != marker.Name
                || ReadFoldTuple(construction) is not { } result
                || projection.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int selected = -1;
            int tested = -1;
            Atom? selector = null;
            for (int i = 1; i < first.Items.Count; i++)
            {
                if (first.Items[i] is Erlang.Pattern.Variable wildcard && IsWildcard(wildcard))
                    continue;

                if (selected < 0 && first.Items[i] is Erlang.Pattern.Variable v && v.Name == projection.Name)
                {
                    selected = i;
                }
                else if (tested < 0 && first.Items[i] is Erlang.Pattern.Literal { Value: Atom key })
                {
                    tested = i;
                    selector = key;
                }
                else
                {
                    return false;
                }
            }

            if (selected < 1 || tested <= selected || selector is null
                || !fields.Fields.Values.Contains(selected) || !fields.Fields.Values.Contains(tested))
            {
                return false;
            }

            var values = new List<Action>();
            foreach (var item in result.Items)
            {
                if (item is Expr.Variable field && fields.Fields.TryGetValue(field.Name, out int index))
                    values.Add(() => owner.Operand(XRegisterTag, index == selected ? 1 : 0));
                else if (TryFoldSourceConstant(item, out var value))
                    values.Add(() => owner.LiteralOperand(value));
                else
                    return false;
            }

            int build = Label();
            int pass = Label();
            EmitDetailRecordTest(
                0,
                fields.Count,
                marker,
                pass
            );
            owner.EmitTuplePart(0, selected, 1);
            owner.EmitTuplePart(0, tested, 0);
            owner.EmitAtomTest(0, selector.Name, build);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(build);
            EmitOwnedRecordHeap(values.Count + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, values.Count);
            foreach (var value in values)
                value();

            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(pass);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitGuardedCapturedArgument(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count is < 1 or > 2 || function.Clauses[0] is not
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Guard: { } guard,
                    Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses.Count: > 0 } closure, Expr.Variable forwarded] } call
                }
                || !DistinctBindings(a, b) || !TryResolveOrdinaryCallTarget(call, out _)
                || forwarded.Name != a.Name && forwarded.Name != b.Name)
            {
                return false;
            }

            int capture = forwarded.Name == a.Name ? 1 : 0;
            var captured = capture == 0 ? a : b;
            if (!HasClosureInputs(closure, [a, b], captured))
                return false;

            if (function.Clauses.Count == 1 && IsUnaryEntryTest(guard, AutoImportNames.IsList, capture == 0 ? b : a))
            {
                EmitProjectionTest(IsList, 1 - capture, failure);
                EmitClosureCall();

                return true;
            }

            if (function.Clauses.Count != 2 || capture != 0
                || guard is not Expr.Unary
                {
                    Operator: ErlangOperators.Not,
                    Operand: Expr.Call { Function: AutoImportNames.IsInteger, Arguments: [Expr.Call head] } test
                }
                || !owner.ResolvesErlangBif(test) || !IsUnaryEntryTest(head, AutoImportNames.Hd, b)
                || function.Clauses[1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Call { Arguments: [Expr.Variable initial, Expr.Call transform, Expr.Variable final] } finish
                }
                || !DistinctBindings(left, right) || left.Name != initial.Name || right.Name != final.Name
                || !TryResolveOrdinaryCallTarget(transform, out _) || !MatchesVariables(transform.Arguments, right)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            // hd/1 failure skips the clause. Only a successful projection
            // with a false type test selects the negated guard.
            int accepted = Label();
            int rejected = Label();
            owner.Op(BifOne, LabelTag, rejected);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, head.Function, 1));
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitProjectionTest(IsInteger, 2, accepted);
            owner.Op(Jump, LabelTag, rejected);
            Mark(accepted);
            EmitClosureCall();
            Mark(rejected);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(transform, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitBranchTail(finish, 2, at);

            return true;

            void EmitClosureCall()
            {
                owner.EmitClosureAllocation(1, 2, 1);
                EmitGeneralClosure(
                    closure,
                    heapChecked: true,
                    destination: capture,
                    captureRegisters: new Dictionary<string, int> { [captured.Name] = capture }
                );
                if (capture == 1)
                {
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitPreparedTail(call, location);
            }
        }

        private bool TryEmitTaggedComparisonChoice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns:
                        [
                            Erlang.Pattern.Variable left,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom plain }, Erlang.Pattern.Variable right] },
                            Erlang.Pattern.Variable extra
                        ],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable lhs, Right: Expr.Variable rhs
                    } compare
                },
                {
                    Guard: null,
                    Patterns:
                        [
                            Erlang.Pattern.Variable value,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom alternative }, Erlang.Pattern.Variable ignored] },
                            Erlang.Pattern.Variable argument
                        ],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Literal { Value: Atom expected },
                        Right: Expr.Call { Arguments: [Expr.Call convert, Expr.Variable second, var options] } apply
                    }
                }
                ]
                || CompareAtoms(plain, alternative) <= 0 || !DistinctBindings(left, right) || !IndependentVariables([extra], left, right)
                || !DistinctBindings(value, argument) || !IndependentVariables([ignored], value, argument)
                || lhs.Name != left.Name || rhs.Name != right.Name || argument.Name != second.Name
                || !TryResolveOrdinaryCallTarget(convert, out _) || !MatchesVariables(convert.Arguments, value)
                || !TryResolveOrdinaryCallTarget(apply, out _) || !TryFoldSourceConstant(options, out var flags))
            {
                return false;
            }

            int direct = Label();
            int mapped = Label();
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(1, 0, 3);
            EmitAtomMatrixSelection(3, failure, [(alternative, mapped), (plain, direct)]);
            Mark(direct);
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, compare.Operator, 2));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(mapped);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            var at = EmitBranchCall(convert, location);
            owner.EmitConstant(flags, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitRangeTrim(1, 0);
            EmitBranchCall(apply, at);
            // Any comparison with an atom has identical exact and numeric equality.
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
