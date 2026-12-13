using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private HashSet<Atom>? ReadForwardedAtomDomain(FunctionDefinition target, int argument)
        {
            if (!CanUseEntryTypeFacts())
            {
                return null;
            }

            var facts = new HashSet<Atom>();
            var active = new HashSet<(string, int, int)>();

            return Collect(target, argument) && facts.Count > 0 ? facts : null;

            bool Collect(FunctionDefinition function, int index)
            {
                var key = (function.Name, function.Arity, index);
                if (owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure || !active.Add(key))
                {
                    return false;
                }

                bool proven = HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, call) =>
                {
                    if (call.Arguments[index] is Expr.Literal { Value: Atom atom })
                    {
                        facts.Add(atom);

                        return true;
                    }

                    if (call.Arguments[index] is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    foreach (var row in caller.Clauses)
                    {
                        if (!HasUnshadowedInvocation(row, call))
                        {
                            continue;
                        }
                        for (int i = 0; i < row.Patterns.Count; i++)
                        {
                            if (row.Patterns[i] is Erlang.Pattern.Variable parameter && parameter.Name == variable.Name)
                            {
                                // A self edge forwarding the very same parameter
                                // leaves the incoming domain unchanged. At least
                                // one concrete seed is still required above.
                                return caller.Name == function.Name && caller.Arity == function.Arity && i == index
                                    || Collect(caller, i);
                            }
                        }
                    }

                    return false;
                }
                );
                active.Remove(key);

                return proven;
            }
        }

        private bool TryEmitObservedMapAssociation(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable current,
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable map],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call
                        {
                            Arguments: [Expr.Variable next, Expr.Call
                            {
                                DynamicRemote: false, Arguments: [Expr.Variable lookup, Expr.Variable source]
                            } get, Expr.Variable extra]
                        } report,
                        Expr.Map
                        {
                            Base: Expr.Variable input, Fields: [{ Exact: false, Key: Expr.Variable slot, Value: Expr.Variable updated }]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                item,
                current,
                key,
                map
            ) || item.Name != extra.Name || current.Name != next.Name
                || current.Name != updated.Name || key.Name != lookup.Name || key.Name != slot.Name
                || source.Name != map.Name || input.Name != map.Name
                || !(get is { Module: MapModuleNames.Module, Function: MapModuleNames.Get } && owner.CoreMapCallsEnabled
                    || get.Function == AutoImportNames.MapGet && owner.ResolvesErlangBif(get))
                || !TryResolveOrdinaryCallTarget(report, out var module))
            {
                return false;
            }

            bool atomKey = ReadForwardedAtomDomain(function, 2) is not null;
            owner.EmitCallLine(get, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.MapGet, 2));
            if (atomKey)
            {
                owner.EmitTypedRegister(2, AtomTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 2);
            }
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);

            // Success of the lookup proves the immutable input is a map.
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitBranchCall(report with { Module = module }, CallLocation(get, location));
            EmitMapInstruction(
                false,
                0,
                0,
                0,
                1,
                sourceTag: YRegisterTag
            );
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);

            return true;
        }

        private bool TryEmitForwardedTupleUpdate(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c,
                        Erlang.Pattern.Variable key, var last], Body: var body
                }
            ])
            {
                return false;
            }

            if (last is AliasPattern alias && TryReadPatternAlias(alias, out var whole, out var shape) && shape is MapPattern map
                && ReadAtomMapFields(map) is [(var field, var bound)] && DistinctBindings(
                    a,
                    b,
                    c,
                    key,
                    whole,
                    bound
                )
                && body is Expr.Tuple
                {
                    Items: [Expr.Variable result, Expr.Call
                    {
                        Arguments: [Expr.Tuple tuple, Expr.Variable current, Expr.Variable slot, Expr.Variable state]
                    } apply]
                } && result.Name == c.Name && MatchesVariables(
                    tuple.Items,
                    a,
                    b,
                    bound,
                    c
                )
                && current.Name == c.Name && slot.Name == key.Name && state.Name == whole.Name
                && TryResolveOrdinaryCallTarget(apply, out var module))
            {
                int fail = owner.nextLabel - 2;
                EmitMapTypeTest(4, fail);
                EmitKnownMapFields(
                    XRegisterTag,
                    4,
                    fail,
                    (field, XRegisterTag, 5)
                );
                EmitFrameAllocation(6, 1, tuple.Items.Count + 1);
                SaveOutgoingX(2, 0);
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 5);
                owner.Operand(XRegisterTag, 2);
                for (int i = 1; i < apply.Arguments.Count; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i + 1,
                        XRegisterTag,
                        i
                    );
                }
                EmitBranchCall(apply with { Module = module }, location);
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (last is not Erlang.Pattern.Variable carrier || !DistinctBindings(
                a,
                b,
                c,
                key,
                carrier
            )
                || body is not Expr.Call
                {
                    Arguments: [
                        Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable lhs, Expr.Variable rhs, Expr.Variable payload] },
                        Expr.Variable next, Expr.Variable position, Expr.Variable source
                    ]
                } tail || lhs.Name != a.Name || rhs.Name != b.Name || payload.Name != c.Name || next.Name != c.Name
                || position.Name != key.Name || carrier.Name != source.Name
                || !TryResolveOrdinaryCallTarget(tail, out var target)
                || ReadForwardedAtomDomain(function, 3) is not { Count: 1 } atoms)
            {
                return false;
            }

            EmitOwnedRecordHeap(5, 5);
            owner.EmitTupleHeader(XRegisterTag, 4);
            owner.LiteralOperand(prefix.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(atoms.Single(), 2);
            EmitRegisterTailTarget(tail with { Module = target }, tail.Arguments.Count, location);

            return true;
        }

        private bool TryEmitProjectedMapEnvelope(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, MapPattern map],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument, ..] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ready }],
                            Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Map { Base: null } outer] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable failed }
                        ]
                    }
                }
            ] || !DistinctBindings(input, other) || input.Name != argument.Name || other.Name != failed.Name
                || ReadAtomMapFields(map) is not { Length: > 0 } fields || fields.Length + 2 >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(query, out var module))
            {
                return false;
            }

            var slots = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < fields.Length; i++)
            {
                var field = fields[i].Variable;
                if (IsWildcard(field) || field.Name == input.Name || field.Name == other.Name || !slots.TryAdd(field.Name, i))
                {
                    return false;
                }
            }
            var moves = new List<(int Destination, int Source)>();
            for (int i = 1; i < query.Arguments.Count; i++)
            {
                if (query.Arguments[i] is not Expr.Variable value || !slots.TryGetValue(value.Name, out int slot))
                {
                    return false;
                }
                if (i != slot + 2)
                {
                    moves.Add((i, slot + 2));
                }
            }

            var envelope = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            var projected = new SortedDictionary<Atom, int>(MapKeyOrder);
            foreach (var field in outer.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } })
                {
                    return false;
                }

                if (field.Value is Expr.Map { Base: null, Fields.Count: > 0 } inner)
                {
                    if (projected.Count != 0 || !envelope.TryAdd(key, null))
                    {
                        return false;
                    }

                    foreach (var part in inner.Fields)
                    {
                        if (part is not { Exact: false, Key: Expr.Literal { Value: Atom name }, Value: Expr.Variable variable }
                            || !slots.TryGetValue(variable.Name, out int index) || !projected.TryAdd(name, index))
                        {
                            return false;
                        }
                    }
                }
                else if (!AttributeLiteral.TryNormalizeConstant(field.Value, out var constant) || !envelope.TryAdd(key, constant))
                {
                    return false;
                }
            }
            if (projected.Count == 0 || query.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int rejected = Label();
            EmitMapTypeTest(1, fail);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                fail,
                fields.Select((pair, i) => (pair.Key, XRegisterTag, i + 2)).ToArray()
            );
            EmitFrameAllocation(fields.Length + 2, fields.Length);
            for (int i = 0; i < fields.Length; i++)
            {
                SaveOutgoingX(i + 2, i);
            }
            owner.EmitOrderedTailMoves(moves, []);
            EmitBranchCall(query with { Module = module }, location);
            owner.EmitAtomTest(0, ready.Name, rejected);
            EmitMapInstruction(
                false,
                0,
                null,
                0,
                projected.Count
            );
            foreach (var (name, slot) in projected)
            {
                owner.LiteralOperand(name);
                owner.Operand(YRegisterTag, slot);
            }
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                envelope.Count
            );
            foreach (var (key, value) in envelope)
            {
                owner.LiteralOperand(key);
                if (value is not null)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(fields.Length);
            Mark(rejected);
            owner.EmitFrameReturn(fields.Length);

            return true;
        }

        private sealed record NestedDispatch(
            Atom Outer,
            Atom? Tag,
            Atom? AtomValue,
            Term Key,
            Expr.Call Target
        );

        private static NestedDispatch? ReadNestedDispatch(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable name, Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable field, AliasPattern alias
                        ]
                    }, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable first, Expr.Variable second, Expr.Variable third, Expr.Literal key, Expr.Variable last
                        ]
                    } call
                } || !TryReadPatternAlias(alias, out var whole, out var pattern)
                || !DistinctBindings(
                    name,
                    field,
                    state,
                    whole
                )
                || !IsWildcard(ignored) && !DistinctBindings(
                    name,
                    field,
                    state,
                    whole,
                    ignored
                )
                || first.Name != name.Name || second.Name != field.Name || third.Name != whole.Name || last.Name != state.Name)
            {
                return null;
            }

            if (pattern is Erlang.Pattern.Literal { Value: Atom atom })
            {
                return new(
                    tag,
                    null,
                    atom,
                    key.Value,
                    call
                );
            }
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom label }, Erlang.Pattern.Variable payload] }
                || !IsWildcard(payload) && (!DistinctBindings(
                    name,
                    field,
                    state,
                    whole,
                    payload
                ) || ignored.Name == payload.Name))
            {
                return null;
            }

            return new(
                tag,
                label,
                null,
                key.Value,
                call
            );
        }

        private bool TryEmitNestedTagDispatch(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [_, _, Erlang.Pattern.Variable last], Body: Expr.Variable keep
                } fallback || !HasUnconditionalParameters(fallback) || IsWildcard(last) || keep.Name != last.Name)
            {
                return false;
            }

            var rows = function.Clauses.SkipLast(1).Select(ReadNestedDispatch).ToArray();
            if (rows[0] is not { } first || !entries.ContainsKey((first.Target.Function, 5))
                || rows.Any(row => row is null || row.Target.Function != first.Target.Function
                    || !row.Key.Equals(first.Key) || !row.Outer.Equals(first.Outer))
                || rows.Where(row => row!.AtomValue is not null).ToArray() is not [{ AtomValue: { } atom }])
            {
                return false;
            }

            var tags = rows.OfType<NestedDispatch>().Select(row => row.Tag).OfType<Atom>().OrderBy(key => key, AtomDispatchOrder).ToArray();
            if (tags.Length < 2 || tags.Distinct().Count() != tags.Length)
            {
                return false;
            }

            int accepted = Label();
            int scalar = Label();
            int fail = Label();
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                1,
                first.Outer,
                4
            );
            owner.EmitTuplePart(1, 2, 3);
            owner.EmitTuplePart(1, 3, 1);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, fail);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 0, 4);
            EmitAtomMatrixSelection(4, fail, tags.Select(key => (key, accepted)));
            Mark(accepted);
            Forward(null);
            Mark(scalar);
            owner.EmitAtomTest(1, atom.Name, fail);
            Forward(atom);
            Mark(fail);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            void Forward(Atom? value)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    4
                );
                if (value is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                }
                else
                {
                    owner.EmitConstant(value, 2);
                }
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(first.Key, 3);
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 5);
                owner.Operand(LabelTag, entries[(first.Target.Function, 5)]);
            }
        }
    }
}
