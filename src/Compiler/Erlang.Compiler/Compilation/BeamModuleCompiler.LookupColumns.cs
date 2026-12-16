using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAtomComparisonColumns(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 3)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, (Term Constant, string Relation)>(AtomDispatchOrder);
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input],
                        Body: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual or ErlangOperators.Greater,
                            Right: Expr.Variable right, Left: var left
                        } test
                    } || IsWildcard(input) || input.Name != right.Name || !AttributeLiteral.TryNormalizeConstant(left, out var value)
                    || !rows.TryAdd(key, (value, test.Operator == ErlangOperators.LessOrEqual
                        ? ErlangOperators.GreaterOrEqual : ErlangOperators.Less)))
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            var arms = rows.Reverse().Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            EmitAtomMatrixSelection(0, failure, arms.Reverse().Select(arm => (arm.Key, arm.Target)));
            foreach (var (_, (constant, operation), target) in arms)
            {
                Mark(target);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 2));
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(constant);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitSingletonProductLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable key],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var project] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Tuple tuple], Tail: null
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable selected] }
                        },
                        { Guard: null, Patterns: [var nil], Body: var missing }
                        ]
                    } choice
                }
            ] || !DistinctBindings(table, key) || !IsEmptyListPattern(nil) || source.Name != table.Name
                || !TryResolveOrdinaryCallTarget(read, out var module)
                || ReadProjectionChain(project, key.Name) is not { Length: > 0 } projection
                || ReadNestedFailure(missing, key.Name) is not { } failure
                || tuple.Items.Count < 1 || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int field = -1;
            var names = new HashSet<string>(StringComparer.Ordinal) { key.Name, table.Name };
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                {
                    continue;
                }
                if (tuple.Items[i] is not Erlang.Pattern.Variable binding || !BindOnce(names, binding))
                {
                    return false;
                }
                if (selected.Name == binding.Name)
                {
                    field = i;
                }
            }
            if (field < 0)
            {
                return false;
            }

            int empty = Label();
            int invalid = Label();
            EmitBranchFrame(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitProjectionChain(projection);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            var end = EmitBranchCall(read with { Module = module }, at);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, tuple.Items.Count, invalid);
            owner.EmitNilTest(XRegisterTag, 2, invalid);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, field, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            EmitNestedFailure(failure, 0, 2);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice) is { } line && line != end ? line : null);

            return true;
        }

        private static (Term Tag, Term Reason)? ReadNestedFailure(Expr result, string key) =>
            result is Expr.Tuple
            {
                Items: [Expr.Literal tag, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable input] }]
            } && input.Name == key ? (tag.Value, reason.Value) : null;

        private void EmitNestedFailure((Term Tag, Term Reason) failure, int slot, int frame)
        {
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Reason);
            owner.Operand(YRegisterTag, slot);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitPredicateLookup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable table, Erlang.Pattern.Variable key, Erlang.Pattern.Variable level],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable projection, Value: var project },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable input] }, Expr.Literal option
                            ]
                            } read,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var missing },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable hit],
                                Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable query, Expr.Variable found] } test } choice
                            }
                            ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                table,
                key,
                level,
                projection,
                hit
            ) || input.Name != projection.Name
                || query.Name != level.Name || hit.Name != found.Name
                || !TryResolveOrdinaryCallTarget(read, out var module)
                || ReadProjectionChain(project, key.Name) is not { Length: > 0 } chain
                || ReadNestedFailure(missing, key.Name) is not { } failure
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [Expr.Variable handle, Expr.Variable arg] } tail
                || handle.Name != table.Name || arg.Name != key.Name || no is not Expr.Literal rejected
                || !TryResolveOrdinaryCallTarget(tail, out var target)
                || !TryResolveOrdinaryCallTarget(test, out var predicate)
                || !(ProjectionReturnsBoolean(new(
                    test,
                    predicate,
                    [],
                    []
                ))
                    || predicate is null && localFunctions.TryGetValue((test.Function, 2), out var definition)
                        && !owner.IsDeclaredNative((test.Function, 2)) && !definition.IsInlineFailure && definition.Clauses.Count != 0
                        && definition.Clauses.All(row => row.Body is Expr.Binary
                        {
                            Operator: ErlangOperators.GreaterOrEqual or ErlangOperators.LessOrEqual
                                or ErlangOperators.Greater or ErlangOperators.Less
                        })))
            {
                return false;
            }

            int present = Label();
            int denied = Label();
            EmitBranchFrame(3, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitProjectionChain(chain);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(option.Value, 1);
            at = EmitBranchCall(read with { Module = module }, at);
            owner.EmitAtomTest(0, absent.Name, present);
            EmitNestedFailure(failure, 1, 3);
            Mark(present);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(test with { Module = predicate }, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, denied);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                target,
                [],
                []
            ), at, 3);
            Mark(denied);
            owner.EmitConstant(rejected.Value, 0);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
