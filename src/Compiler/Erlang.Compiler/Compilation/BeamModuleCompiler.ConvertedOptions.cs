using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConvertedOption(
            Erlang.Pattern.Variable Name,
            Expr.Call Lookup,
            Term Key,
            Term Default,
            Expr.Call Convert,
            int Type
        );

        private ConvertedOption? ReadConvertedOption(Expr expression, string source)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable name, Value: Expr.Call
                    {
                        Arguments: [
                Expr.Call { Arguments: [Expr.Literal key, Expr.Variable input, Expr.Literal fallback] } lookup]
                    } convert
                }
                || input.Name != source || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out _))
            {
                return null;
            }

            int type = convert.Function == AutoImportNames.ListToInteger && owner.ResolvesErlangBif(convert) ? IntegerTypeBits : 0;

            return new(
                name,
                lookup,
                key.Value,
                fallback.Value,
                convert,
                type
            );
        }

        private bool TryEmitConvertedOptions(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable target, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable argument],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable input, var config]
                                } read
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable options, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Fun { SelfName: null } lambda, Expr.Variable values]
                                } map
                            },
                        var a, var b, var c, Expr.Call first, .., Expr.Call
                            {
                                Arguments: [
                            Expr.Binary { Left: Expr.Variable x, Right: Expr.Variable y } sum]
                            } merged,
                        Expr.Call { Arguments: [Expr.Variable final, var last] } finish]
                        } body
                    }]
                || ReadConvertedOption(a, options.Name) is not { } one || ReadConvertedOption(b, options.Name) is not { } two
                || ReadConvertedOption(c, options.Name) is not { } three
                || !DistinctBindings(
                    target,
                    argument,
                    rows,
                    options,
                    one.Name,
                    two.Name,
                    three.Name
                )
                || !IndependentVariables(
                    [unused],
                    target,
                    argument,
                    rows,
                    options,
                    one.Name,
                    two.Name,
                    three.Name
                )
                || argument.Name != input.Name || values.Name != rows.Name || !MatchesVariables(first.Arguments, one.Name)
                || !HasNoLiveCaptures(lambda, [target, unused, argument, rows]) || !IsRegisterArithmeticOperator(sum.Operator)
                || x.Name != two.Name.Name || y.Name != three.Name.Name || final.Name != target.Name
                || !AttributeLiteral.TryNormalizeConstant(config, out var setting) || !AttributeLiteral.TryNormalizeConstant(last, out var suffix)
                || new[] { read, map, first, merged, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            var effects = new List<Func<BeamSourceLocation, BeamSourceLocation>>();
            foreach (var expression in body.Items.Skip(6).SkipLast(2))
            {
                if (expression is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }
                if (MatchesVariables(call.Arguments, two.Name))
                {
                    effects.Add(at =>
                    {
                        ReloadOutgoingY(1, 0);

                        return EmitBranchCall(call, at);
                    });
                }
                else if (call.Arguments is [Expr.Variable dest, var message] && dest.Name == target.Name)
                {
                    if (AttributeLiteral.TryNormalizeConstant(message, out var literal))
                    {
                        effects.Add(at =>
                        {
                            owner.EmitConstant(literal, 1);
                            ReloadOutgoingY(2, 0);

                            return EmitBranchCall(call, at);
                        });
                    }
                    else if (message is Expr.Call
                    {
                        Arguments: [Expr.Literal format,
                        Expr.List { Tail: null, Items: [Expr.Variable result] }]
                    } prepare
                        && result.Name == two.Name.Name && TryResolveOrdinaryCallTarget(prepare, out _))
                    {
                        effects.Add(at =>
                        {
                            EmitOwnedRecordHeap(ConsHeapWords, 0);
                            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
                            owner.EmitConstant(format.Value, 0);
                            at = EmitBranchCall(prepare, at);
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                1
                            );
                            ReloadOutgoingY(2, 0);

                            return EmitBranchCall(call, at);
                        });
                    }
                    else
                    {
                        return false;
                    }
                }
                else
                {
                    return false;
                }
            }

            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(setting, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read, location);
            EmitClosedArgumentPair(lambda);
            at = EmitBranchCall(map, at);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            at = Convert(one, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            at = Convert(two, at);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            at = Convert(three, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(first, at);
            foreach (var effect in effects)
            {
                at = effect(at);
            }
            at = EmitRegisterArithmetic(
                new(
                    [new(
                        sum,
                        new(1, Type: two.Type, RegisterTag: YRegisterTag),
                        new(0, Type: three.Type, RegisterTag: YRegisterTag),
                        0,
                        0
                    )],
                    [],
                    new HashSet<int>()
                ),
                at
            );
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(merged, at);
            owner.EmitConstant(suffix, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(finish, 1, at);

            return true;

            BeamSourceLocation Convert(ConvertedOption option, BeamSourceLocation previous)
            {
                owner.EmitConstant(option.Default, 2);
                owner.EmitConstant(option.Key, 0);

                return EmitBranchCall(option.Convert, EmitBranchCall(option.Lookup, previous));
            }
        }
    }
}
