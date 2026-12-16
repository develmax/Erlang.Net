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

        private sealed record SingletonColumn(
            int Arity,
            int Index,
            Atom? Tag,
            bool CheckItem
        );

        // For a pair rebuilt from its literal key, propagate that key
        // through the alias. For a wider tuple the original argument
        // must survive the nonempty, singleton and element tests.
        private SingletonColumn? ReadSingletonColumn(Clause clause, bool wrap)
        {
            if (clause.Patterns is not [var pattern, _])
            {
                return null;
            }

            Erlang.Pattern.Tuple tuple;
            Expr value;
            int index;
            Atom? tag = null;
            if (pattern is Erlang.Pattern.Tuple { Items: [AliasPattern key, _] } pair
                && TryReadPatternAlias(key, out var variable, out var literal)
                && literal is Erlang.Pattern.Literal { Value: Atom atom }
                && clause.Body is Expr.Tuple { Items: [Expr.Variable result, var item] }
                && variable.Name == result.Name && !IsWildcard(variable))
            {
                index = 1;
                tuple = pair;
                tag = atom;
                value = item;
            }
            else if (pattern is AliasPattern root && TryReadPatternAlias(root, out var input, out var shape)
                && shape is Erlang.Pattern.Tuple fields && !IsWildcard(input)
                && clause.Body is Expr.Call
                {
                    Function: AutoImportNames.Setelement,
                    Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable previous, var replacement]
                } call
                && owner.ResolvesErlangBif(call) && previous.Name == input.Name
                && position.Value > 0 && position.Value <= fields.Items.Count)
            {
                index = (int)position.Value - 1;
                tuple = fields;
                value = replacement;
                for (int i = 0; i < fields.Items.Count; i++)
                {
                    if (i != index && !IsEffectWildcard(fields.Items[i]))
                    {
                        return null;
                    }
                }
            }
            else
            {
                return null;
            }

            if (!HasIndependentInputs(clause, out _))
            {
                return null;
            }

            var field = tuple.Items[index];
            if (wrap)
            {
                if (value is not Expr.List { Items: [var only], Tail: null })
                {
                    return null;
                }
                value = only;
            }
            else
            {
                if (field is not Erlang.Pattern.List { Items: [var only], Tail: null })
                {
                    return null;
                }
                field = only;
            }

            if (field is not Erlang.Pattern.Variable element || IsWildcard(element)
                || value is not Expr.Variable read || read.Name != element.Name
                || (wrap || clause.Guard is not null) && (clause.Guard is not { } guard
                    || !IsUnaryEntryTest(guard, AutoImportNames.IsInteger, element)))
            {
                return null;
            }

            return new(
                tuple.Items.Count,
                index,
                tag,
                clause.Guard is not null
            );
        }

        private bool TryEmitSingletonAlternatives(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity != 2 || function.Clauses.Count is not (3 or 4)
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable original, var ignored], Body: Expr.Variable same }
                || original.Name != same.Name || !DistinctBindings(original)
                || !(IsEffectWildcard(ignored) || ignored is Erlang.Pattern.Variable other && other.Name != original.Name)
                || !IsEmptyListPattern(function.Clauses[0].Patterns[1])
                || function.Clauses[1].Patterns[1] is not Erlang.Pattern.Literal { Value: Atom mode }
                || ReadSingletonColumn(function.Clauses[0], true) is not { } column
                || ReadSingletonColumn(function.Clauses[1], false) is not { } singleton
                || (singleton with { CheckItem = true }) != column || column.Tag is null && !singleton.CheckItem)
            {
                return false;
            }

            if (function.Clauses.Count == 4)
            {
                if (function.Clauses[2] is not { Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable option], Body: Expr.Call map }
                    || !TryReadPatternAlias(alias, out var input, out var list)
                    || list is not Erlang.Pattern.List { Items: [var head], Tail: { } rest }
                    || !IsEffectWildcard(head) || !IsEffectWildcard(rest) || !DistinctBindings(input, option)
                    || !MatchesVariables(map.Arguments, input, option) || !HasOrdinaryClosedTryTarget(map))
                {
                    return false;
                }

                int tuple = Label();
                owner.EmitNonemptyList(0, tuple);
                EmitTerminalCallTail(
                    map,
                    null,
                    false,
                    0
                );
                Mark(tuple);
            }

            int unwrap = Label();
            int finish = Label();
            if (column.Tag is { } tag)
            {
                EmitDetailRecordTest(
                    0,
                    column.Arity,
                    tag,
                    finish
                );
            }
            else
            {
                EmitTupleArityGuard(0, column.Arity, finish);
            }

            owner.EmitTuplePart(0, column.Index, 2);
            owner.EmitNilTest(XRegisterTag, 1, unwrap);
            owner.Op(IsInteger, LabelTag, unwrap);
            owner.Operand(XRegisterTag, 2);
            int words = column.Arity + 1;
            EmitOwnedRecordHeap(words + ConsHeapWords, 3);
            int destination = column.Tag is null ? 1 : 0;
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, destination);
            EmitResult(destination, ConsTypeBits);

            Mark(unwrap);
            owner.EmitNonemptyList(2, finish);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, finish);
            EmitColumnComparison(1, mode, finish);
            if (singleton.CheckItem)
            {
                owner.Op(IsInteger, LabelTag, finish);
                owner.Operand(XRegisterTag, 3);
            }
            EmitOwnedRecordHeap(words, 4);
            EmitResult(3, IntegerTypeBits);
            Mark(finish);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitResult(int register, int type)
            {
                if (column.Tag is { } key)
                {
                    EmitTaggedValue(key, register, 0);
                }
                else
                {
                    // A successful integer test makes the new cons
                    // disjoint from the old field in the wrapping arm.
                    string hint = type == ConsTypeBits ? RecordCopyHint : ReuseRecordUpdateHint;
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(hint));
                    owner.Operand(BeamWire.UnsignedTag, column.Arity);
                    owner.EmitTypedRegister(0, TupleTypeBits);
                    owner.Operand(XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, column.Index + 1);
                    owner.EmitTypedRegister(register, type);
                }
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitAliasedOptions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            if (TryEmitSingletonAlternatives(function))
            {
                return true;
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
