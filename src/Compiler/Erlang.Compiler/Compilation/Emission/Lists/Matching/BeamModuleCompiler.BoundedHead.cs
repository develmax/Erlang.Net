using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundedHeadScan(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity != 4 || owner.IsDeclaredNative((function.Name, 4))
                || function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable accumulator, Erlang.Pattern.Variable count, Erlang.Pattern.Variable mode],
                    Guard: Expr.GuardAlternatives
                    {
                        Items:
                            [
                                Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr nil, Right: Expr.Variable list },
                                Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Literal { Value: Integer stop }, Right: Expr.Variable index },
                                ..
                            ]
                    } alternatives,
                    Body: Expr.Call finish
                },
                {
                    Patterns:
                        [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable next },
                            Erlang.Pattern.Variable output, Erlang.Pattern.Variable remaining, AliasPattern alias
                        ],
                    Guard: var skipGuard, Body: Expr.Call skip
                },
                {
                    Guard: null, Patterns:
                        [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable saved, Erlang.Pattern.Variable limit, Erlang.Pattern.Variable unused
                        ],
                    Body: Expr.Call
                    {
                        Arguments:
                            [
                                Expr.Variable advance,
                                Expr.List { Items: [Expr.Variable kept], Tail: Expr.Variable previous },
                                Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer step } } decrement,
                                Expr.Literal changed
                            ]
                    } collect
                }
                ]
                || !DistinctBindings(source, accumulator, count) || !IndependentVariables(
                    [mode],
                    source,
                    accumulator,
                    count
                )
                || !TryFoldSourceConstant(nil, out var empty) || empty is not Nil || list.Name != source.Name || index.Name != count.Name
                || !MatchesVariables(finish.Arguments, accumulator) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryReadPatternAlias(alias, out var flag, out var literal) || literal is not Erlang.Pattern.Literal { Value: Atom marker }
                || !DistinctBindings(
                    ignored,
                    next,
                    output,
                    remaining,
                    flag
                ) || !MatchesVariables(
                    skip.Arguments,
                    next,
                    output,
                    remaining,
                    flag
                )
                || ReadNumericGuardChoices(skipGuard, ignored) is not { } skipped
                || !DistinctBindings(
                    head,
                    tail,
                    saved,
                    limit
                ) || !IndependentVariables(
                    [unused],
                    head,
                    tail,
                    saved,
                    limit
                )
                || advance.Name != tail.Name || kept.Name != head.Name || previous.Name != saved.Name || current.Name != limit.Name
                || !Local(skip) || !Local(collect))
                return false;

            var delimiters = new List<Term>();
            foreach (var test in alternatives.Items.Skip(2))
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual,
                        Left: Expr.Literal value,
                        Right: Expr.Call probe
                    }
                    || !IsUnaryEntryTest(probe, AutoImportNames.Hd, source))
                    return false;

                delimiters.Add(value.Value);
            }

            bool seeded = false;
            if (delimiters.Count < 2 || !HasOnlyLocalCalls(
                function,
                4,
                (_, site) =>
                {
                    if (ReferenceEquals(site, skip) || ReferenceEquals(site, collect))
                        return true;

                    if (site.Arguments[2] is not Expr.Literal { Value: Integer })
                        return false;

                    seeded = true;

                    return true;
                }
            ) || !seeded)
                return false;

            int done = Label();
            int more = Label();
            int discard = Label();
            int accept = Label();
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(empty);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(stop);
            owner.Op(BifOne, LabelTag, more);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
            owner.EmitTypedRegister(0, AnyTypeBits & ~(ProperListTypeBits & ~ConsTypeBits));
            owner.Operand(XRegisterTag, 4);
            EmitNumericGuardChoices(
                4,
                0,
                delimiters.ToArray(),
                done,
                more
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitPreparedTail(finish, location);
            Mark(more);
            EmitProjectList(
                0,
                4,
                0,
                failure
            );
            owner.EmitAtomTest(3, marker.Name, accept);
            EmitNumericGuardChoices(
                4,
                0,
                skipped,
                discard,
                accept
            );
            owner.EmitConstant(marker, 3);
            EmitPreparedTail(skip, location);
            Mark(accept);
            var at = location;
            owner.EmitArithmeticLine(decrement.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 5);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, decrement.Operator, 2));
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(2, 5);
            EmitFormatCons(
                XRegisterTag,
                4,
                XRegisterTag,
                1,
                1
            );
            owner.EmitConstant(changed.Value, 3);
            EmitPreparedTail(collect, at);

            return true;

            bool Local(Expr.Call call) => call is { Module: null, DynamicRemote: false, Arguments.Count: 4 }
                && call.Function == function.Name;
        }
    }
}
