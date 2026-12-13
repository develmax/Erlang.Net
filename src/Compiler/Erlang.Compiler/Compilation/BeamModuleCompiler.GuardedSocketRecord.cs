using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedConstruction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom first }, Pattern.Variable input,
                    Pattern.Variable saved, Pattern.Variable collection]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Variable initial] } effect,
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom expected }, Pattern.Variable result] },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind,
                                Arguments: [Expr.Literal lookup, Expr.Literal { Value: Integer position }, Expr.Variable list]
                            } find
                        } pair,
                        Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom accepted }, Value: Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                { Items: [Expr.Literal prefix, Expr.Literal key, Expr.Variable field, Expr.Variable last] }]
                            } insert
                        } check,
                        Expr.Tuple { Items: [Expr.Literal wrapper, Expr.RecordConstruction defaults] }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom second }, Pattern.Variable callback,
                    Pattern.Variable reference, Pattern.Variable parent]
                    }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.RecordConstruction record] }
                }]
                || !DistinctBindings(
                    input,
                    saved,
                    collection,
                    result
                ) || !DistinctBindings(callback, reference, parent)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(insert, out _)
                || input.Name != initial.Name || list.Name != collection.Name || field.Name != result.Name || last.Name != saved.Name
                || first.Equals(second) || !expected.Equals(lookup.Value) || position.Value != 1
                || !TryFoldSourceConstant(RecordExpressions.Create(defaults), out var literal)
                || RecordExpressions.Create(record).Items is not [Expr.Literal tag, Expr.Variable retained,
                    Expr.Apply { Function: Expr.Variable fun, Arguments: [Expr.Variable arg, Expr.Variable other] } apply]
                || retained.Name != parent.Name || fun.Name != callback.Name || arg.Name != reference.Name || other.Name != parent.Name)
            {
                return false;
            }

            int direct = Label();
            int indirect = Label();
            int badResult = Label();
            int badPair = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                4,
                failure
            );
            for (int i = 0; i < 4; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            EmitAtomMatrixSelection(
                1,
                failure,
                new[] { (Key: first, Target: direct), (Key: second, Target: indirect) }
                .OrderBy(arm => arm.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(direct);
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(4, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(effect, location);
            owner.EmitConstant(position, 1);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            TrimConsumedInput(1);
            owner.EmitConstant(lookup.Value, 0);
            at = EmitBranchCall(find, at);
            // keyfind/3 has already compared the atom in the first field.
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badPair
            );
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(prefix.Value);
            owner.LiteralOperand(key.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            TrimConsumedInput(0);
            EmitBranchCall(insert, at);
            owner.EmitAtomTest(0, accepted.Name, badResult);
            owner.EmitConstant(new TupleTerm([wrapper.Value, literal]), 0);
            owner.EmitFrameReturn();
            Mark(indirect);
            EmitFrameAllocation(5, 1);
            SaveOutgoingX(4, 0);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitLine(new BeamSourceLocation(location.File, apply.SourceLine));
            owner.Op(CallFun, BeamWire.UnsignedTag, 2);
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitResultWrapper(success, XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitResultFailure(
                badResult,
                new BeamSourceLocation(location.File, check.SourceLine),
                BadMatch,
                0
            );
            EmitResultFailure(
                badPair,
                new BeamSourceLocation(location.File, pair.SourceLine),
                BadMatch,
                0
            );

            return true;
        }

        private bool TryEmitGuardedSocketRecord(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [
                        Pattern.List { Tail: null, Items: [Pattern.Variable pid] }, AliasPattern transportPattern,
                        AliasPattern socketPattern, Pattern.Variable callback, Pattern.Variable table
                    ], Body: Expr.RecordConstruction firstRecord
                } first,
                {
                    Patterns: [
                        Pattern.List { Tail: null, Items: [Pattern.Variable otherPid] }, Pattern.Variable otherTransport,
                        Pattern.Variable otherSocket, Pattern.Variable otherCallback, Pattern.Variable otherTable
                    ], Body: Expr.RecordConstruction secondRecord
                } second
            ] || !TryReadPatternAlias(transportPattern, out var transport, out var literal)
                || literal is not Pattern.Literal { Value: Atom selected }
                || !TryReadPatternAlias(socketPattern, out var socket, out var nested)
                || nested is not Pattern.Tuple
                {
                    Items: [
                    Pattern.Tuple { Items: [Pattern.Variable host, Pattern.Variable port] }, Pattern.Variable handle
                ]
                }
                || !DistinctBindings(
                    pid,
                    transport,
                    socket,
                    callback,
                    table
                )
                || !DistinctBindings(
                    otherPid,
                    otherTransport,
                    otherSocket,
                    otherCallback,
                    otherTable
                )
                || !DistinctBindings(
                    [pid, transport, socket, callback, table, .. new[] { host, port, handle }
                        .Where(variable => variable.Name != VariableScopeNames.Wildcard)]
                )
                || first.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.ExactNotEqual,
                    Left: Expr.Variable firstInput, Right: Expr.Literal { Value: Atom forbidden }
                }
                || second.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.ExactNotEqual,
                    Left: Expr.Variable secondInput, Right: Expr.Literal { Value: Atom otherForbidden }
                }
                || firstInput.Name != table.Name || secondInput.Name != otherTable.Name || !forbidden.Equals(otherForbidden))
            {
                return false;
            }

            var firstFields = ReadSocketRecordFields(
                firstRecord,
                pid,
                transport,
                socket,
                callback,
                table
            );
            var secondFields = ReadSocketRecordFields(
                secondRecord,
                otherPid,
                otherTransport,
                otherSocket,
                otherCallback,
                otherTable
            );
            if (firstFields is null || secondFields is null || !firstFields.SequenceEqual(secondFields))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int general = Label();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                5,
                XRegisterTag,
                6
            );
            owner.EmitNilTest(XRegisterTag, 6, failure);
            owner.Op(ExactEqualTest, LabelTag, general);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(selected);
            owner.EmitTupleCheck(2, 2, general);
            owner.EmitTuplePart(2, 0, 6);
            owner.EmitTupleCheck(6, 2, general);
            EmitRecord(selected);
            Mark(general);
            EmitRecord(null);

            return true;

            void EmitRecord(Atom? selectedTransport)
            {
                owner.Op(ExactNotEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(forbidden);
                owner.Op(TestHeap, BeamWire.UnsignedTag, firstFields.Length + 1);
                owner.Operand(BeamWire.UnsignedTag, 6);
                owner.EmitTupleHeader(XRegisterTag, firstFields.Length);
                foreach (var (register, value) in firstFields)
                {
                    if (register == 1 && selectedTransport is not null)
                    {
                        owner.LiteralOperand(selectedTransport);
                    }
                    else if (value is not null)
                    {
                        owner.LiteralOperand(value);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, register);
                    }
                }

                owner.instructions.WriteByte(Return);
            }
        }

        private static bool TryReadPatternAlias(AliasPattern alias, out Pattern.Variable variable, out Pattern shape)
        {
            if (alias.Right is Pattern.Variable right)
            {
                variable = right;
                shape = alias.Left;

                return true;
            }

            if (alias.Left is Pattern.Variable left)
            {
                variable = left;
                shape = alias.Right;

                return true;
            }

            variable = null!;
            shape = null!;

            return false;
        }

        private static (int Register, Term? Value)[]? ReadSocketRecordFields(
            Expr.RecordConstruction record,
            Pattern.Variable pid,
            Pattern.Variable transport,
            Pattern.Variable socket,
            Pattern.Variable callback,
            Pattern.Variable table
        )
        {
            var registers = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [pid.Name] = 5,
                [transport.Name] = 1,
                [socket.Name] = 2,
                [callback.Name] = 3,
                [table.Name] = 4
            };
            var fields = RecordExpressions.Create(record).Items;
            var result = new (int Register, Term? Value)[fields.Count];
            for (int index = 0; index < fields.Count; index++)
            {
                if (fields[index] is Expr.Variable variable && registers.TryGetValue(variable.Name, out int register))
                {
                    result[index] = (register, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(fields[index], out Term value))
                {
                    result[index] = (-1, value);
                }
                else
                {
                    return null;
                }
            }

            return result;
        }
    }
}
