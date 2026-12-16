using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SeparatedCounts(
            Term First,
            Term Second,
            Expr.Binary Advance,
            Integer Reset,
            Expr.Binary Extend,
            int Entry
        );

        private SeparatedCounts? ReadSeparatedCounts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 4 || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: var first }, Erlang.Pattern.Literal { Value: var second }],
                        Tail: Erlang.Pattern.Variable after
                    }, Erlang.Pattern.Variable groups, Erlang.Pattern.Variable row, Erlang.Pattern.Variable longest
                        ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [
                                Expr.Variable next,
                                Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable count, Right: Expr.Literal { Value: Integer step } } advance,
                                Expr.Literal { Value: Integer reset },
                                Expr.Call high
                            ]
                    } separator
                },
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable total, Erlang.Pattern.Variable width, Erlang.Pattern.Variable maximum
                        ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [
                                Expr.Variable rest, Expr.Variable kept,
                                Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable prior, Right: Expr.Literal { Value: Integer delta } } extend,
                                Expr.Variable bound
                            ]
                    } ordinary
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable finalCount, Erlang.Pattern.Variable last, Erlang.Pattern.Variable peak],
                    Body: Expr.Tuple { Items: [Expr.Call finalMax, Expr.Variable result] }
                }
                ]
                || !DistinctBindings(
                    after,
                    groups,
                    row,
                    longest
                ) || !DistinctBindings(
                    tail,
                    total,
                    width,
                    maximum
                )
                || !DistinctBindings(finalCount, last, peak) || !IsEffectWildcard(ignored)
                || !IsEmptyListPattern(empty) && !IsEffectWildcard(empty)
                || first is not (Integer or Atom) || second is not (Integer or Atom)
                || separator.Function != function.Name || ordinary.Function != function.Name
                || after.Name != next.Name || groups.Name != count.Name || !Maximum(high, row, longest)
                || tail.Name != rest.Name || total.Name != kept.Name || width.Name != prior.Name || maximum.Name != bound.Name
                || !Maximum(finalMax, last, peak) || finalCount.Name != result.Name
                || step.Value.Sign <= 0 || delta.Value.Sign <= 0 || reset.Value.Sign < 0
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return null;
            }

            // All non-recursive edges must provide a proper list and integral
            // seeds. Both clauses consume proper tails and preserve the bounds.
            bool seeded = false;
            if (!HasOnlyLocalCalls(function, function.Arity, Seed) || !seeded)
            {
                return null;
            }

            return new SeparatedCounts(
                first,
                second,
                advance,
                reset,
                extend,
                entry
            );

            bool Maximum(Expr.Call call, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y) =>
                call is { Function: AutoImportNames.Max, DynamicRemote: false }
                && MatchesVariables(call.Arguments, x, y) && owner.ResolvesErlangBif(call);

            bool Seed(FunctionDefinition caller, Expr.Call call)
            {
                if (caller.Name == function.Name && caller.Arity == function.Arity)
                {
                    return ReferenceEquals(call, ordinary) || ReferenceEquals(call, separator);
                }

                if (caller.Clauses is not
                    [{ Guard: null, Patterns: [Erlang.Pattern.Variable argument], Body: Expr.Call invoke }]
                    || !ReferenceEquals(call, invoke) || argument.Name == VariableScopeNames.Wildcard
                    || owner.IsDeclaredNative((caller.Name, caller.Arity))
                    || call.Arguments is not
                    [
                        Expr.Variable input,
                        Expr.Literal { Value: Integer n }, Expr.Literal { Value: Integer w }, Expr.Literal { Value: Integer m }
                    ]
                    || input.Name != argument.Name || n.Value.Sign <= 0 || w.Value.Sign < 0 || m.Value.Sign < 0)
                {
                    return false;
                }

                seeded = true;

                return HasOnlyLocalCalls(caller, 1, FromList);
            }

            bool FromList(FunctionDefinition source, Expr.Call site)
            {
                if (source.IsInlineFailure || owner.IsDeclaredNative((source.Name, source.Arity))
                    || source.Clauses is not [{ Body: Expr.Sequence sequence } clause]
                    || !HasUnshadowedInvocation(clause, site) || site.Arguments is not [Expr.Variable list])
                {
                    return false;
                }

                bool proper = false;
                foreach (var statement in sequence.Items)
                {
                    if (ReferenceEquals(statement, site) || statement is Expr.Match direct && ReferenceEquals(direct.Value, site))
                    {
                        return proper;
                    }

                    if (statement is Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var origin }
                        && variable.Name == list.Name)
                    {
                        proper |= origin is Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Flatten, DynamicRemote: false, Arguments.Count: 1
                        } || AttributeLiteral.TryNormalizeConstant(origin, out _) && ProvesProperListReturn(origin, []);
                    }
                }

                return false;
            }
        }

        private bool TryEmitSeparatedCounts(FunctionDefinition function)
        {
            if (ReadSeparatedCounts(function) is not { } plan)
            {
                return false;
            }

            int ordinary = Label();
            int done = Label();
            int head = function.Arity;
            int tail = head + 1;
            owner.EmitNonemptyList(0, done);
            Take(plan.First, 0);
            owner.EmitNonemptyList(0, ordinary);
            Take(plan.Second, tail);
            var at = location;
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitNaturalUpdate(
                plan.Advance,
                1,
                1,
                tail + 1
            );
            Maximum(3);
            owner.EmitConstant(plan.Reset, 2);
            owner.MoveToX0(XRegisterTag, tail);
            EmitTailLocal(plan.Entry, function.Arity, null);
            Mark(ordinary);
            at = location;
            owner.EmitArithmeticLine(plan.Extend.SourceLine, ref at);
            EmitNaturalUpdate(
                plan.Extend,
                2,
                0,
                function.Arity
            );
            EmitTailLocal(plan.Entry, function.Arity, null);
            Mark(done);
            EmitOwnedRecordHeap(3, function.Arity);
            Maximum(0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void Take(Term expected, int target)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    target
                );
                owner.Op(ExactEqualTest, LabelTag, ordinary);
                owner.Operand(XRegisterTag, head);
                owner.EmitPatternOperand(expected);
            }

            void Maximum(int result)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Max, 2));
                owner.EmitTypedRegister(2, IntegerTypeBits, lower: 0);
                owner.EmitTypedRegister(3, IntegerTypeBits, lower: 0);
                owner.Operand(XRegisterTag, result);
            }
        }

        private void EmitNaturalUpdate(
            Expr.Binary expression,
            int register,
            int lower,
            int live
        )
        {
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, expression.Operator, 2));
            owner.EmitTypedRegister(register, IntegerTypeBits, lower);
            owner.LiteralOperand(((Expr.Literal)expression.Right).Value);
            owner.Operand(XRegisterTag, register);
        }

        private bool TryEmitScaledCounts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable callback, Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable retained, Value: Expr.Call start },
                            Expr.Match { Pattern: Erlang.Pattern.Variable raw, Value: var prepared },
                            Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: var projected },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable total, Erlang.Pattern.Variable count] },
                            Value: Expr.Call { Module: null, DynamicRemote: false } query
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus,
                                    Left: Expr.Binary
                                    {
                                        Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable baseValue,
                                        Right: Expr.Literal { Value: Integer divisor }
                                    } reduce,
                                    Right: Expr.Literal { Value: Integer increment }
                                } add, Right: Expr.Literal { Value: FloatTerm scale }
                            } x
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply, Left: Expr.Variable other,
                                Right: Expr.Literal { Value: FloatTerm factor }
                            } y
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: var formatLeft },
                            Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: var formatRight },
                            var output]
                    }
                }]
                || !DistinctBindings(
                    context,
                    callback,
                    argument,
                    retained,
                    raw,
                    source,
                    total,
                    count,
                    first,
                    second,
                    left,
                    right
                )
                || !MatchesVariables(
                    start.Arguments,
                    context,
                    callback,
                    argument
                )
                || !TryResolveOrdinaryCallTarget(start, out var module)
                || ReadSingletonPack(prepared) is not { } before
                || ReadUnaryInvocation(before.Item, callback, argument) is not { } invoke
                || ReadProjectionChain(projected, raw.Name) is not { } project
                || !MatchesVariables(query.Arguments, source)
                || !HasOrdinaryClosedTryTarget(query) || localFunctions[(query.Function, 1)].Clauses is not
                    [{ Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 4 } fold }]
                || !localFunctions.TryGetValue((fold.Function, 4), out var worker) || ReadSeparatedCounts(worker) is null
                || total.Name != baseValue.Name || count.Name != other.Name || divisor.Value.Sign <= 0 || increment.Value.Sign <= 0
                || reduce.SourceLine != add.SourceLine || add.SourceLine != x.SourceLine
                || ReadSingletonPack(formatLeft) is not { Item: Expr.Variable lhs } leftPack || lhs.Name != first.Name
                || ReadSingletonPack(formatRight) is not { Item: Expr.Variable rhs } rightPack || rhs.Name != second.Name
                || ReadRetainedCons(
                    output,
                    (source, YRegisterTag, 2),
                    (retained, YRegisterTag, 1),
                    (left, YRegisterTag, 0),
                    (right, XRegisterTag, 0)
                ) is not { } result)
            {
                return false;
            }

            EmitGeneralFrame(3, 2, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var at = EmitBranchCall(start with { Module = module }, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(2, 3);
            EmitUnaryInvocation(invoke, false, ref at);
            EmitSingletonPack(before, ref at);
            at = EmitProjectionChain(project, at);
            SaveOutgoingX(0, 2);
            at = EmitBranchCall(query, at);
            // A successful scan returns {nonnegative_integer(), positive_integer()}.
            // Keep the original tuple live through the collecting arithmetic.
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitArithmeticLine(reduce.SourceLine, ref at);
            EmitNaturalUpdate(
                reduce,
                1,
                0,
                2
            );
            EmitNaturalUpdate(
                add,
                1,
                0,
                2
            );
            Multiply(1, scale, 0);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitArithmeticLine(y.SourceLine, ref at);
            Multiply(0, factor, 1);
            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(0, ConsHeapWords, 2);
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(0);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(1);
            owner.Operand(YRegisterTag, 0);
            EmitSingletonPack(leftPack, ref at, reserved: true);
            EmitSingletonPack(rightPack, ref at, exchange: 0);
            EmitOwnedRecordHeap(result.Heads.Length * ConsHeapWords, 1);
            EmitRetainedCons(result);
            owner.EmitFrameReturn(3);

            return true;

            void Multiply(int sourceRegister, FloatTerm multiplier, int target)
            {
                owner.instructions.WriteByte(FloatConvert);
                owner.EmitTypedRegister(sourceRegister, IntegerTypeBits, lower: 1);
                EmitFloatRegister(target);
                owner.instructions.WriteByte(FloatMove);
                owner.LiteralOperand(multiplier);
                EmitFloatRegister(target + 1);
                owner.Op(FloatMultiply, LabelTag, 0);
                EmitFloatRegister(target);
                EmitFloatRegister(target + 1);
                EmitFloatRegister(target);
            }
        }
    }
}
