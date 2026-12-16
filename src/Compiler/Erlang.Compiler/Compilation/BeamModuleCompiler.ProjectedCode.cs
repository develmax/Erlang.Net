using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasProjectedCodeInputs(
            FunctionDefinition function,
            Integer plain,
            Integer detail,
            Integer computed,
            Atom tag,
            Expr.RecordAccess field
        )
        {
            if (!CanUseEntryTypeFacts() || plain.Equals(detail) || plain.Equals(computed) || detail.Equals(computed))
            {
                return false;
            }

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, use) =>
            {
                if (caller.Clauses is not [{ Guard: null, Body: Expr.Case root } row] || !IndependentVariables(row.Patterns)
                    || use.Arguments[0] is not Expr.Variable input)
                {
                    return false;
                }

                return Prove(root);

                bool Prove(Expr.Case choice)
                {
                    foreach (var arm in choice.Clauses)
                    {
                        if (arm.Guard is not null)
                        {
                            return false;
                        }
                        if (arm.Patterns is [Erlang.Pattern.Literal] && arm.Body is Expr.Case nested && Prove(nested))
                        {
                            return true;
                        }
                        if (ReferenceEquals(arm.Body, use) && arm.Patterns is [Erlang.Pattern.Variable matched]
                            && input.Name == matched.Name && !IsWildcard(matched) && IndependentVariables(row.Patterns, matched)
                            && choice.Value is Expr.Call { Module: null, DynamicRemote: false } producer
                            && localFunctions.TryGetValue((producer.Function, producer.Arguments.Count), out var source)
                            && !owner.IsDeclaredNative((source.Name, source.Arity))
                            && source.Clauses is [{ Guard: null } entry] && IndependentVariables(entry.Patterns))
                        {
                            var excluded = choice.Clauses.TakeWhile(item => !ReferenceEquals(item, arm))
                                .Where(item => item.Guard is null && item.Patterns is [Erlang.Pattern.Literal])
                                .Select(item => ((Erlang.Pattern.Literal)item.Patterns[0]).Value).ToHashSet();

                            return All(entry.Body, null);

                            bool All(Expr result, string? projected)
                            {
                                if (result is Expr.Sequence sequence)
                                {
                                    return All(sequence.Items[^1], projected);
                                }
                                if (result is Expr.Case branch)
                                {
                                    foreach (var alternative in branch.Clauses)
                                    {
                                        string? captured = projected;
                                        if (alternative.Patterns is [AliasPattern alias] && TryReadPatternAlias(alias, out var value, out var shape)
                                            && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal name, _] } && tag.Equals(name.Value))
                                        {
                                            captured = value.Name;
                                        }

                                        if (!All(alternative.Body, captured))
                                        {
                                            return false;
                                        }
                                    }

                                    return true;
                                }
                                if (result is Expr.Literal { Value: Atom literal })
                                {
                                    return excluded.Contains(literal);
                                }
                                if (result is not Expr.Tuple { Items: [Expr.Literal { Value: Integer code }, var record, var payload] })
                                {
                                    return false;
                                }

                                if (code.Equals(plain))
                                {
                                    return true;
                                }
                                if (code.Equals(detail))
                                {
                                    return payload is Expr.Variable same && projected == same.Name;
                                }
                                if (!code.Equals(computed) || record is not Expr.Variable saved)
                                {
                                    return false;
                                }

                                int index = Array.FindIndex(entry.Patterns.ToArray(), parameter =>
                                    parameter is Erlang.Pattern.Variable candidate && candidate.Name == saved.Name);

                                return index >= 0 && HasCheckedFieldPath(source, index, field);
                            }
                        }
                    }

                    return false;
                }
            }
            );
        }

        private bool TryEmitProjectedCodeCases(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Integer plain }, var a, var b] }, var u],
                    Body: var fixedResult
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer detail }, var c,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }]
                    }, var v],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom envelope }, Expr.Tuple
                        {
                            Items: [
                            Expr.Literal code, Expr.Literal metadata, Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Literal prefix, Right: Expr.Variable content
                            } append]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer computed }, Erlang.Pattern.Variable record,
                            Erlang.Pattern.Variable key]
                    }, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable normalized, Value: Expr.Call convert },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable found, Value: Expr.Call
                            {
                                Arguments: [
                                Expr.RecordAccess field, Expr.Variable arg, Expr.Literal fallback]
                            } read
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable tail, Value: Expr.Case
                            {
                                Value: Expr.Catch
                                {
                                    Operand: Expr.Call
                                    { Arguments: [Expr.RecordAccess optional] } format
                                }, Clauses: [
                                {
                                    Guard: var guard, Patterns: [Erlang.Pattern.Variable valid], Body: Expr.List
                                    {
                                        Tail: null, Items: [
                                        Expr.Tuple { Items: [Expr.Literal option, Expr.Variable original] }]
                                    }
                                },
                                { Guard: null, Patterns: [var any], Body: var empty }]
                            }
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                            {
                                Tail: Expr.Variable extra, Items: [
                                var start, Expr.Tuple { Items: [Expr.Literal name, Expr.Call make] }, var middle,
                                Expr.Tuple { Items: [Expr.Literal label, Expr.Variable value] }]
                            }
                        },
                            Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom outer }, Expr.Tuple
                            {
                                Items: [
                                Expr.Literal inner, Expr.Variable result, Expr.Literal last]
                            }]
                        }]
                    }
                }]
                || !IndependentVariables([a, b, u]) || !IndependentVariables([c, v], item) || IsWildcard(item) || item.Name != content.Name
                || !DistinctBindings(
                    record,
                    key,
                    data,
                    normalized,
                    found,
                    tail,
                    valid,
                    list
                )
                || !AttributeLiteral.TryNormalizeConstant(fixedResult, out var constant)
                || !AttributeLiteral.TryNormalizeConstant(start, out var first) || !AttributeLiteral.TryNormalizeConstant(middle, out var third)
                || !MatchesVariables(convert.Arguments, key) || !MatchesVariables(make.Arguments, data)
                || !ReadsField(field, record) || !ReadsField(optional, data) || !IsWildcard(any)
                || !IsUnaryBif(guard, AutoImportNames.IsList, valid) || !IsNilExpression(empty)
                || arg.Name != normalized.Name || original.Name != valid.Name || extra.Name != tail.Name
                || value.Name != found.Name || result.Name != list.Name
                || new[] { convert, read, format, make }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || computed.Value >= detail.Value || detail.Value >= plain.Value || computed.Value < long.MinValue || plain.Value > long.MaxValue
                || !HasProjectedCodeInputs(
                    function,
                    plain,
                    detail,
                    computed,
                    tag,
                    field
                ))
            {
                return false;
            }

            int fixedArm = Label();
            int formatArm = Label();
            int dynamicArm = Label();
            int caught = Label();
            int skip = Label();
            int resume = Label();
            int bad = Label();
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitTuplePart(0, 2, 4);
            owner.instructions.WriteByte(SelectValue);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                (long)computed.Value,
                (long)plain.Value
            );
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.LiteralOperand(computed);
            owner.Operand(LabelTag, dynamicArm);
            owner.LiteralOperand(detail);
            owner.Operand(LabelTag, formatArm);
            owner.LiteralOperand(plain);
            owner.Operand(LabelTag, fixedArm);
            Mark(fixedArm);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(formatArm);
            EmitFrameAllocation(5, 0);
            owner.EmitTuplePart(4, 1, 1);
            owner.EmitConstant(prefix.Value, 0);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(7, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(code.Value);
            owner.LiteralOperand(metadata.Value);
            owner.Operand(XRegisterTag, 0);
            EmitLookupTag(envelope, 0);
            owner.EmitFrameReturn();
            Mark(dynamicArm);
            EmitFrameAllocation(5, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(3, 2);
            owner.MoveToX0(XRegisterTag, 4);
            at = EmitBranchCall(convert, location);
            owner.EmitTuplePart(
                2,
                field.Index,
                1,
                YRegisterTag
            );
            owner.EmitConstant(fallback.Value, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitSlotKills([2]);
            at = EmitBranchCall(read, at);
            SaveOutgoingX(0, 0);
            EnterCatch(2, caught);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                1,
                Term.A(optional.Name),
                optional.Arity
            );
            owner.EmitTuplePart(
                1,
                optional.Index,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(format, at);
            EndCatch(2, caught);
            owner.Op(IsList, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(option.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            SaveOutgoingX(0, 2);
            JumpTo(resume);
            Mark(skip);
            owner.Op(Move, AtomTag, NilAtomIndex);
            owner.Operand(YRegisterTag, 2);
            Mark(resume);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            EmitBranchCall(make, at);
            EmitOwnedRecordHeap(2 * 3 + 4 * ConsHeapWords + 7, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(label.Value);
            owner.Operand(YRegisterTag, 0);
            EmitWithSavedTail(1, 1, 1);
            EmitBranchCons(() => owner.LiteralOperand(third), 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(name.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(first), 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(inner.Value);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(last.Value);
            EmitLookupTag(outer, 0);
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (optional.SourceLine != 0)
            {
                owner.EmitLine(new(optional.PreprocessorFile ?? location.File, optional.SourceLine));
            }
            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
