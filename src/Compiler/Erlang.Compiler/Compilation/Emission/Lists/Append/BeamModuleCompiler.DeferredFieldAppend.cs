using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DeferredFieldAppend(
            int First,
            int Second,
            int Third,
            Expr.Call[] Initial,
            Expr.Call SecondCall,
            Expr.Call LastCall,
            Expr.Call Combine,
            (Term Prefix, Expr.Call Call)[] Middle,
            Expr.Call Prepend,
            (Term Prefix, Expr.Call Call)[] Leading
        );

        private DeferredFieldAppend? ReadDeferredFieldAppend(Expr body, Dictionary<string, int> inputs)
        {
            var leading = ReadConstants(ref body);
            if (leading.Count == 0 || body is not Expr.Binary { Operator: ErlangOperators.Append } before)
            {
                return null;
            }

            Expr suffix = before.Right;
            var middle = ReadConstants(ref suffix);
            if (suffix is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Call { Arguments: [Expr.Variable second] } one,
                    Right: Expr.Call { Arguments: [Expr.Variable third] } two
                } pair
                || !inputs.TryGetValue(second.Name, out int left) || !inputs.TryGetValue(third.Name, out int right)
                || !BindActionCall(ref one) || !BindActionCall(ref two))
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            Expr source = before.Left;
            while (source is Expr.Call { Arguments: [var item] } call)
            {
                if (!BindActionCall(ref call))
                {
                    return null;
                }

                calls.Add(call);
                source = item;
            }
            if (calls.Count == 0 || source is not Expr.Variable value || !inputs.TryGetValue(value.Name, out int first))
            {
                return null;
            }

            calls.Reverse();

            return new(
                first,
                left,
                right,
                calls.ToArray(),
                one,
                two,
                ReadLocatedAppend(pair),
                middle.ToArray(),
                ReadLocatedAppend(before),
                leading.ToArray()
            );

            static List<(Term, Expr.Call)> ReadConstants(ref Expr node)
            {
                var result = new List<(Term, Expr.Call)>();
                while (node is Expr.Binary { Operator: ErlangOperators.Append } append
                    && TryFoldSourceConstant(append.Left, out var value) && IsUnexpandedAppendPrefix(value))
                {
                    result.Add((value, ReadLocatedAppend(append)));
                    node = append.Right;
                }

                result.Reverse();

                return result;
            }
        }

        private bool TryEmitDeferredFieldAppend(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Tuple record], Body: var body }]
                || ReadFreshRecordFields(record, [], out var tag) is not { } fields || ReadDeferredFieldAppend(body, fields) is not { } plan)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                0,
                tag.Name,
                record.Items.Count
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    record.Items.Count
                );
            }

            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            EmitDeferredFieldAppend(
                plan,
                1,
                location,
                true
            );

            return true;
        }

        private BeamSourceLocation EmitDeferredFieldAppend(
            DeferredFieldAppend plan,
            int slot,
            BeamSourceLocation previous,
            bool tail
        )
        {
            owner.EmitTuplePart(
                tail ? 0 : slot,
                plan.First,
                0,
                tail ? XRegisterTag : YRegisterTag
            );
            var at = previous;
            foreach (var call in plan.Initial)
            {
                at = EmitBranchCall(call, at);
            }

            // Defer each projection until the call that consumes it. The
            // register holding the record can be reused after its last read.
            owner.EmitTuplePart(
                slot,
                plan.Second,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.SecondCall, at);
            owner.EmitTuplePart(
                slot,
                plan.Third,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, slot);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(plan.LastCall, at);
            PrependSaved(slot, plan.Combine, false);
            foreach (var (prefix, call) in plan.Middle)
            {
                PrependConstant(prefix, call, false);
            }

            PrependSaved(0, plan.Prepend, tail);
            for (int i = 0; i < plan.Leading.Length; i++)
            {
                var item = plan.Leading[i];
                PrependConstant(item.Prefix, item.Call, tail && i + 1 == plan.Leading.Length);
            }

            return at;

            void PrependSaved(int index, Expr.Call call, bool release)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(index, 0);
                if (release)
                {
                    EmitRangeTrim(slot + 1, 0);
                }
                else
                {
                    EmitFrameInitialization(index, index + 1);
                }

                at = EmitBranchCall(call, at);
            }

            void PrependConstant(Term prefix, Expr.Call call, bool last)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(prefix, 0);
                if (last)
                {
                    EmitProtectedProjectionTail(call, 0, at);
                }
                else
                {
                    at = EmitBranchCall(call, at);
                }
            }
        }

        private bool TryEmitMapGuardedAppend(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple record],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable left,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: var prefix,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable baseText,
                                        Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: var separator,
                                            Right: Expr.Call { Arguments: [Expr.Variable number] } convert
                                        }
                                    } append
                                }
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: var body },
                        Expr.Maybe
                            {
                                Items: [
                            Expr.MaybeMatch
                                {
                                    Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                                    Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [var slot] } probe
                                },
                            Expr.MaybeMatch
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                Erlang.Pattern.Literal { Value: Atom pair }, Erlang.Pattern.Variable payload]
                                    },
                                    Value: Expr.Call
                                    {
                                        Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                        Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable receiver, var absent]
                                    }
                                },
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable leading, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Call
                                        {
                                            Arguments: [
                                    var format, Expr.List { Items: [Expr.Variable substitute], Tail: null }]
                                        } render,
                                        Right: Expr.Variable trailing
                                    } join
                                } complete],
                                Clauses: [
                                    {
                                        Guard: null, Patterns: [var unmatched], Body: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Variable simple, Right: Expr.Variable end
                                        } fallback
                                    }]
                            }]
                        }
                    }]
                || record.Items.OfType<AliasPattern>().ToArray() is not [var alias]
                || !TryReadPatternAlias(alias, out var map, out var shape)
                || shape is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom first }, Value: Erlang.Pattern.Variable a },
                    { Key: Expr.Literal { Value: Atom second }, Value: Erlang.Pattern.Variable b }]
                }
                || first.Equals(second) || !DistinctBindings(
                    map,
                    a,
                    b,
                    left,
                    right,
                    payload
                ) || map.Name != receiver.Name
                || !(baseText.Name == a.Name && number.Name == b.Name || baseText.Name == b.Name && number.Name == a.Name)
                || !BindActionCall(ref convert) || !owner.ResolvesErlangBif(probe) || !BindActionCall(ref render)
                || !TryFoldSourceConstant(slot, out var dictionaryKey) || !TryFoldSourceConstant(absent, out var defaultValue)
                || !TryFoldSourceConstant(format, out var template) || !IsEffectWildcard(unmatched)
                || leading.Name != left.Name || simple.Name != left.Name || trailing.Name != right.Name || end.Name != right.Name
                || substitute.Name != payload.Name || ReadShortPrefix(prefix) is not { } start
                || ReadShortPrefix(separator) is not { } divider)
            {
                return false;
            }

            var plain = new Erlang.Pattern.Tuple(record.Items.Select(p => ReferenceEquals(p, alias) ? map : p).ToArray());
            if (ReadFreshRecordFields(plain, [a.Name, b.Name, left.Name, right.Name, payload.Name], out var tag) is not { } fields
                || !fields.Remove(map.Name, out int index) || ReadDeferredFieldAppend(body, fields) is not { } plan)
            {
                return false;
            }

            int missing = Label();
            int found = Label();
            int skip = Label();
            if (!HasProvenRecordInput(
                function,
                0,
                tag.Name,
                record.Items.Count
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    record.Items.Count
                );
            }

            owner.EmitTuplePart(0, index, 1);
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (first, XRegisterTag, a.Name == number.Name ? 3 : 2),
                (second, XRegisterTag, b.Name == number.Name ? 3 : 2)
            );
            EmitFrameAllocation(4, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(convert, location);
            Push(divider, XRegisterTag);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(ReadLocatedAppend(append), at);
            Push(start, YRegisterTag);
            at = EmitDeferredFieldAppend(
                plan,
                3,
                at,
                false
            );

            EmitLiteralDictionaryRead(dictionaryKey, 1);
            SaveOutgoingX(0, 3);
            owner.EmitAtomTest(1, expected.Name, skip);
            EmitKnownMapFields(
                YRegisterTag,
                2,
                missing,
                (key, XRegisterTag, 0)
            );
            JumpTo(found);
            Mark(missing);
            owner.EmitConstant(defaultValue, 0);
            Mark(found);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                pair,
                2
            );
            EmitOwnedRecordHeap(2, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.EmitConstant(template, 0);
            var rendered = EmitBranchCall(render, at);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 2);
            rendered = EmitBranchCall(ReadLocatedAppend(join), rendered);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(ReadLocatedAppend(complete), 2, rendered);

            Mark(skip);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(ReadLocatedAppend(fallback), 4, at);

            return true;

            static Term[]? ReadShortPrefix(Expr value)
            {
                if (AppendPrefix(value) is not { Count: > 0 } cells || cells.Any(part => part is not Expr.Literal))
                {
                    return null;
                }

                return cells.Cast<Expr.Literal>().Select(item => item.Value).ToArray();
            }

            void Push(Term[] cells, int tag)
            {
                EmitOwnedRecordHeap(ConsHeapWords * cells.Length, 1);
                for (int i = cells.Length - 1; i >= 0; i--)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(cells[i]);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(i == 0 ? tag : XRegisterTag, i == 0 ? 1 : 0);
                }
            }
        }
    }
}
