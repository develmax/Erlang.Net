using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RelocationBranch(Expr.Call Tail, Action Emit);

        private bool HasNumericRelocationInputs(FunctionDefinition function, Expr.Call next, Expr.Call restart)
        {
            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(call, next) || ReferenceEquals(call, restart))
                {
                    return true;
                }
                if (owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }
                if (call.Arguments[1] is Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus }
                    or Expr.Literal { Value: Integer or FloatTerm })
                {
                    seed = true;

                    return true;
                }

                // Only a successful body edge can use a proof from the head guard.
                if (call.Arguments[1] is Expr.Variable limit && caller.Clauses.Any(row =>
                    ReferenceEquals(row.Body, call) && row.Guard is { } guard &&
                    (IsDirectStateBif(guard, AutoImportNames.IsInteger, limit.Name)
                        || IsDirectStateBif(guard, AutoImportNames.IsNumber, limit.Name))))
                {
                    seed = true;

                    return true;
                }

                return false;
            }
            ) && seed;
        }

        private bool TryEmitMapRelocation(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable limit],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Less, Left: Expr.Variable first, Right: Expr.Literal { Value: Integer floor }
                    }, Body: var denied
                } low,
                {
                    Guard: null, Patterns: [var mapShape, Erlang.Pattern.Variable desired],
                    Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable original, Expr.Variable value] }
                },
                var forward, var reset
            ]
                || !HasUnconditionalParameters(low) || IsWildcard(limit) || first.Name != limit.Name
                || floor.Value < long.MinValue || floor.Value > long.MaxValue || !AttributeLiteral.TryNormalizeConstant(denied, out var reject)
                || ReadAliasedMapCell(mapShape) is not { } cell || cell.Value.Name != desired.Name
                || original.Name != cell.Map.Name || value.Name != desired.Name
                || ReadRelocationBranch(forward, cell.Key, ErlangOperators.Less) is not { } advance
                || ReadRelocationBranch(reset, cell.Key, ErlangOperators.Greater) is not { } rewind
                || ReadForwardRelocation(
                    function,
                    forward.Body,
                    advance.Map,
                    advance.Current,
                    advance.Limit,
                    (long)floor.Value
                ) is not { } up
                || ReadResetRelocation(
                    function,
                    reset.Body,
                    rewind.Map,
                    rewind.Current,
                    rewind.Limit,
                    cell.Key
                ) is not { } down
                || !HasNumericRelocationInputs(function, up.Tail, down.Tail))
            {
                return false;
            }

            int valid = Label();
            int compare = Label();
            int lower = Label();
            long minimum = (long)floor.Value;
            owner.Op(IsLess, LabelTag, valid);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.LiteralOperand(floor);
            owner.EmitLiteralReturn(reject);
            Mark(valid);
            EmitMapTypeTest(0, failure);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (cell.Key, XRegisterTag, 2)
            );
            owner.Op(ExactEqualTest, LabelTag, compare);
            owner.EmitTypedRegister(1, NumberTypeBits, lower: minimum);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(same.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(compare);
            owner.Op(IsLess, LabelTag, lower);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(1, NumberTypeBits, lower: minimum);
            up.Emit();

            Mark(lower);
            owner.Op(IsLess, LabelTag, failure);
            owner.EmitTypedRegister(1, NumberTypeBits, lower: minimum);
            // The failure edge of Current < Limit also bounds Current from below.
            owner.EmitTypedRegister(2, AnyTypeBits, lower: minimum);
            down.Emit();

            return true;
        }

        private static (Erlang.Pattern.Variable Map, Erlang.Pattern.Variable Current, Erlang.Pattern.Variable Limit)? ReadRelocationBranch(
            Clause clause, Atom key, string comparison
        )
        {
            if (clause is not
                {
                    Patterns: [var shape, Erlang.Pattern.Variable limit],
                    Guard: Expr.Binary { Left: Expr.Variable left, Right: Expr.Variable right } guard
                }
                || guard.Operator != comparison || ReadAliasedMapCell(shape) is not { } state || !state.Key.Equals(key)
                || !DistinctBindings(state.Map, state.Value, limit) || left.Name != state.Value.Name || right.Name != limit.Name)
            {
                return null;
            }

            return (state.Map, state.Value, limit);
        }

        private RelocationBranch? ReadForwardRelocation(
            FunctionDefinition function,
            Expr body,
            Erlang.Pattern.Variable map,
            Erlang.Pattern.Variable current,
            Erlang.Pattern.Variable limit,
            long floor
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [
                            Expr.Variable source, Expr.Call
                        {
                            Function: AutoImportNames.Min, DynamicRemote: false,
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable desired, Right: Expr.Variable old
                            } difference, var cap]
                        } min
                        ]
                    } read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable next, Erlang.Pattern.Variable unused]
                        }],
                        Body: Expr.Call { Module: null, DynamicRemote: false } tail
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }],
                        Body: Expr.Tuple { Items: [Expr.Literal done, Expr.Variable saved, Expr.Variable last] }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                    ]
                }
                || !owner.ResolvesErlangBif(min) || !TryResolveOrdinaryCallTarget(read, out var module)
                || !AttributeLiteral.TryNormalizeConstant(cap, out var bound)
                || source.Name != map.Name || desired.Name != limit.Name || old.Name != current.Name
                || !DistinctBindings(
                    map,
                    current,
                    limit,
                    next
                ) || !IsWildcard(unused) && !DistinctBindings(
                    map,
                    current,
                    limit,
                    next,
                    unused
                )
                || !MatchesVariables(tail.Arguments, next, limit) || function.Name != tail.Function
                || saved.Name != map.Name || last.Name != current.Name || !DistinctBindings(
                    map,
                    current,
                    limit,
                    other
                )
                || other.Name != identity.Name)
            {
                return null;
            }

            return new(
                tail,
                () =>
            {
                int atom = Label();
                int fallback = Label();
                var at = location;
                EmitAccumulatorOperation(
                    difference,
                    3,
                    () =>
                {
                    owner.EmitTypedRegister(1, NumberTypeBits, lower: floor);
                    owner.EmitTypedRegister(2, NumberTypeBits);
                },
                    3,
                    ref at
                );
                EmitFrameAllocation(4, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Min, 2));
                owner.EmitTypedRegister(3, NumberTypeBits);
                owner.LiteralOperand(bound);
                owner.Operand(XRegisterTag, 1);
                at = EmitBranchCall(read with { Module = module }, at);
                owner.Op(IsTuple, LabelTag, atom);
                owner.Operand(XRegisterTag, 0);
                EmitProvenTupleTag(
                    0,
                    tag,
                    3,
                    fallback
                );
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(1, 1);
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    null,
                    [],
                    []
                ), at, 3);
                Mark(atom);
                owner.EmitAtomTest(0, stop.Name, fallback);
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(done.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(3);
                Mark(fallback);
                owner.EmitFrameReturn(3);
            }
            );
        }

        private RelocationBranch? ReadResetRelocation(
            FunctionDefinition function,
            Expr body,
            Erlang.Pattern.Variable map,
            Erlang.Pattern.Variable current,
            Erlang.Pattern.Variable limit,
            Atom key
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: MapPattern shape, Value: Expr.Variable input } match,
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.RecordAccess { Value: Expr.Variable handle }, _, _] } invoke,
                        Clauses: [
                        {
                            Guard: null, Patterns: [var expected],
                            Body: Expr.Sequence
                            {
                                Items: [
                                            Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal { Value: Atom accepted },
                                    Value: Expr.Apply { Function: Expr.Variable callback, Arguments.Count: 0 } reset
                                },
                                            Expr.Call { Arguments: [Expr.Variable target] } notify,
                                            Expr.Call
                                {
                                    DynamicRemote: false, Module: null, Arguments: [
                                                    Expr.Map
                                    {
                                        Base: Expr.Variable original,
                                        Fields: [{ Exact: false, Key: Expr.Literal column, Value: var replacement }]
                                    }, Expr.Variable end
                                                ]
                                } tail
                                        ]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable identity }
                            ]
                    }
                    ]
                }
                || input.Name != map.Name || original.Name != map.Name || end.Name != limit.Name || !column.Value.Equals(key)
                || tail.Function != function.Name || !AttributeLiteral.TryNormalizeConstant(replacement, out var value)
                || ReadAtomMapFields(shape) is not { Length: 3 } fields || !DistinctBindings([map, current, limit, other, .. fields.Select(p => p.Variable)])
                || !DistinctBindings(
                    new Erlang.Pattern.Variable(handle.Name),
                    new Erlang.Pattern.Variable(callback.Name),
                    new Erlang.Pattern.Variable(target.Name)
                )
                || other.Name != identity.Name || ReadAppliedComparison(expected) is not { } required
                || ReadRecordApplyTarget(invoke, handle.Name) is not { Arguments: [var literal] } method
                || !AttributeLiteral.TryNormalizeConstant(literal, out var argument)
                || !TryResolveOrdinaryCallTarget(notify, out var module))
            {
                return null;
            }

            var keys = fields.ToDictionary(p => p.Variable.Name, p => p.Key, StringComparer.Ordinal);
            if (!keys.TryGetValue(handle.Name, out var receiver) || !keys.TryGetValue(callback.Name, out var action)
                || !keys.TryGetValue(target.Name, out var buffer))
            {
                return null;
            }

            return new(
                tail,
                () =>
            {
                int missing = Label();
                int bad = Label();
                int unchanged = Label();
                int error = Label();
                EmitKnownMapFields(
                    XRegisterTag,
                    0,
                    missing,
                    (buffer, XRegisterTag, 2),
                    (receiver, XRegisterTag, 3),
                    (action, XRegisterTag, 4)
                );
                owner.EmitRecordTest(
                    bad,
                    XRegisterTag,
                    3,
                    Term.A(method.Access.Name),
                    method.Access.Arity
                );
                EmitFrameAllocation(5, 4);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitTuplePart(3, method.Access.Index, 0);
                owner.EmitConstant(argument, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 3);
                owner.EmitConstant(method.Method, 3);
                var at = EmitPreparedApply(
                    invoke,
                    2,
                    null,
                    location
                );
                owner.Op(ExactEqualTest, LabelTag, unchanged);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(required);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
                owner.EmitArithmeticLine(reset.SourceLine, ref at);
                owner.Op(CallFun, BeamWire.UnsignedTag, 0);
                owner.EmitAtomTest(0, accepted.Name, error);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 2);
                var previous = EmitBranchCall(notify with { Module = module }, at);
                EmitMapInstruction(
                    false,
                    0,
                    1,
                    0,
                    1,
                    sourceTag: YRegisterTag
                );
                owner.LiteralOperand(key);
                owner.LiteralOperand(value);
                ReloadOutgoingY(0, 1);
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    null,
                    [],
                    []
                ), previous, 2);
                Mark(unchanged);
                owner.EmitFrameReturn(4);
                Mark(error);
                owner.EmitLine(at);
                owner.Op(BadMatch, XRegisterTag, 0);
                EmitColumnRecordFailure(
                    bad,
                    method.Access,
                    XRegisterTag,
                    3
                );
                EmitColumnMatchFailure(
                    missing,
                    match,
                    XRegisterTag,
                    0
                );
            }
            );
        }
    }
}
