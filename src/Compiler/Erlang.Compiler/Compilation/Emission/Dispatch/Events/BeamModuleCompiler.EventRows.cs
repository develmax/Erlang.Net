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

            if (function.Arity == 2 && TryEmitNestedTupleEffects(function))
            {
                return true;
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

        private sealed record NestedEnvelopeEffect(
            Atom Tag,
            int Width,
            Expr.Call Prefix,
            Expr.Call Prepare,
            Expr.Call Consume,
            Action? Construct,
            int Heap,
            bool Bound
        );

        private static bool HasIndependentInputs(Clause clause, out HashSet<string> names)
        {
            var found = new HashSet<string>(StringComparer.Ordinal);
            names = found;

            return clause.Patterns.All(Visit);

            bool Visit(Pattern pattern) => pattern switch
            {
                Erlang.Pattern.Variable variable => IsWildcard(variable) || found.Add(variable.Name),
                Erlang.Pattern.Any or Erlang.Pattern.Literal => true,
                Erlang.Pattern.Tuple tuple => tuple.Items.All(Visit),
                Erlang.Pattern.List list => list.Items.All(Visit) && (list.Tail is null || Visit(list.Tail)),
                AliasPattern alias => TryReadPatternAlias(alias, out var binding, out var value) && Visit(binding) && Visit(value),
                _ => false
            };
        }

        private static bool ReturnsEventState(Expr? expression, Erlang.Pattern.Variable state, Atom tag) =>
            expression is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable value] }
                && tag.Equals(literal.Value) && value.Name == state.Name;

        private NestedEnvelopeEffect? ReadNestedEnvelopeEffect(Clause clause, Atom result, bool list)
        {
            if (!HasIndependentInputs(clause, out var names) || clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [_, Erlang.Pattern.Variable group, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable actor, var middle, var last]
                        }]
                    }, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Call
                        {
                            Arguments: [
                    Expr.Call { Arguments.Count: 0 } prefix, var info, Expr.Variable text, Expr.Variable dest, Expr.Variable argument
                ]
                        } consume, var returned]
                    } body
                } || !ReturnsEventState(returned, state, result)
                || group.Name != dest.Name || state.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(prefix, out var before)
                || !HasOrdinaryClosedTryTarget(consume))
            {
                return null;
            }

            Expr.Call prepare;
            bool bound = body.Items.Count == 3;
            if (bound && body.Items[0] is Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: Expr.Call first }
                && info is Expr.Variable use && temp.Name == use.Name && names.Add(temp.Name))
            {
                prepare = first;
            }
            else if (body.Items.Count == 2 && info is Expr.Call nested)
            {
                prepare = nested;
            }
            else
            {
                return null;
            }

            if (!HasOrdinaryClosedTryTarget(prepare)
                || prepare.Arguments is not [Expr.Variable from, var value] || from.Name != actor.Name)
            {
                return null;
            }

            prefix = prefix with { Module = before };
            if (list)
            {
                if (bound || middle is not Erlang.Pattern.Variable and not Erlang.Pattern.Any
                    || last is not Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom pairTag }, Erlang.Pattern.Variable field
                    ]
                        }], Tail: Erlang.Pattern.Variable rest
                    } || rest.Name != text.Name)
                {
                    return null;
                }

                return Construct(pairTag, [field]);
            }

            if (last is not Erlang.Pattern.Variable payload || payload.Name != text.Name)
            {
                return null;
            }

            if (!bound && ReadEventRecord(middle) is { Alias: { } alias, Fields.Count: 0 } record
                && value is Expr.Variable pass && pass.Name == alias.Name)
            {
                return new(
                    record.Tag,
                    record.Count,
                    prefix,
                    prepare,
                    consume,
                    null,
                    0,
                    false
                );
            }

            return bound && middle is Erlang.Pattern.Tuple
            {
                Items: [
                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c
            ]
            } ? Construct(tag, [a, b, c]) : null;

            NestedEnvelopeEffect? Construct(Atom marker, Erlang.Pattern.Variable[] fields)
            {
                if (!DistinctBindings(fields) || value is not Expr.RecordConstruction construction)
                {
                    return null;
                }

                var tuple = RecordExpressions.Create(construction);
                var operands = new List<Action>();
                foreach (var item in tuple.Items)
                {
                    int index = item is Expr.Variable input ? Array.FindIndex(fields, candidate => candidate.Name == input.Name) : -1;
                    if (index >= 0)
                    {
                        operands.Add(() => owner.Operand(XRegisterTag, list ? 1 : index));
                    }
                    else if (TryFoldSourceConstant(item, out var literal))
                    {
                        operands.Add(() => owner.LiteralOperand(literal));
                    }
                    else
                    {
                        return null;
                    }
                }

                return new(
                    marker,
                    fields.Length + 1,
                    prefix,
                    prepare,
                    consume,
                    Emit,
                    operands.Count + 1,
                    bound
                );

                void Emit()
                {
                    owner.EmitTupleHeader(XRegisterTag, operands.Count, 1);
                    foreach (var emit in operands)
                    {
                        emit();
                    }
                }
            }
        }

        private bool TryEmitNestedTupleEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable or Erlang.Pattern.Any,
                    Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable sender, Erlang.Pattern.Literal { Value: Atom action },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable node, Erlang.Pattern.Variable values] }]
                        }]
                    }, Erlang.Pattern.Variable state],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: var remote, Right: Expr.Call { Function: AutoImportNames.Node, Arguments: [] } local
                    },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable answer, Value: Expr.Call apply },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable to,
                            Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom ack }, Expr.Variable key] }
                        } signal,
                        Expr.Variable returned
                    ]
                    }
                } request,
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable or Erlang.Pattern.Any, Erlang.Pattern.Variable group, Erlang.Pattern.Variable or Erlang.Pattern.Any] },
                    Erlang.Pattern.Variable second], Guard: var guard, Body: { } unchanged
                } guarded,
                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable or Erlang.Pattern.Any, _, _] }, _] } computed,
                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable or Erlang.Pattern.Any, _, _] }, _] } direct,
                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom alternate }, _, _] }, _] } list,
                {
                    Patterns: [Erlang.Pattern.Variable or Erlang.Pattern.Any, Erlang.Pattern.Variable final], Guard: null,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom result }, Expr.Variable rest] }
                } last
            ]
                || !HasIndependentInputs(request, out var inputs) || !inputs.Add(answer.Name) || answer.Name != returned.Name
                || !HasIndependentInputs(guarded, out _) || !HasIndependentInputs(last, out _) || rest.Name != final.Name
                || !IsUnaryEntryTest(remote, AutoImportNames.Node, node) || !owner.ResolvesErlangBif(local)
                || !IsNodeDifference(guard, group) || !ReturnsEventState(unchanged, second, result)
                || to.Name != sender.Name || node.Name != key.Name || !MatchesVariables(
                    apply.Arguments,
                    node,
                    values,
                    state
                )
                || !HasOrdinaryClosedTryTarget(apply)
                || ReadNestedEnvelopeEffect(computed, result, false) is not { Bound: true } build
                || ReadNestedEnvelopeEffect(direct, result, false) is not { Construct: null } pass || pass.Width <= build.Width
                || ReadNestedEnvelopeEffect(list, result, true) is not { } fallback)
            {
                return false;
            }

            int retry = Label();
            int inspect = Label();
            int large = Label();
            int small = Label();
            int other = Label();
            int finish = Label();
            EmitTupleArityGuard(0, 3, finish);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 2, 3);
            EmitColumnComparison(2, tag, retry);
            EmitTupleArityGuard(3, 3, retry);
            owner.EmitTuplePart(3, 1, 4);
            EmitColumnComparison(4, action, retry);
            owner.EmitTuplePart(3, 2, 4);
            EmitTupleArityGuard(4, 2, retry);
            owner.EmitTuplePart(4, 0, 5);
            CompareNode(
                5,
                6,
                retry,
                retry
            );
            EmitFrameAllocation(6, 2);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(3, 1);
            owner.EmitTuplePart(4, 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 5);
            var at = EmitBranchCall(apply, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(ack);
            owner.Operand(YRegisterTag, 0);
            EmitSavedRecordField(1, 0, 2);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitArithmeticLine(signal.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            // A failed node/1 guard still admits the later tuple rows.
            // Only a successful comparison can take the remote exit.
            Mark(retry);
            owner.EmitTuplePart(0, 1, 0);
            CompareNode(
                0,
                4,
                inspect,
                finish
            );
            Mark(inspect);
            owner.Op(IsTuple, LabelTag, finish);
            owner.Operand(XRegisterTag, 3);
            CheckArity(other);
            owner.EmitTuplePart(3, 1, 4);
            owner.EmitTupleArityDispatch(
                other,
                [(build.Width, small), (pass.Width, large)],
                register: 4,
                project: () =>
            {
                owner.EmitTuplePart(3, 0, 5);
                owner.EmitTuplePart(3, 2, 6);
            }
            );
            Mark(large);
            CheckTag(pass);
            EmitFrameAllocation(7, 5);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(4, 1);
            SaveOutgoingX(6, 2);
            SaveOutgoingX(0, 3);
            SaveOutgoingX(1, 4);
            var previous = EmitBranchCall(pass.Prefix, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitNested(pass, previous, 1);

            Mark(small);
            CheckTag(build);
            EmitFrameAllocation(7, 4, build.Heap);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(6, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 3);
            for (int i = 1; i < build.Width; i++)
            {
                owner.EmitTuplePart(4, i, i - 1);
            }
            build.Construct!();
            owner.MoveToX0(XRegisterTag, 5);
            previous = EmitBranchCall(build.Prepare, location);
            SaveOutgoingX(0, 0);
            previous = EmitBranchCall(build.Prefix, previous);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(3, 4);
            Consume(build, previous);

            Mark(other);
            EmitColumnComparison(2, alternate, finish);
            CheckArity(finish);
            owner.EmitTuplePart(3, 2, 2);
            owner.EmitNonemptyList(2, finish);
            owner.EmitListParts(
                2,
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            EmitDetailRecordTest(
                4,
                fallback.Width,
                fallback.Tag,
                finish
            );
            EmitFrameAllocation(5, 5);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(1, 4);
            previous = EmitBranchCall(fallback.Prefix, location);
            EmitOwnedRecordHeap(fallback.Heap, 1);
            EmitSavedRecordField(0, 1, 1);
            fallback.Construct!();
            EmitSavedRecordField(3, 0, 2);
            EmitNested(fallback, previous, 3);
            Mark(finish);
            EmitOwnedRecordHeap(3, 2);
            EmitTaggedValue(result, 1, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void CompareNode(
                int source,
                int target,
                int failure,
                int unequal
            )
            {
                EmitUnaryGuardInstruction(AutoImportNames.Node, failure);
                owner.Operand(XRegisterTag, source);
                owner.Operand(XRegisterTag, target);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
                owner.Operand(XRegisterTag, target + 1);
                owner.Op(ExactEqualTest, LabelTag, unequal);
                owner.EmitTypedRegister(target, AtomTypeBits);
                owner.EmitTypedRegister(target + 1, AtomTypeBits);
            }

            void CheckArity(int failure)
            {
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 3);
            }

            void CheckTag(NestedEnvelopeEffect row)
            {
                owner.EmitTuplePart(4, 0, 7);
                EmitColumnComparison(7, row.Tag, other);
            }

            void EmitNested(NestedEnvelopeEffect row, BeamSourceLocation prior, int slot)
            {
                SaveOutgoingX(0, slot);
                EmitRangeTrim(1, 4);
                owner.MoveToX0(XRegisterTag, 2);
                var next = EmitBranchCall(row.Prepare, prior);
                int start = slot == 1 ? 1 : 0;
                ReloadOutgoingY(start, 2);
                ReloadOutgoingY(start + 1, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(3, 4);
                ReloadOutgoingY(slot - 1, 0);
                Consume(row, next);
            }

            void Consume(NestedEnvelopeEffect row, BeamSourceLocation prior)
            {
                EmitRangeTrim(3, 1);
                EmitBranchCall(row.Consume, prior);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(result);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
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
