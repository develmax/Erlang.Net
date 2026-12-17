using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private byte[]? ReturnExactMatchPredicates(ReadOnlyMemory<byte> code, int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || !atoms.TryGetValue(ErlangBooleanAtoms.True, out int trueAtom)
            || !atoms.TryGetValue(ErlangBooleanAtoms.False, out int falseAtom))
        {
            return null;
        }

        var operands = new Dictionary<int, (int End, int Label)>();
        IReadOnlyList<BeamInstruction> body;
        try
        {
            var header = new BeamCodeHeader(
                BeamWire.FormatVersion,
                highestOpcode,
                labelCount,
                exports.Count + locals.Count,
                code
            );
            body = BeamInstructionReader.Read(
                header,
                atoms.Count + 1,
                literalBytes.Count,
                recordLabelOperand: (start, end, label) => operands.Add(start, (end, label))
            );
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return null;
        }

        if (body.Any(instruction => instruction.Definition.Opcode is DebugLine or ExecutableLine))
        {
            return null;
        }

        var falseReturns = new Dictionary<int, int>();
        for (int index = 0; index + 2 < body.Count; index++)
        {
            if (body[index] is { Definition.Opcode: Label, Operands: [var label] }
                && ReturnsAtom(index + 1, falseAtom))
            {
                falseReturns.Add((int)label.Value, index);
            }
        }

        var joined = operands.Values.GroupBy(edge => edge.Label)
            .Where(group => group.Skip(1).Any()).Select(group => group.Key).ToHashSet();
        var labels = body.Select((op, position) => (op, position))
            .Where(item => item.op.Definition.Opcode == Label)
            .ToDictionary(item => (int)item.op.Operands[0].Value, item => item.position);

        var folds = new Dictionary<int, (int Operand, int Failure)>();
        for (int index = 0; index + 3 < body.Count; index++)
        {
            BeamInstruction test = body[index];
            if (Predicate(test.Definition.Opcode) != null
                && operands.TryGetValue(test.Offset + 1, out var reference)
                && ReturnsAtom(index + 1, trueAtom)
                && (test.Definition.Opcode is ExactEqualTest or IsNil
                    ? falseReturns.ContainsKey(reference.Label)
                    : LocalPredicate(index, reference.Label)))
            {
                folds.Add(index, (reference.End, reference.Label));
            }
        }

        if (folds.Count == 0)
        {
            return null;
        }

        var references = operands.Values.GroupBy(operand => operand.Label)
            .ToDictionary(group => group.Key, group => group.Count());
        foreach (var (_, failure) in folds.Values)
        {
            references[failure]--;
        }

        // A previous return excludes fallthrough from the preceding block.
        var replacedTargets = folds.Values.Select(fold => fold.Failure).ToHashSet();
        var entries = exports.Concat(locals).Select(entry => MapEmittedLabel(entry.Entry))
            .Concat(closures.Select(closure => MapClosureEntryLabel(closure.Entry))).ToHashSet();
        var dead = falseReturns.Where(pair => replacedTargets.Contains(pair.Key) && references[pair.Key] == 0
            && !entries.Contains(pair.Key)
            && pair.Value > 0
            && body[pair.Value - 1].Definition.Opcode == Return).Select(pair => pair.Value).ToHashSet();
        using var output = new MemoryStream(code.Length);
        int copied = 0;
        for (int index = 0; index + 3 < body.Count; index++)
        {
            if (dead.Contains(index))
            {
                output.Write(code.Span[copied..body[index].Offset]);
                copied = body[index + 3].Offset;
                index += 2;
            }
            else if (folds.TryGetValue(index, out var fold))
            {
                BeamInstruction test = body[index];
                // beam_ssa_opt:redundant_br_safe_bool. Only total Boolean
                // BIFs can replace both exits without a failure continuation.
                int arity = test.Definition.Opcode == IsNil ? 2 : test.Operands.Count - 1;
                int imported = Import(ErlangModuleNames.Module, Predicate(test.Definition.Opcode)!, arity);
                bool reuse = arity == 1 && index > 0 && body[index - 1] is
                {
                    Definition.Opcode: GetTupleElement,
                    Operands: [{ Kind: BeamOperandParameters.X or BeamOperandParameters.Y, TypeIndex: null }, _, { Kind: BeamOperandParameters.X, TypeIndex: null } field]
                }
                    && field == test.Operands[1] && !IsBareX0(field);
                if (reuse)
                {
                    // Both successors return constants. No value in X0 survives
                    // the projection and no edge enters between it and the test.
                    var projection = body[index - 1];
                    var cursor = new BeamCursor(code[(projection.Offset + 1)..]);
                    _ = BeamCompactReader.Read(cursor);
                    _ = BeamCompactReader.Read(cursor);
                    output.Write(code.Span[copied..(projection.Offset + 1 + cursor.Position)]);
                    BeamCompactWriter.Write(output, XRegisterTag, 0);
                }
                else
                {
                    output.Write(code.Span[copied..test.Offset]);
                }

                output.WriteByte(arity == 1 ? BifOne : BifTwo);
                BeamCompactWriter.Write(output, LabelTag, 0);
                BeamCompactWriter.Write(output, BeamWire.UnsignedTag, imported);
                if (reuse)
                {
                    BeamCompactWriter.Write(output, XRegisterTag, 0);
                }
                else
                {
                    int start = fold.Operand;
                    if (index > 0 && body[index - 1] is
                        {
                            Definition.Opcode: IsGreaterOrEqual,
                            Operands: [_, { Kind: BeamOperandParameters.X, TypeIndex: null } input, { Kind: BeamOperandParameters.Integer } lower]
                        }
                        && test is { Definition.Opcode: IsGreaterOrEqual, Operands: [_, { Kind: BeamOperandParameters.Integer }, var upperInput] }
                        && upperInput == input && lower.Value >= long.MinValue && lower.Value <= long.MaxValue)
                    {
                        // A lower term-order bound does not prove an integer.
                        start = AnnotateRegisterInput(
                            code,
                            output,
                            start,
                            test,
                            2,
                            AnyTypeBits,
                            (long)lower.Value
                        );
                    }

                    else if (index > 0 && body[index - 1] is { Definition.Opcode: IsInteger, Operands: [_, var number] }
                        && test is { Definition.Opcode: IsGreaterOrEqual or IsLess, Operands: [_, var left, var right] })
                    {
                        // The success edge refines only the tested register.
                        int position = left == number ? 1 : right == number ? 2 : 0;
                        if (position != 0 && number.TypeIndex == null)
                        {
                            start = AnnotateRegisterInput(
                                code,
                                output,
                                start,
                                test,
                                position,
                                IntegerTypeBits
                            );
                        }
                    }

                    output.Write(code.Span[start..body[index + 1].Offset]);
                }

                if (test.Definition.Opcode == IsNil)
                {
                    BeamCompactWriter.Write(output, AtomTag, 0);
                }

                BeamCompactWriter.Write(output, XRegisterTag, 0);
                output.WriteByte(Return);
                copied = body[index + 3].Offset;
                index += 2;
            }
        }

        output.Write(code.Span[copied..]);
        highestOpcode = Math.Max(highestOpcode, BifTwo);

        return output.ToArray();

        bool LocalPredicate(int index, int label)
        {
            // A cold false block shared by a later fallthrough may have been
            // introduced by beam_jump after redundant_br. Require the original
            // adjacent false successor for the additional predicates.
            if (!labels.TryGetValue(label, out int target) || target != index + 3)
            {
                return false;
            }

            // A join of failed ranges can carry different type bounds.
            // Leave that decision to the interval pass until the incoming
            // types have been joined, instead of assuming a single path.
            if (index >= 2 && body[index - 1].Definition.Opcode == IsGreaterOrEqual
                && body[index - 2] is { Definition.Opcode: Label, Operands: [var entry] }
                && joined.Contains((int)entry.Value))
            {
                return false;
            }

            // Prove the last use of a projected field in the same block.
            if (body[index].Operands.Count == 2
                && (index == 0 || body[index - 1] is not { Definition.Opcode: GetTupleElement, Operands: [_, _, var field] }
                    || field != body[index].Operands[1]))
            {
                return false;
            }

            return falseReturns.ContainsKey(label) || DisjointFallback(index, label);
        }

        // A failed range test after is_integer cannot satisfy the shared
        // atom fallback. Other predecessors still need that comparison.
        bool DisjointFallback(int index, int label)
        {
            if (index == 0 || body[index - 1] is not { Definition.Opcode: IsInteger, Operands: [_, var input] }
                || !labels.TryGetValue(label, out int target) || target + 3 >= body.Count)
            {
                return false;
            }

            // This same pass may still have to collapse the fallback itself.
            if (body[target + 1] is
                {
                    Definition.Opcode: ExactEqualTest,
                    Operands: [var mismatch, var tested, { Kind: BeamOperandParameters.Atom }]
                }
                && SameProjectionRegister(tested, input) && falseReturns.ContainsKey((int)mismatch.Value)
                && ReturnsAtom(target + 2, trueAtom))
            {
                return true;
            }

            return body[target + 1] is
            {
                Definition.Opcode: BifTwo,
                Operands: [_, var bif, var value, { Kind: BeamOperandParameters.Atom }, var result]
            }
                && SameProjectionRegister(input, value) && IsBareX0(result) && body[target + 2].Definition.Opcode == Return
                && atoms.TryGetValue(ErlangModuleNames.Module, out int erlang)
                && atoms.TryGetValue(ErlangOperators.ExactEqual, out int exact)
                && imports.TryGetValue((erlang, exact, 2), out int equality) && bif.Value == equality;
        }

        static string? Predicate(byte opcode) => opcode switch
        {
            ExactEqualTest or IsNil => ErlangOperators.ExactEqual,
            ExactNotEqualTest => ErlangOperators.ExactNotEqual,
            NumericEqualTest => ErlangOperators.NumericEqual,
            NumericNotEqualTest => ErlangOperators.NumericNotEqual,
            IsLess => ErlangOperators.Less,
            IsGreaterOrEqual => ErlangOperators.GreaterOrEqual,
            IsInteger => AutoImportNames.IsInteger,
            IsFloat => AutoImportNames.IsFloat,
            IsNumber => AutoImportNames.IsNumber,
            IsList => AutoImportNames.IsList,
            IsAtom => AutoImportNames.IsAtom,
            IsTuple => AutoImportNames.IsTuple,
            IsBinary => AutoImportNames.IsBinary,
            IsMap => AutoImportNames.IsMap,
            IsBoolean => AutoImportNames.IsBoolean,
            _ => null
        };

        bool ReturnsAtom(int index, int atom) =>
            body[index] is { Definition.Opcode: Move, Operands: [{ Kind: BeamOperandParameters.Atom } value, var destination] }
            && value.Value == atom && IsBareX0(destination)
            && body[index + 1].Definition.Opcode == Return;
    }
}
