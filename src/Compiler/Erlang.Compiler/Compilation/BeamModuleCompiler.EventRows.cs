using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEventRows(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                0 => TryEmitLinkedLookup(function),
                1 => TryEmitEnvelopeRoutes(function),
                2 => TryEmitEnvelopeRoutes(function) || TryEmitTupleNodeEffect(function)
                    || TryEmitMatchedStateExit(function) || TryEmitRecordQuery(function)
                    || TryEmitSimpleStateExit(function, failure) || TryEmitSecondArgumentRecord(function),
                _ => false
            };
        }

        private sealed record EnvelopeRoute(
            Atom Tag,
            Term Prefix,
            Atom? Marker,
            Expr.Call? Action
        );

        private EnvelopeRoute? ReadEnvelopeRoute(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable ignored,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable sender, var middle, Erlang.Pattern.Variable value] }]
                    }, ..],
                    Body: Expr.Tuple { Items: [var title, Expr.Variable returned, var payload] }
                }
                || row.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(title, out var prefix) || sender.Name != returned.Name
                || IsWildcard(sender) || IsWildcard(value))
            {
                return null;
            }

            var extras = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new List<Erlang.Pattern.Variable> { sender, value, ignored };
            names.AddRange(extras);
            if (middle is Erlang.Pattern.Variable format)
            {
                names.Add(format);
                if (IsWildcard(format) || !DistinctBindings(names.Where(variable => !IsWildcard(variable)).ToArray())
                    || payload is not Expr.List { Tail: null, Items: [Expr.Tuple pair] }
                    || !MatchesVariables(pair.Items, format, value))
                {
                    return null;
                }

                return new(
                    key,
                    prefix,
                    null,
                    null
                );
            }

            if (middle is not Erlang.Pattern.Literal { Value: Atom marker } || payload is not Expr.Call action
                || extras.Any(variable => IsWildcard(variable)) || !DistinctBindings(names.Where(variable => !IsWildcard(variable)).ToArray())
                || !MatchesVariables(action.Arguments, [value, .. extras]) || !TryResolveOrdinaryCallTarget(action, out _))
            {
                return null;
            }

            return new(
                key,
                prefix,
                marker,
                action
            );
        }

        private bool TryEmitEnvelopeRoutes(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not { Guard: null, Body: Expr.Literal fallback } other
                || !HasUnconditionalParameters(other))
            {
                return false;
            }

            var rows = new Dictionary<Atom, EnvelopeRoute>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadEnvelopeRoute(clause) is not { } route || !rows.TryAdd(route.Tag, route))
                {
                    return false;
                }
            }

            var branches = rows.Values.OrderByDescending(item => item.Tag,
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                .Select(item => (Row: item, Label: Label())).ToArray();
            int bad = Label();
            int free = function.Arity;
            EmitTupleArityGuard(0, 3, bad);
            owner.EmitTuplePart(0, 0, free);
            owner.EmitTuplePart(0, 2, 0);
            EmitLiteralBranches(free, bad, branches.Select(item => ((Term)item.Row.Tag, item.Label)).ToArray());
            foreach (var (row, label) in branches)
            {
                Mark(label);
                EmitTupleArityGuard(0, 3, bad);
                if (row.Marker is { } marker)
                {
                    owner.EmitTuplePart(0, 0, free);
                    owner.EmitTuplePart(0, 1, free + 1);
                    owner.EmitAtomTest(free + 1, marker.Name, bad);
                    EmitFrameAllocation(free + 1, 1);
                    SaveOutgoingX(free, 0);
                    owner.EmitTuplePart(0, 2, 0);
                    EmitBranchCall(row.Action!, location);
                    EmitOwnedRecordHeap(4, 1);
                }
                else
                {
                    EmitOwnedRecordHeap(9, 1);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 2);
                    owner.EmitTuplePart(0, 2, 0);
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 0));
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 3, 0);
                owner.LiteralOperand(row.Prefix);
                owner.Operand(row.Marker is null ? XRegisterTag : YRegisterTag, row.Marker is null ? 1 : 0);
                owner.Operand(XRegisterTag, 0);
                if (row.Marker is null)
                {
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    owner.EmitFrameReturn(1);
                }
            }

            Mark(bad);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }

        private bool IsNodeDifference(Expr? guard, Erlang.Pattern.Variable input) =>
            guard is Expr.Binary
            {
                Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual, Left: var remote,
                Right: Expr.Call { Function: AutoImportNames.Node, Arguments: [] } local
            } && IsUnaryEntryTest(remote, AutoImportNames.Node, input) && owner.ResolvesErlangBif(local);

        private void EmitNodeDifference(int source, int target, int fallback)
        {
            EmitUnaryGuardInstruction(AutoImportNames.Node, fallback);
            owner.Operand(XRegisterTag, source);
            owner.Operand(XRegisterTag, target);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
            owner.Operand(XRegisterTag, target + 1);
            owner.Op(ExactNotEqualTest, LabelTag, fallback);
            owner.EmitTypedRegister(target, AtomTypeBits);
            owner.EmitTypedRegister(target + 1, AtomTypeBits);
        }

        private bool TryEmitTupleNodeEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable state],
                    Guard: var guard, Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, Expr.Variable saved] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable eventValue, Erlang.Pattern.Variable current],
                    Body: Expr.Sequence
                    {
                        Items: [var effect, Expr.Tuple { Items: [Expr.Literal { Value: Atom second }, Expr.Variable original] }]
                    }
                }]
                || IsWildcard(state) || saved.Name != state.Name || current.Name != original.Name
                || tuple.Items.Count < 2 || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings([state, .. tuple.Items.Cast<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v))])
                || !DistinctBindings(eventValue, current))
            {
                return false;
            }

            int field = tuple.Items.ToList().FindIndex(item => !IsWildcard(item) && IsNodeDifference(guard, (Erlang.Pattern.Variable)item));
            if (field < 0)
            {
                return false;
            }

            Expr.Call? prepare = null;
            Term? expected = null;
            Expr.Call invoke;
            if (effect is Expr.Call direct && MatchesVariables(direct.Arguments, current, eventValue))
            {
                invoke = direct;
            }
            else if (effect is Expr.Match
            {
                Pattern: Erlang.Pattern.Literal target,
                Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Call convert] } action
            } && input.Name == current.Name && MatchesVariables(convert.Arguments, eventValue)
                && TryResolveOrdinaryCallTarget(convert, out _))
            {
                invoke = action;
                prepare = convert;
                expected = target.Value;
            }
            else
            {
                return false;
            }

            if (!TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return false;
            }

            int ordinary = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, ordinary);
            owner.EmitTuplePart(0, field, 2);
            EmitNodeDifference(2, 2, ordinary);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(first, 1);
            owner.instructions.WriteByte(Return);
            Mark(ordinary);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = location;
            if (prepare is null)
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                at = EmitBranchCall(prepare, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
            }

            at = EmitBranchCall(invoke, at);
            int bad = 0;
            if (expected is not null)
            {
                bad = Label();
                owner.Op(ExactEqualTest, LabelTag, bad);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected);
            }

            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(second);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            if (expected is not null)
            {
                Mark(bad);
                owner.EmitArithmeticLine(((Expr.Match)effect).SourceLine, ref at);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private sealed record EventRecord(
            Atom Tag,
            int Count,
            Erlang.Pattern.Variable? Alias,
            IReadOnlyDictionary<string, int> Fields
        );

        private static EventRecord? ReadEventRecord(Erlang.Pattern pattern)
        {
            Erlang.Pattern.Variable? binding = null;
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var variable, out pattern) || IsWildcard(variable))
                {
                    return null;
                }

                binding = variable;
            }

            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple)
            {
                return null;
            }

            var fields = new Dictionary<string, int>();
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is not Erlang.Pattern.Variable field
                    || !IsWildcard(field) && (field.Name == binding?.Name || !fields.TryAdd(field.Name, index)))
                {
                    return null;
                }
            }

            return new(
                tag,
                tuple.Items.Count,
                binding,
                fields
            );
        }

        private bool TryEmitMatchedStateExit(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable id, Erlang.Pattern.Variable skip]
                    }, var record], Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [
                        { Guard: null, Patterns: [var nil], Body: Expr.Literal empty },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Tuple output }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                } fallback]
                || !HasUnconditionalParameters(fallback) || IsWildcard(state) || result.Name != state.Name
                || IsWildcard(id) || !IsWildcard(ignored) || ReadClosedListPattern(nil) is not Nil
                || ReadEventRecord(record) is not { Fields.Count: 2 } info
                || !info.Fields.TryGetValue(id.Name, out int identity) || !info.Fields.TryGetValue(tested.Name, out int previous)
                || identity == previous || !IsWildcard(skip) && (info.Fields.ContainsKey(skip.Name) || info.Alias?.Name == skip.Name))
            {
                return false;
            }

            var fields = new List<(int Register, Term? Literal)>();
            foreach (var expression in output.Items)
            {
                if (expression is Expr.Variable variable && (variable.Name == tested.Name || variable.Name == info.Alias?.Name))
                {
                    fields.Add((variable.Name == tested.Name ? 0 : 1, null));
                }
                else if (TryFoldSourceConstant(expression, out var literal))
                {
                    fields.Add((0, literal));
                }
                else
                {
                    return false;
                }
            }

            int nonempty = Label();
            int other = Label();
            EmitDetailRecordTest(
                0,
                3,
                key,
                other
            );
            EmitDetailRecordTest(
                1,
                info.Count,
                info.Tag,
                other
            );
            owner.EmitTuplePart(1, identity, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTuplePart(1, previous, 0);
            EmitProjectionTest(IsNil, 0, nonempty);
            owner.EmitLiteralReturn(empty.Value);
            Mark(nonempty);
            EmitOwnedRecordHeap(fields.Count + 1, fields.Any(field => field.Register == 1) ? 2 : 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 0);
            foreach (var (register, literal) in fields)
            {
                if (literal is not null)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, register);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(tag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitRecordQuery(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, var record],
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable value, Expr.Variable same] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Literal other, var reason, Expr.Variable original] }
                } fallback]
                || !HasUnconditionalParameters(fallback) || IsWildcard(state) || state.Name != original.Name
                || !TryFoldSourceConstant(reason, out var error)
                || ReadEventRecord(record) is not { Fields.Count: 1, Alias: { } binding } info
                || same.Name != binding.Name || !info.Fields.TryGetValue(value.Name, out int field))
            {
                return false;
            }

            int failed = Label();
            owner.EmitAtomTest(0, key.Name, failed);
            EmitDetailRecordTest(
                1,
                info.Count,
                info.Tag,
                failed
            );
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTuplePart(1, field, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(failed);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(other.Value);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitSimpleStateExit(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable],
                    Body: var empty
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ignored, var record],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                }]
                || !TryFoldSourceConstant(empty, out var value)
                || ReadEventRecord(record) is not { Fields.Count: 1 } info
                || !info.Fields.TryGetValue(result.Name, out int field)
                || ignored.Name == result.Name || ignored.Name == info.Alias?.Name)
            {
                return false;
            }

            int ordinary = Label();
            owner.EmitAtomTest(0, key.Name, ordinary);
            owner.EmitLiteralReturn(value);
            Mark(ordinary);
            EmitDetailRecordTest(
                1,
                info.Count,
                info.Tag,
                failure
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, field, 0);
            EmitWrappingPair(tag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitSecondArgumentRecord(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable value],
                    Body: Expr.Call { Arguments: [Expr.RecordConstruction record, Expr.Variable original] } target
                }] || !DistinctBindings(input, value) || input.Name != original.Name || !TryResolveOrdinaryCallTarget(target, out _))
            {
                return false;
            }

            var tuple = RecordExpressions.Create(record);
            if (!tuple.Items.Any(item => item is Expr.Variable)
                || !tuple.Items.All(item => TryFoldSourceConstant(item, out _) || item is Expr.Variable field && field.Name == value.Name))
            {
                return false;
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 1);
            foreach (var item in tuple.Items)
            {
                if (TryFoldSourceConstant(item, out var literal))
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(target, location);

            return true;
        }

        private bool TryEmitLinkedLookup(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal key] } lookup, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable process], Guard: var test, Body: Expr.Sequence
                            {
                                Items: [Expr.Call link, Expr.Call
                                {
                                    Arguments: [Expr.Variable receiver, Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self]
                                } apply, Expr.Variable original]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal fallback }]
                    }
                }]
                || IsWildcard(process) || !IsUnaryEntryTest(test, AutoImportNames.IsPid, process)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !MatchesVariables(link.Arguments, process)
                || !TryResolveOrdinaryCallTarget(link, out _) && !(link.Function == AutoImportNames.Link && owner.ResolvesErlangBif(link))
                || receiver.Name != process.Name || original.Name != process.Name || !owner.ResolvesErlangBif(self)
                || !TryResolveOrdinaryCallTarget(apply, out _) && !(apply.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(apply)))
            {
                return false;
            }

            int no = Label();
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            EmitProjectionTest(IsPid, 0, no);
            at = EmitBranchCall(link, at);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, self.Function, 0));
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(apply, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(no);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
