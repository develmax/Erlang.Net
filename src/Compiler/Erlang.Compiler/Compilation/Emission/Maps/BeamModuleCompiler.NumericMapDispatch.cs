using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNumericMapDispatch(FunctionDefinition function)
        {
            if (function.Clauses.Count < 5 || function.Clauses[^1] is not { Guard: null } fallback
                || !HasUnconditionalParameters(fallback) || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out var invalid))
            {
                return false;
            }

            var prefixes = new List<(byte Test, Expr.Call Call, Term Literal, bool VariableFirst)>();
            var arms = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            Expr.Match? extraction = null;
            int missing = 0;
            int fail = 0;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadRegisterTypeGuard(clause) is { Register: 1 } guard
                    && clause.Patterns is [Erlang.Pattern.Variable map, Erlang.Pattern.Variable value]
                    && clause.Body is Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable same, Expr.Tuple { Items: [var a, var b] }]
                    } wrap)
                {
                    bool first = a is Expr.Variable;
                    if (arms.Count > 0 || wrap.Function != function.Name || same.Name != map.Name
                        || !DistinctBindings(map, value) || clause.Guard is not Expr.Call test || !owner.ResolvesErlangBif(test)
                        || (first ? a : b) is not Expr.Variable selected || selected.Name != value.Name
                        || !AttributeLiteral.TryNormalizeConstant(first ? b : a, out var constant))
                    {
                        return false;
                    }

                    prefixes.Add((guard.Opcode, wrap, constant, first));
                    continue;
                }

                if (clause.Patterns is not [Erlang.Pattern.Variable state, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field]
                    }] || field.Name == state.Name || IsWildcard(field) || arms.ContainsKey(tag)
                    || clause.Guard is not Expr.Call check || !IsTypeCheck(check, AutoImportNames.IsInteger, field.Name))
                {
                    return false;
                }

                if (AttributeLiteral.TryNormalizeConstant(clause.Body, out var literal))
                {
                    arms.Add(tag, _ =>
                    {
                        owner.EmitConstant(literal, 0);
                        owner.instructions.WriteByte(Return);
                    });
                }
                else if (clause.Body is Expr.Call { Arguments: [Expr.Variable src, Expr.Variable arg] } direct
                    && src.Name == state.Name && arg.Name == field.Name && !IsWildcard(state)
                    && TryResolveOrdinaryCallTarget(direct, out var target))
                {
                    arms.Add(tag, _ => EmitRegisterTailTarget(direct with { Module = target }, 2, owner.lastEmittedLine));
                }
                else if (extraction is null && clause.Body is Expr.Sequence
                {
                    Items: [
                            Expr.Match
                    {
                        Pattern: MapPattern
                        {
                            Fields: [
                                { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable bound }
                                ]
                        }, Value: Expr.Variable input
                    } match,
                            Expr.Call
                    {
                        Arguments: [Expr.Variable retained, Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                            Left: Expr.Variable current, Right: Expr.Variable offset
                        } operation]
                    } call
                        ]
                } && DistinctBindings(state, field, bound) && input.Name == state.Name
                    && retained.Name == state.Name && current.Name == bound.Name && offset.Name == field.Name
                    && TryResolveOrdinaryCallTarget(call, out var module))
                {
                    extraction = match;
                    arms.Add(
                        tag,
                        _ =>
                    {
                        if (!HasClosedMapSource(function))
                        {
                            EmitMapTypeTest(0, missing);
                        }
                        EmitKnownMapFields(
                            XRegisterTag,
                            0,
                            missing,
                            (key, XRegisterTag, 2)
                        );
                        var previous = owner.lastEmittedLine;
                        owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                        EmitCheckedArithmetic(operation.Operator, 3);
                        owner.Operand(XRegisterTag, 2);
                        owner.EmitTypedRegister(1, IntegerTypeBits);
                        owner.Operand(XRegisterTag, 1);
                        EmitRegisterTailTarget(call with { Module = module }, 2, previous);
                    }
                    );
                }
                else
                {
                    return false;
                }
            }

            if (prefixes.Count == 0 || arms.Count < 2 || extraction is null)
            {
                return false;
            }

            foreach (var prefix in prefixes)
            {
                int next = Label();
                owner.Op(prefix.Test, LabelTag, next);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(3, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                if (prefix.VariableFirst)
                {
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(prefix.Literal);
                }
                else
                {
                    owner.LiteralOperand(prefix.Literal);
                    owner.Operand(XRegisterTag, 1);
                }
                EmitRegisterTailTarget(prefix.Call, 2);
                Mark(next);
            }

            var ordered = arms.Reverse().Select(pair => (pair.Key, Emit: pair.Value, Target: Label())).ToArray();
            fail = Label();
            missing = Label();
            EmitTupleArityGuard(1, 2, fail);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitAtomMatrixSelection(2, fail, ordered.Reverse().Select(item => (item.Key, item.Target)));
            foreach (var arm in ordered)
            {
                Mark(arm.Target);
                owner.Op(IsInteger, LabelTag, fail);
                owner.Operand(XRegisterTag, 1);
                arm.Emit(fail);
            }

            Mark(fail);
            owner.EmitConstant(invalid, 0);
            owner.instructions.WriteByte(Return);
            Mark(missing);
            if (extraction.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(extraction.PreprocessorFile, extraction.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool HasNumericSecondInput(FunctionDefinition function)
        {
            if (owner.HasNumericEntryFact((function.Name, function.Arity), 1))
            {
                return true;
            }

            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (call.Arguments[1] is Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus })
                {
                    seed = true;

                    return true;
                }
                if (call.Arguments[1] is not Expr.Variable input)
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, call))
                    {
                        continue;
                    }
                    if (clause.Guard is Expr.Call check && IsTypeCheck(check, AutoImportNames.IsInteger, input.Name))
                    {
                        seed = true;

                        return true;
                    }

                    return caller == function && clause.Patterns[1] is Erlang.Pattern.Variable second && input.Name == second.Name;
                }

                return false;
            }
            ) && seed;
        }

        private bool TryEmitBoundedPaddingLoop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern first, Erlang.Pattern.Variable desired],
                    Body: Expr.Tuple { Items: [Expr.Literal constant, Expr.Variable kept, Expr.Variable result] }
                },
                {
                    Patterns: [AliasPattern second, Erlang.Pattern.Variable limit],
                    Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable lower, Right: Expr.Variable upper },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable count,
                            Value: Expr.Call
                            {
                                Function: AutoImportNames.Min, Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable top, Right: Expr.Variable origin
                                } delta, var bound]
                            } minimum
                        },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable data, Expr.Bits
                                {
                                    Segments: [
                                    {
                                        Value: Expr.Literal { Value: Integer fill }, Size: Expr.Variable width,
                                        Type: BitSegmentTypes.Integer, Signed: false, Endian: BitByteOrders.Big
                                    } segment]
                                } bits]
                            } write,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable next]
                                }],
                                Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable changed, Expr.Variable same] } loop
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable propagate }
                            ]
                        }
                    ]
                    }
                },
                {
                    Patterns: [MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom endKey }, Value: Erlang.Pattern.Variable last }
                    ]
                    }, Erlang.Pattern.Variable target],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable greater, Right: Expr.Variable smaller },
                    Body: var invalid
                }
            ] || !TryReadPatternAlias(first, out var state, out var shape) || !DistinctBindings(state, desired)
                || shape is not MapPattern
                {
                    Fields: [
                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable equal }
                ]
                } || equal.Name != desired.Name || kept.Name != state.Name || result.Name != desired.Name
                || !TryReadPatternAlias(second, out var input, out var pattern)
                || pattern is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom middleKey }, Value: Erlang.Pattern.Variable field }
                ]
                } || !middleKey.Equals(key) || !endKey.Equals(key)
                || !DistinctBindings(
                    input,
                    field,
                    limit,
                    count,
                    next
                ) || !DistinctBindings(
                    input,
                    field,
                    limit,
                    count,
                    other
                )
                || lower.Name != field.Name || upper.Name != limit.Name || top.Name != limit.Name || origin.Name != field.Name
                || !owner.ResolvesErlangBif(minimum) || !ReadBound(bound, out long maximum) || maximum < 0
                || data.Name != input.Name || width.Name != count.Name || segment.Unit != BitSyntaxDefaults.BinaryUnit
                || !TryResolveOrdinaryCallTarget(write, out var module)
                || loop.Function != function.Name || changed.Name != next.Name || same.Name != limit.Name
                || propagate.Name != other.Name || !DistinctBindings(last, target) || greater.Name != last.Name || smaller.Name != target.Name
                || !AttributeLiteral.TryNormalizeConstant(invalid, out var error) || !HasNumericSecondInput(function))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int compare = Label();
            int failed = Label();
            int greaterThan = Label();
            EmitMapTypeTest(0, info);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                info,
                (key, XRegisterTag, 2)
            );
            owner.Op(ExactEqualTest, LabelTag, compare);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(constant.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(compare);
            owner.Op(IsLess, LabelTag, greaterThan);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(1, NumberTypeBits);

            // Nothing except a number sorts below a number. A successful
            // comparison proves both operands numeric, not necessarily integral.
            var line = location;
            owner.EmitArithmeticLine(delta.SourceLine, ref line);
            EmitCheckedArithmetic(delta.Operator, 3);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, minimum.Function, 2));
            owner.EmitTypedRegister(2, NumberTypeBits);
            owner.LiteralOperand(Term.I(maximum));
            owner.Operand(XRegisterTag, 2);
            owner.EmitArithmeticLine(bits.SourceLine, ref line);
            owner.BeginBinaryConstruction(
                0,
                3,
                segment.Unit,
                2,
                1
            );
            owner.EmitBinarySegmentPrefix(
                segment.Type,
                1,
                segment.Unit,
                segment.Endian
            );
            owner.LiteralOperand(fill);
            owner.EmitTypedRegister(2, NumberTypeBits, upper: maximum);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitEntryCall(new EntryCall(
                write,
                module,
                [],
                []
            ), line);
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                ok,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitPreparedFrameTail(new EntryCall(
                loop,
                null,
                [],
                []
            ), CallLocation(write, line), 1);
            Mark(failed);
            owner.EmitFrameReturn(1);
            Mark(greaterThan);
            owner.Op(IsLess, LabelTag, info);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(error, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
