using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record IntegerArgumentDomain(int Bits, long Minimum, long Maximum);

        private IntegerArgumentDomain? ReadIntegerArgumentDomain(FunctionDefinition function, int index, bool allowAtom)
        {
            int bits = IntegerTypeBits;
            long lower = long.MaxValue;
            long upper = long.MinValue;
            if (owner.IsDeclaredNative((function.Name, function.Arity)) || !HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
            {
                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[index], out var constant))
                {
                    return false;
                }

                if (allowAtom && constant is Atom)
                {
                    bits |= AtomTypeBits;

                    return true;
                }
                if (constant is not Integer number || number.Value < long.MinValue || number.Value > long.MaxValue)
                {
                    return false;
                }

                lower = Math.Min(lower, (long)number.Value);
                upper = Math.Max(upper, (long)number.Value);

                return true;
            }
            ) || lower > upper)
            {
                return null;
            }

            return new(bits, lower, upper);
        }

        private sealed record PairLimit(Atom? Unlimited, Expr.Call Continue, string? Target);

        private sealed record CheckedPairBounds(
            Expr.Call Decode,
            PairLimit[] Limits,
            AppendedFailure Failure,
            Expr.Binary Append,
            Expr.Binary End,
            Term Separator,
            Atom Kind,
            Expr.Call Skip,
            string? Target,
            IntegerArgumentDomain Minimum,
            IntegerArgumentDomain Maximum
        );

        private CheckedPairBounds? ReadCheckedPairBounds(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable text, Erlang.Pattern.Variable tail, Erlang.Pattern.Variable min, Erlang.Pattern.Variable max
                    ],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Function: AutoImportNames.ListToInteger } decode,
                        Clauses: [_, .., { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: var reject }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace
                            ]
                                }],
                                Body: Expr.Call skip
                            }]
                    } parsed
                }
            ] || !DistinctBindings(
                first,
                second,
                key,
                text,
                tail,
                min,
                max
            )
                || !IsWildcard(fallback) && !DistinctBindings(
                    first,
                    second,
                    key,
                    text,
                    tail,
                    min,
                    max,
                    fallback
                )
                || !IsDirectStateBif(decode, AutoImportNames.ListToInteger, text.Name)
                || !IsEffectWildcard(reason) || !IsEffectWildcard(trace) || !MatchesVariables(
                    skip.Arguments,
                    first,
                    second,
                    tail
                )
                || !TryResolveOrdinaryCallTarget(skip, out var skipModule)
                || ReadAppendedFailure(reject) is not { } failure
                || failure.Append.Right is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable argument, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Variable suffix
                    } end
                } append || key.Name != argument.Name || text.Name != suffix.Name
                || !AttributeLiteral.TryNormalizeConstant(separator, out var literal))
            {
                return null;
            }

            var limits = new List<PairLimit>();
            foreach (var branch in parsed.Clauses.SkipLast(1))
            {
                if (branch is not
                    {
                        Patterns: [Erlang.Pattern.Variable integer],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable actual, Right: Expr.Variable lower
                            }, Right: var condition
                        },
                        Body: Expr.List
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable name, Expr.Variable payload] }], Tail: Expr.Call next
                        }
                    } || !DistinctBindings(
                        first,
                        second,
                        key,
                        text,
                        tail,
                        min,
                        max,
                        integer
                    )
                    || actual.Name != integer.Name || lower.Name != min.Name || name.Name != key.Name || payload.Name != text.Name
                    || !MatchesVariables(
                        next.Arguments,
                        first,
                        second,
                        tail
                    ) || !TryResolveOrdinaryCallTarget(next, out var target))
                {
                    return null;
                }

                if (condition is Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable current, Right: Expr.Variable upper
                    } && current.Name == integer.Name && upper.Name == max.Name)
                {
                    limits.Add(new(null, next, target));
                }
                else if (condition is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable input, Right: Expr.Literal { Value: Atom unlimited }
                } && input.Name == max.Name)
                {
                    limits.Add(new(unlimited, next, target));
                }
                else
                {
                    return null;
                }
            }

            return ReadIntegerArgumentDomain(function, 5, false) is { } lowerBound
                && ReadIntegerArgumentDomain(function, 6, true) is { } upperBound
                ? new(
                    decode,
                    limits.ToArray(),
                    failure,
                    append,
                    end,
                    literal,
                    kind,
                    skip,
                    skipModule,
                    lowerBound,
                    upperBound
                )
                : null;
        }

        private void EmitCaughtClass(int slot, Atom kind, int fail)
        {
            owner.Op(TryCase, YRegisterTag, slot);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
        }

        private void EmitPropagatedCatch(int label)
        {
            Mark(label);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitCheckedPairBounds(FunctionDefinition function)
        {
            if (ReadCheckedPairBounds(function) is not { } flow)
            {
                return false;
            }

            int[] next = flow.Limits.Select(_ => Label()).ToArray();
            int handler = Label();
            int propagate = Label();
            EmitBranchFrame(7, 0, 1);
            owner.Op(TryEnter, YRegisterTag, 7);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(flow.Decode with { Module = ErlangModuleNames.Module }, location);
            owner.Op(TryEnd, YRegisterTag, 7);
            for (int index = 0; index < flow.Limits.Length; index++)
            {
                var row = flow.Limits[index];
                int fail = next[index];
                owner.Op(IsGreaterOrEqual, LabelTag, fail);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.EmitTypedRegister(
                    1,
                    flow.Minimum.Bits,
                    flow.Minimum.Minimum,
                    flow.Minimum.Maximum,
                    YRegisterTag
                );
                owner.Op(row.Unlimited is null ? IsGreaterOrEqual : ExactEqualTest, LabelTag, fail);
                owner.EmitTypedRegister(
                    0,
                    flow.Maximum.Bits,
                    flow.Maximum.Minimum,
                    flow.Maximum.Maximum,
                    YRegisterTag
                );
                if (row.Unlimited is { } unlimited)
                {
                    owner.LiteralOperand(unlimited);
                }
                else
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits, lower: flow.Minimum.Minimum);
                }

                LoadNext();
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    YRegisterTag,
                    7
                );
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    YRegisterTag,
                    6
                );
                EmitRangeTrim(6, 2);
                EmitBranchCall(row.Continue with { Module = row.Target }, at);
                EmitDelayedPairCons();
                Mark(fail);
            }

            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                4,
                YRegisterTag,
                7
            );
            EmitRangeTrim(7, 1);
            owner.EmitConstant(flow.Separator, 0);
            owner.EmitArithmeticLine(flow.End.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(flow.Append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitAppendedFailure(flow.Failure, at);
            Mark(handler);
            EmitCaughtClass(7, flow.Kind, propagate);
            LoadNext();
            EmitPreparedFrameTail(new EntryCall(
                flow.Skip,
                flow.Target,
                [],
                []
            ), at, 8);
            EmitPropagatedCatch(propagate);

            return true;

            void LoadNext()
            {
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(5, 1);
                ReloadOutgoingY(6, 0);
            }
        }
    }
}
