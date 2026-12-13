using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record OptionBinding(
            Erlang.Pattern.Variable Value,
            Expr.Call Call,
            Term Key,
            Term Default
        );

        private OptionBinding? ReadConstantOption(Expr item, Erlang.Pattern.Variable parameter)
        {
            if (item is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable value, Value: Expr.Call
                    { Arguments: [Expr.Literal key, Expr.Variable arg, var initial] } read
                }
                || arg.Name != parameter.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var seed))
            {
                return null;
            }

            return new(
                value,
                read,
                key.Value,
                seed
            );
        }

        private BeamSourceLocation EmitConstantOption(OptionBinding binding, int? slot, BeamSourceLocation previous)
        {
            if (slot is int saved)
            {
                ReloadOutgoingY(saved, 1);
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }

            owner.EmitConstant(binding.Default, 2);
            owner.EmitConstant(binding.Key, 0);

            return EmitBranchCall(binding.Call, previous);
        }

        private bool TryEmitAliasedOptions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            if (function.Arity == 1)
            {
                return TryEmitValidatedOptions(function) || TryEmitTupleListFallback(function);
            }

            if (function.Clauses is not [
                {
                    Guard: var guard, Patterns: [AliasPattern alias, ..] parameters,
                    Body: Expr.Sequence { Items: [_, .., Expr.Call { Module: null, DynamicRemote: false } tail] } sequence
                }]
                || !TryReadPatternAlias(alias, out var config, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } rest }
                || !IsWildcard(rest) || !IsUnaryBif(guard, AutoImportNames.IsTuple, head)
                || !IndependentVariables(parameters.Skip(1), config, head)
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry)
                || parameters.Count >= FirstReservedXRegister || !DistinctBindings(config, head))
            {
                return false;
            }

            Erlang.Pattern.Variable[] inputs = [config, .. parameters.Skip(1).Cast<Erlang.Pattern.Variable>()];
            var options = new List<OptionBinding>();
            foreach (var item in sequence.Items.SkipLast(1))
            {
                if (ReadConstantOption(item, config) is not { } option)
                {
                    return false;
                }
                options.Add(option);
            }

            Erlang.Pattern.Variable[] bindings = [.. inputs, .. options.Select(o => o.Value)];
            if (!DistinctBindings([head, .. bindings]) || !MatchesVariables(tail.Arguments, bindings))
            {
                return false;
            }

            int size = bindings.Length - 1;
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, inputs.Length);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, inputs.Length);
            EmitBranchFrame(inputs.Length, options.Count - 1);
            var at = location;
            for (int i = 0; i < options.Count; i++)
            {
                at = EmitConstantOption(options[i], i == 0 ? null : size - 1, at);
                if (i + 1 < options.Count)
                {
                    SaveOutgoingX(0, options.Count - 2 - i);
                }
            }

            for (int i = 0; i < size - 1; i++)
            {
                ReloadOutgoingY(i, size - 1 - i);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                size
            );
            ReloadOutgoingY(size - 1, 0);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, bindings.Length, entry), bindings.Length, size);

            return true;
        }

        private bool TryEmitValidatedOptions(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable config] },
                            Value: Expr.Call prepare
                        } binding, var first, var second, Expr.Call check,
                    Expr.Call { Module: null, DynamicRemote: false } start]
                    }
                }]
                || !MatchesVariables(prepare.Arguments, input) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || ReadConstantOption(first, config) is not { } a || ReadConstantOption(second, config) is not { } b
                || !DistinctBindings(
                    input,
                    config,
                    a.Value,
                    b.Value
                )
                || !MatchesVariables(
                    check.Arguments,
                    a.Value,
                    b.Value,
                    config
                ) || !TryResolveOrdinaryCallTarget(check, out _)
                || !MatchesVariables(
                    start.Arguments,
                    config,
                    b.Value,
                    a.Value
                ) || !entries.TryGetValue((start.Function, 3), out int entry))
            {
                return false;
            }

            int failed = Label();
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(0, 3);
            var at = EmitBranchCall(prepare, location);
            owner.EmitCatchTagTest(0, ok.Name, failed);
            SaveRequestField(0, 1, 2);
            at = EmitConstantOption(a, 2, at);
            SaveOutgoingX(0, 1);
            at = EmitConstantOption(b, 2, at);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(check, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(start.Function, 3, entry), 3, 3);
            Mark(failed);
            if (binding.SourceLine != 0)
            {
                owner.EmitLine(new(binding.PreprocessorFile ?? location.File, binding.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitTupleListFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var nil },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.List { Items: [Expr.Variable first], Tail: Expr.Call { Module: null, DynamicRemote: false } loop }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.List
                    {
                        Items: [Expr.Tuple
                        { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable name] }], Tail: null
                    }
                }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !TryReadPatternAlias(alias, out var head, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !DistinctBindings(head, rest)
                || !IndependentVariables(tuple.Items.Where(p => !IsWildcard(p)), head, rest) || !MatchesVariables(loop.Arguments, rest)
                || loop.Function != function.Name || first.Name != head.Name || IsWildcard(value) || name.Name != value.Name)
            {
                return false;
            }

            int end = Label();
            int fallback = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, tuple.Items.Count, fallback);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(loop, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, fallback);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(fallback);
            EmitTaggedRegisterResult(tag, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
