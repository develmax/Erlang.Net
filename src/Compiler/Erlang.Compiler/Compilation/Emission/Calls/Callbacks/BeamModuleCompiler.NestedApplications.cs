using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedApplicationColumns(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity != 1 || owner.IsDeclaredNative((function.Name, 1)))
                return false;

            return TryEmitMonitorTransfer(function, failure) || TryEmitMixedApplication(function);
        }

        private bool TryEmitMonitorTransfer(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: var pidTest, Patterns: [Erlang.Pattern.Variable target],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Call
                        {
                            Function: AutoImportNames.Monitor,
                            Arguments: [Expr.Literal category, Expr.Variable input]
                        } monitor]
                    } next
                },
                {
                    Guard: var refTest, Patterns: [Erlang.Pattern.Variable reference],
                    Body: Expr.Receive
                    {
                        After: null, Timeout: null,
                        Clauses: [{ Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable returned }]
                    }
                }
                ]
                || IsWildcard(target) || IsWildcard(reference) || target.Name != input.Name || next.Function != function.Name
                || !IsUnaryEntryTest(pidTest, AutoImportNames.IsPid, target) || !IsUnaryEntryTest(refTest, AutoImportNames.IsReference, reference)
                || !owner.ResolvesErlangBif(monitor)
                || !TryReadPatternAlias(alias, out var message, out var shape)
                || !DistinctBindings(message, reference) || returned.Name != message.Name
                || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key,
                    Erlang.Pattern.Literal { Value: Atom kind }, ..]
                } tuple || key.Name != reference.Name
                || !tuple.Items.Skip(3).All(IsWildcard))
                return false;

            int existing = Label();
            int scan = Label();
            int advance = Label();
            int wait = Label();
            int rejected = Label();
            EmitProjectionTest(IsPid, 0, existing);
            EmitFrameAllocation(1, 1);
            owner.Op(ReceiveMarkerClear, XRegisterTag, 0);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(category.Value, 0);
            var site = EmitBranchCall(monitor, location);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitProtectedProjectionTail(next, 1, site);
            Mark(existing);
            EmitProjectionTest(IsReference, 0, rejected);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.Op(ReceiveMarkerUse, XRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                advance
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            owner.EmitAtomTest(2, kind.Name, advance);
            owner.Op(ExactEqualTest, LabelTag, advance);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(1);
            Mark(advance);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
            Mark(rejected);
            owner.Op(ReceiveMarkerClear, XRegisterTag, 0);
            JumpTo(failure);

            return true;
        }

        private bool TryEmitMixedApplication(FunctionDefinition function)
        {
            if (function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items:
                        [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c]
                    }], Body: var direct
                },
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.Variable z] }],
                        Tail: Erlang.Pattern.Variable extra
                    }], Body: var indirect
                },
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.List
                        { Items: [Erlang.Pattern.Variable nested], Tail: Erlang.Pattern.Variable xs }],
                        Tail: Erlang.Pattern.Variable ys
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [Expr.Variable original], Tail: Expr.Binary
                            { Operator: ErlangOperators.Append, Left: Expr.Variable l, Right: Expr.Variable r } join
                        }]
                    } rebuild
                },
                { Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }], Body: var pair },
                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable only] }], Body: Expr.Call unwrap },
                { Patterns: [Erlang.Pattern.Variable input], Body: var final }
                ]
                || !DistinctBindings(a, b, c) || !DistinctBindings(
                    x,
                    y,
                    z,
                    extra
                ) || !DistinctBindings(nested, xs, ys)
                || !IndependentVariables([tail], head) || IsWildcard(head) || IsWildcard(only) || IsWildcard(input)
                || nested.Name != original.Name || l.Name != ys.Name || r.Name != xs.Name
                || !TryResolveOrdinaryCallTarget(rebuild, out _) || !TryResolveOrdinaryCallTarget(unwrap, out _)
                || !MatchesVariables(unwrap.Arguments, only))
                return false;

            Action applyDirect;
            Action applyIndirect;
            Action applyPair;
            Action applyFinal;
            if (direct is Expr.Call explicitCall && IsApplyBif(explicitCall) && MatchesVariables(
                explicitCall.Arguments,
                a,
                b,
                c
            )
                && indirect is Expr.Call
                {
                    Arguments: [Expr.Variable first, Expr.Variable second, Expr.Binary
                    { Operator: ErlangOperators.Append, Left: Expr.Variable before, Right: Expr.Variable after } append]
                } extended
                && IsApplyBif(extended) && first.Name == x.Name && second.Name == y.Name && before.Name == extra.Name && after.Name == z.Name
                && pair is Expr.Call { Function: AutoImportNames.Apply } apply && owner.ResolvesErlangBif(apply)
                && !IsWildcard(tail) && MatchesVariables(apply.Arguments, head, tail)
                && final is Expr.Apply { Function: Expr.Variable callee, Arguments: [] } invoke && callee.Name == input.Name)
            {
                applyDirect = () =>
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 2);
                    owner.EmitTuplePart(0, 2, 0);
                    RotateArguments();
                    EmitPreparedTail(explicitCall, location);
                };
                applyIndirect = () =>
                {
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    owner.EmitTuplePart(1, 2, 1);
                    var at = location;
                    owner.EmitArithmeticLine(append.SourceLine, ref at);
                    EmitAppend();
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
                    RotateArguments();
                    EmitBranchTail(extended, 1, at);
                };
                applyPair = () =>
                {
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitPreparedTail(apply, location);
                };
                applyFinal = () =>
                {
                    EmitFrameAllocation(1, 0);
                    EmitFunctionValueCallOpcode(invoke);
                    owner.EmitFrameReturn(0);
                };
            }
            else if (direct is Expr.Tuple { Items: [Expr.Variable module, Expr.Variable name, Expr.Call length] }
                && module.Name == a.Name && name.Name == b.Name && IsUnaryEntryTest(length, AutoImportNames.Length, c)
                && indirect is Expr.Tuple
                {
                    Items: [Expr.Variable outer, Expr.Variable inner, Expr.Binary
                    { Operator: ErlangOperators.Plus, Left: Expr.Call left, Right: Expr.Call right } sum]
                }
                && outer.Name == x.Name && inner.Name == y.Name && IsUnaryEntryTest(left, AutoImportNames.Length, z)
                && IsUnaryEntryTest(right, AutoImportNames.Length, extra)
                && pair is Expr.Variable projected && projected.Name == head.Name && final is Expr.Variable retained && retained.Name == input.Name)
            {
                applyDirect = () =>
                {
                    owner.EmitTuplePart(0, 2, 1);
                    var at = location;
                    Measure(
                        1,
                        2,
                        length,
                        ref at
                    );
                    Build(0, 1);
                };
                applyIndirect = () =>
                {
                    owner.EmitTuplePart(1, 2, 2);
                    var at = location;
                    Measure(
                        2,
                        3,
                        left,
                        ref at
                    );
                    Measure(
                        0,
                        3,
                        right,
                        ref at
                    );
                    owner.EmitArithmeticLine(sum.SourceLine, ref at);
                    EmitChainArithmetic(sum.Operator, 3);
                    owner.EmitTypedRegister(
                        2,
                        IntegerTypeBits,
                        0,
                        ListLengthTypeMaximum
                    );
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        ListLengthTypeMaximum
                    );
                    owner.Operand(XRegisterTag, 0);
                    Build(1, 0);
                };
                applyPair = () =>
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        0
                    );
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                };
                applyFinal = () => owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
            else
                return false;

            int consTuple = Label();
            int generalCons = Label();
            int notCons = Label();
            int triple = Label();
            int single = Label();
            int other = Label();
            EmitProjectList(
                0,
                1,
                0,
                notCons
            );
            EmitProjectionTest(IsNonemptyList, 1, consTuple);
            EmitFrameAllocation(2, 1);
            owner.EmitListParts(
                1,
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            var site = location;
            owner.EmitArithmeticLine(join.SourceLine, ref site);
            EmitAppend();
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            EmitProtectedProjectionTail(rebuild, 1, site);
            Mark(consTuple);
            EmitTupleArityGuard(1, 3, generalCons);
            applyIndirect();
            Mark(generalCons);
            applyPair();
            Mark(notCons);
            owner.EmitTupleArityDispatch(other, [(1, single), (3, triple)]);
            Mark(triple);
            applyDirect();
            Mark(single);
            owner.EmitTuplePart(0, 0, 0);
            EmitPreparedTail(unwrap, location);
            Mark(other);
            applyFinal();

            return true;

            void RotateArguments()
            {
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
            }

            void Measure(
                int register,
                int live,
                Expr.Call call,
                ref BeamSourceLocation previous
            )
            {
                owner.EmitCallLine(call, previous);
                previous = CallLocation(call, previous);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
                owner.Operand(XRegisterTag, register);
                owner.Operand(XRegisterTag, register);
            }

            void Build(int tuple, int result)
            {
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTuplePart(tuple, 0, 2);
                owner.EmitTuplePart(tuple, 1, tuple);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, tuple);
                owner.Operand(XRegisterTag, result);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
            }
        }
    }
}
