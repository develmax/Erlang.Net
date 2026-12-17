using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConditionalAppend(Expr.Binary Join, Term[] Prefix, Term[] Elements);

        // [P ++ Tail || [] /= Tail] yields no element for the empty list,
        // otherwise a singleton. Nil is distinct from every non-nil term
        // under both equality modes, including numbers and improper lists.
        private ConditionalAppend? ReadOptionalListAppend(Expr expression, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right)
        {
            if (expression is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable before,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var marker, Right: Expr.ListComprehension
                        {
                            Items: [Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Variable tail }],
                            Qualifiers: [ComprehensionQualifier.Filter
                            {
                                Expression: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual, Left: var nil,
                                    Right: Expr.Variable test
                                }
                            }]
                        }
                    }
                } append
                || left.Name != before.Name || right.Name != tail.Name || test.Name != right.Name || !IsNilExpression(nil)
                || AppendPrefix(marker) is not { Count: > 0 } prefix || AppendPrefix(separator) is not { Count: > 0 } elements
                || ReadConstantArguments(prefix) is not { } a || ReadConstantArguments(elements) is not { } b)
                return null;

            return new(append, a, b);
        }

        private BeamSourceLocation EmitOptionalListAppend(ConditionalAppend plan, BeamSourceLocation previous)
        {
            int skip = Label();
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(Nil.Value);
            Cons(plan.Elements, 1);
            EmitWindowSingleton(XRegisterTag, 1, 1);
            Mark(skip);
            Cons(plan.Prefix, 0);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitArithmeticLine(plan.Join.SourceLine, ref previous);
            EmitAppend();

            return previous;

            void Cons(Term[] items, int extra)
            {
                EmitOwnedRecordHeap((items.Length + extra) * ConsHeapWords, 2);
                foreach (var item in items.Reverse())
                    EmitBranchCons(() => owner.LiteralOperand(item), 1, 1);
            }
        }

        private bool TryEmitOptionalFieldResponse(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [var shape], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable path,
                        Erlang.Pattern.Variable middle, Erlang.Pattern.Variable end]
                                }, Value: Expr.Call
                                {
                                    Arguments: [
                        Expr.Variable key, Expr.Variable input, Expr.Call { Arguments: [Expr.Variable arg] } source]
                                } prepare
                            },
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call measure },
                    Expr.Case
                            {
                                Value: Expr.Call check, Clauses: [
                                {
                                    Guard: { } guard, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                            Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable info]
                                    }], Body: Expr.Sequence
                                    {
                                        Items: [
                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                                            Value: Expr.Call split
                                        } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable joined, Value: var expression },
                            Expr.Match { Pattern: Erlang.Pattern.Variable title, Value: Expr.Call { Arguments: [var option] } format },
                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable note, Value: Expr.Call
                                            {
                                                Arguments: [var flag, Expr.Variable content,
                                Expr.Variable context]
                                            } describe
                                        },
                            Expr.Tuple
                                        {
                                            Items: [Expr.Literal { Value: Atom result }, Expr.List
                                            {
                                                Items: [
                                Expr.Tuple
                                                {
                                                    Items: [Expr.Literal { Value: Atom extra }, Expr.Tuple
                                                    {
                                                        Items: [var code, Expr.List
                                                        {
                                                            Items.Count: > 0, Tail: null
                                                        } message]
                                                    }]
                                                }, ..]
                                            } output]
                                        }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var fallback }]
                            }]
                        }
                    }]
                || shape is not Erlang.Pattern.Tuple || ReadEventRecord(shape) is not { Fields.Count: 3 } record
                || !HasProvenRecordInput(
                    function,
                    0,
                    record.Tag.Name,
                    record.Count
                )
                || !record.Fields.TryGetValue(key.Name, out int config) || !record.Fields.TryGetValue(input.Name, out int request)
                || arg.Name != key.Name || context.Name != key.Name || joined.Name != content.Name || key.Name == input.Name
                || !HasFixedTupleCallResult(prepare, 3) || !MatchesVariables(measure.Arguments, path) || !MatchesVariables(check.Arguments, path)
                || !MatchesVariables(split.Arguments, new Erlang.Pattern.Variable(input.Name))
                || !new[] { source, prepare, measure, check, split, format, describe }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || FoldConjuncts(guard).ToArray() is not [
                    Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.RecordAccess { Value: Expr.Variable value } field, Right: Expr.Literal expected },
                    Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable compared, Right: Expr.Literal excluded }]
                || value.Name != info.Name || compared.Name != saved.Name
                || ReadOptionalListAppend(expression, left, right) is not { } append
                || !TryFoldSourceConstant(option, out var parameter) || !TryFoldSourceConstant(flag, out var kind)
                || !TryFoldSourceConstant(code, out var type) || fallback is not Expr.Tuple
                {
                    Items: [
                    Expr.Literal { Value: Atom alternate }, Expr.List retained]
                })
                return false;

            var scope = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            if (!BindOnce(
                scope,
                path,
                middle,
                end,
                saved
            ) || !IsWildcard(ignored) && scope.Contains(ignored.Name)
                || !BindOnce(
                    scope,
                    info,
                    left,
                    right,
                    joined,
                    title,
                    note
                ))
                return false;

            string rest = record.Fields.Keys.Single(name => name != key.Name && name != input.Name);
            var data = record.Fields[rest];
            Expr.List? next = output.Items.Count == 1 ? output.Tail as Expr.List : new Expr.List(output.Items.Skip(1).ToArray(), output.Tail);
            if (ReadSavedPair(retained) is not { } oldTag || next is null || ReadSavedPair(next) is not { } newTag)
                return false;

            int current = message.Items.ToList().FindLastIndex(e => e is Expr.Variable);
            if (current < 0 || message.Items[current] is not Expr.Variable last || last.Name != note.Name
                || ReadConstantArguments(message.Items.Skip(current + 1)) is not { } suffix)
                return false;

            var cells = new List<Action>();
            foreach (var item in message.Items.Take(current))
            {
                if (item is Expr.Variable v && (v.Name == joined.Name || v.Name == title.Name))
                    cells.Add(() => owner.Operand(YRegisterTag, v.Name == joined.Name ? 3 : 4));
                else if (TryFoldSourceConstant(item, out var literal))
                    cells.Add(() => owner.LiteralOperand(literal));
                else
                    return false;
            }

            int unchanged = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 6);
            EmitFrameInitialization(0, 4);
            SaveOutgoingX(0, 5);
            SaveRequestField(0, config, 4);
            ReloadOutgoingY(4, 0);
            var at = EmitBranchCall(source, location);
            SaveField(5, request, 3);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(prepare, at);
            SaveRequestField(0, 0, 2);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(measure, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(check, at);
            SaveField(1, 1, 0);
            SaveField(1, 2, 1);
            SaveField(5, data, 5);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                unchanged
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(0, field.Index, 0);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.Op(ExactNotEqualTest, LabelTag, unchanged);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(excluded.Value);
            ReloadOutgoingY(3, 0);
            ClearDetailSlots(2, 3);
            at = EmitBranchCall(split, at);
            EmitTupleArityGuard(0, 2, invalid);
            at = EmitOptionalListAppend(append, at);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(parameter, 0);
            at = EmitBranchCall(format, at);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 2);
            SaveOutgoingX(0, 4);
            owner.EmitConstant(kind, 0);
            EmitBranchCall(describe, at);
            int retainedWords = 3 + 3 + ConsHeapWords + 3;
            int messageWords = (cells.Count + 1) * ConsHeapWords + 3 + 3 + ConsHeapWords;
            EmitOwnedRecordHeap(retainedWords + messageWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(suffix));
            owner.Operand(XRegisterTag, 0);
            foreach (var cell in cells.AsEnumerable().Reverse())
                EmitBranchCons(cell, 0, 0);

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(type);
            owner.Operand(XRegisterTag, 0);
            PutSavedPair(1, newTag);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(extra.Name)), (XRegisterTag, 0));
            EmitRecordCons(XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(result.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(6);
            Mark(unchanged);
            EmitOwnedRecordHeap(retainedWords, 0);
            PutSavedPair(0, oldTag);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(alternate.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(6);
            EmitBinaryDetailBadMatch(invalid, match, split);

            return true;

            Atom? ReadSavedPair(Expr.List list) =>
                list is { Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Tuple pair] }], Tail: Expr.Variable remainder }
                && remainder.Name == rest && MatchesVariables(pair.Items, middle, end) ? label : null;

            void PutSavedPair(int register, Atom label)
            {
                owner.EmitTagMatchTuple(register, (YRegisterTag, 0), (YRegisterTag, 1));
                owner.EmitTagMatchTuple(register, (AtomTag, owner.Intern(label.Name)), (XRegisterTag, register));
                owner.Op(PutList, XRegisterTag, register);
                owner.Operand(YRegisterTag, 5);
                owner.Operand(XRegisterTag, register);
            }

            void SaveField(int slot, int index, int destination)
            {
                owner.Op(GetTupleElement, YRegisterTag, slot);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, destination);
            }
        }
    }
}
