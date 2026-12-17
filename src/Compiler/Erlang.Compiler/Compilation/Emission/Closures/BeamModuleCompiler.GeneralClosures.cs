using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // As with projection helpers, a non-escaping direct lambda has a local
    // definition and an entry label, but no make_fun or FunT slot.
    private readonly Dictionary<int, List<Action>> directLambdaBodies = [];

    private void EmitDirectLambdaBodies(int boundary)
    {
        if (!directLambdaBodies.Remove(boundary, out var bodies))
        {
            return;
        }

        for (int index = bodies.Count - 1; index >= 0; index--)
        {
            bodies[index]();
        }
    }

    private sealed partial class GeneralEmitter
    {
        // Share the type and arity tests of the key column. A shape mismatch
        // reaches the default row, while only an unknown key needs the call.
        private bool TryEmitExclusionFold(FunctionDefinition function)
        {
            if (recursiveClosure is not (null or { SelfName: null, CaptureCount: 0 })
                || function.Clauses is not [_, _, _, ..,
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.KeyMember, DynamicRemote: false,
                            Arguments: [Expr.Variable needle, Expr.Literal { Value: Integer position }, Expr.Variable items]
                        } member
                    } choose
                },
                { Guard: null, Patterns: [var ignored, Pattern.Variable fallback], Body: Expr.Variable original }]
                || !IsWildcard(ignored) || IsWildcard(fallback) || original.Name != fallback.Name
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable key, var unused] }
                || !IsWildcard(unused) || !DistinctBindings(whole, key, state)
                || needle.Name != key.Name || items.Name != state.Name
                || !ReadBooleanBranches(choose, out var whenFound, out var whenMissing)
                || whenFound is not Expr.Variable kept || kept.Name != state.Name
                || whenMissing is not Expr.List { Items: [Expr.Variable add], Tail: Expr.Variable rest }
                || add.Name != whole.Name || rest.Name != state.Name)
            {
                return false;
            }

            var excluded = new SortedSet<Atom>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var row in function.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var skip] },
                            Pattern.Variable acc], Body: Expr.Variable result
                    }
                    || !IsWildcard(skip) || IsWildcard(acc) || result.Name != acc.Name || !excluded.Add(tag))
                {
                    return false;
                }
            }

            int check = Label();
            int prepend = Label();
            int unchanged = Label();
            EmitTupleArityGuard(0, 2, unchanged);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitMembershipSelect(2, check, excluded.Select(tag => ((Term)tag, unchanged)));

            Mark(check);
            EmitFrameAllocation(3, 2);
            int tupleSlot = recursiveClosure is null ? 1 : 0;
            int stateSlot = 1 - tupleSlot;
            SaveOutgoingX(tupleSlot, 0);
            SaveOutgoingX(stateSlot, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(position, 1);
            EmitBranchCall(member, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, prepend);
            ReloadOutgoingY(stateSlot, 0);
            owner.EmitFrameReturn(2);

            Mark(prepend);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.instructions.WriteByte(PutList);
            owner.Operand(YRegisterTag, tupleSlot);
            owner.Operand(YRegisterTag, stateSlot);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            Mark(unchanged);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // As in beam_core_to_ssa, group tuple rows before testing a
        // disjoint atom. Keep the scrutinee until all shape tests succeed.
        private bool TryEmitSharedLookupReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable value, Pattern.Variable list],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable k, Expr.Literal position, Expr.Variable items] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                                Right: Expr.List { Tail: null, Items: [Expr.Tuple added] }
                            } append
                        },
                        {
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom tag },
                            Pattern.Tuple { Items: [var ignored, Pattern.Variable old] }]
                            }],
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable previous, Right: Expr.Variable expected },
                            Body: Expr.Variable original
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom other },
                            Pattern.Tuple { Items: [var first, var second] }]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Variable k2, Expr.Literal index, Expr.Variable rest, Expr.Tuple replacement] } replace
                        }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    value,
                    list,
                    old
                ) || !IsEffectWildcard(ignored)
                || !IsEffectWildcard(first) || !IsEffectWildcard(second) || tag.Name != other.Name
                || k.Name != key.Name || k2.Name != key.Name || items.Name != list.Name || rest.Name != list.Name
                || original.Name != list.Name || prefix.Name != list.Name || previous.Name != old.Name || expected.Name != value.Name
                || !MatchesVariables(added.Items, key, value) || !MatchesVariables(replacement.Items, key, value)
                || !BindActionCall(ref lookup) || lookup.Module is null || !BindActionCall(ref replace) || replace.Module is null)
            {
                return false;
            }

            int update = Label();
            int notTuple = Label();
            int fail = Label();
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(position.Value, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(IsTuple, LabelTag, notTuple);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, fail);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, fail);

            // The second row is unconditional, so X0 is dead on either
            // outcome of the equality test and can hold the inner field.
            owner.EmitTuplePart(1, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, update);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);

            Mark(update);
            EmitOwnedRecordHeap(3, 0);
            EmitPair(3);
            owner.EmitConstant(index.Value, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 0);
            owner.EmitCallLine(replace, at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(replace.Module, replace.Function, 4));
            owner.Operand(BeamWire.UnsignedTag, 3);

            Mark(notTuple);
            owner.EmitAtomTest(0, missing.Name, fail);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            EmitPair(0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            ReloadOutgoingY(0, 0);
            var end = at;
            owner.EmitArithmeticLine(append.SourceLine, ref end);
            EmitAppendTail(3);

            Mark(fail);
            owner.EmitLine(at);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;

            void EmitPair(int destination)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, destination);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
            }
        }

        // Delay the second projection until the guard commits to the row.
        // On failure both arguments are still in their entry registers.
        private bool TryEmitGuardedPairFold(FunctionDefinition function)
        {
            if (recursiveClosure is not (null or { SelfName: null, CaptureCount: 0 })
                || function.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }, Pattern.Variable state],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom skip }
                    }, Body: Expr.Call tail
                },
                {
                    Patterns: [Pattern.Variable item, Pattern.Variable acc], Guard: { } guard,
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                        Right: Expr.List { Tail: null, Items: [Expr.Variable next] }
                    } append
                },
                {
                    Guard: null, Patterns: [Pattern.Variable bad, var unused],
                    Body: Expr.Call { Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [var reason] } error
                }]
                || !DistinctBindings(key, value, state) || !DistinctBindings(item, acc) || IsWildcard(bad)
                || !(IsEffectWildcard(unused) || unused is Pattern.Variable ignored && ignored.Name != bad.Name)
                || tested.Name != key.Name || !MatchesVariables(
                    tail.Arguments,
                    key,
                    value,
                    state
                ) || !BindActionCall(ref tail)
                || prefix.Name != acc.Name || next.Name != item.Name || !owner.ResolvesErlangBif(error))
            {
                return false;
            }

            var excluded = new SortedSet<Atom>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var test in PredicateConjuncts(guard))
            {
                if (test is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable input, Right: Expr.Literal { Value: Atom atom }
                    }
                    || input.Name != item.Name || !excluded.Add(atom))
                {
                    return false;
                }
            }

            var tags = new Stack<Atom>();
            while (reason is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var nested] })
            {
                tags.Push(tag);
                reason = nested;
            }

            if (excluded.Count < 2 || reason is not Expr.List { Tail: null, Items: [Expr.Variable rejected] } || rejected.Name != bad.Name)
            {
                return false;
            }

            int miss = Label();
            int reject = Label();
            int extend = Label();
            EmitTupleArityGuard(0, 2, miss);
            owner.EmitTuplePart(0, 0, 2);
            owner.Op(ExactNotEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(skip);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitOrderedTailMoves([(0, 2), (1, 0), (2, 1)], []);
            EmitPreparedTail(tail, location);

            Mark(miss);
            owner.EmitMembershipSelect(0, extend, excluded.Select(atom => ((Term)atom, reject)));
            Mark(reject);
            EmitOwnedRecordHeap(ConsHeapWords + 3 * tags.Count, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            foreach (var wrapper in tags)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(wrapper);
                owner.Operand(XRegisterTag, 0);
            }

            EmitPreparedTail(error with { Module = ErlangModuleNames.Module }, location);
            Mark(extend);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            var previous = location;
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));

            return true;
        }

        private sealed record StackRelay(
            Atom Kind,
            Atom ReasonTag,
            Term Replacement,
            Expr.Call Lookup,
            Atom FoundTag,
            Term Default,
            Term Property,
            Term Value,
            Term Option,
            Expr.Call RaiseError,
            Expr.Call Fallback
        );

        private StackRelay? ReadStackRelay(Clause handler, Pattern.Variable[] inputs)
        {
            if (handler is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom kind }, Pattern.Variable reason, Pattern.Variable trace]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable arguments,
                            Value: Expr.List { Tail: null } list
                        },
                            Expr.Case
                        {
                            Value: Expr.Tuple actual,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Variable original, Pattern.Variable saved, Pattern.List
                                    {
                                        Items: [Pattern.Tuple { Items: [var a, var b, var c, Pattern.Variable extra] }],
                                        Tail: { } rest
                                    }]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match { Pattern: Pattern.Variable converted, Value: Expr.Case conversion },
                                                Expr.Match { Pattern: Pattern.Variable options, Value: Expr.Case lookup },
                                                Expr.Call
                                    {
                                        DynamicRemote: false, Module: ErlangModuleNames.Module, Function: AutoImportNames.Error,
                                        Arguments: [Expr.Variable target, Expr.Variable args, Expr.List
                                        {
                                            Tail: null, Items: [Expr.Tuple
                                            {
                                                Items: [Expr.Literal option, Expr.Map
                                                {
                                                    Base: Expr.Variable map,
                                                    Fields: [{ Exact: false, Key: Expr.Literal property, Value: Expr.Literal value }]
                                                }]
                                            }]
                                        }]
                                    } raise
                                            ]
                                }
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Call { Module: null, DynamicRemote: false } fallback }
                                ]
                        }
                        ]
                    }
                }
                || !DistinctBindings([.. inputs, reason, trace, arguments, original, saved, extra, converted, options])
                || !MatchesVariables(list.Items, inputs)
                || !MatchesVariables(
                    actual.Items,
                    reason,
                    arguments,
                    trace
                )
                || !MatchesVariables(
                    fallback.Arguments,
                    reason,
                    arguments,
                    trace
                )
                || !entries.ContainsKey((fallback.Function, 3))
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(rest)
                || !IsEffectWildcard(a) || !IsEffectWildcard(b) || !IsEffectWildcard(c)
                || target.Name != converted.Name || args.Name != saved.Name || map.Name != options.Name
                || conversion is not
                {
                    Value: Expr.Variable tested, Clauses: [
                    { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var detail] }], Body: Expr.Literal replacement },
                    { Guard: null, Patterns: [var other], Body: Expr.Variable unchanged }]
                }
                || !IsEffectWildcard(detail) || !IsEffectWildcard(other) || tested.Name != original.Name || unchanged.Name != original.Name
                || lookup is not
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.KeyFind,
                        Arguments: [Expr.Literal, Expr.Literal { Value: Integer position }, Expr.Variable metadata]
                    } find,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, Pattern.Variable item] }],
                        Body: Expr.Variable result
                    },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var missing }]
                }
                || metadata.Name != extra.Name || position.Value <= 0 || item.Name != result.Name
                || !DistinctBindings([.. inputs, reason, trace, arguments, original, saved, extra, converted, options, item])
                || !TryFoldSourceConstant(missing, out var empty))
            {
                return null;
            }

            return new(
                kind,
                tag,
                replacement.Value,
                find,
                found,
                empty,
                property.Value,
                value.Value,
                option.Value,
                raise,
                fallback
            );
        }

        private void EmitStackRelay(StackRelay relay, int arity, Action cold)
        {
            int propagate = Label();
            int fallback = Label();
            int keep = Label();
            int missing = Label();
            int update = Label();
            int badMap = Label();
            int mismatch = Label();
            int frame = arity + 1;
            int args = arity - 1;

            // try_case retires the tag. The saved inputs are dead once the argument list is built.
            SaveOutgoingX(1, arity);
            owner.EmitAtomTest(
                0,
                relay.Kind.Name,
                propagate,
                AtomTypeBits
            );
            EmitOwnedRecordHeap(ConsHeapWords * arity, 3);
            for (int i = 0; i < arity; i++)
            {
                owner.Op(PutList, YRegisterTag, i);
                if (i == 0)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
                owner.Operand(i == args ? YRegisterTag : XRegisterTag, i == args ? args : 0);
            }

            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            owner.EmitNonemptyList(0, fallback);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitTupleArityGuard(1, 4, fallback);
            owner.EmitRecordTest(
                keep,
                YRegisterTag,
                arity,
                relay.ReasonTag,
                2
            );
            owner.EmitConstant(relay.Replacement, arity, YRegisterTag);
            Mark(keep);
            owner.EmitTuplePart(1, 3, 2);
            owner.EmitConstant(relay.Lookup.Arguments[1], 1);
            EmitFrameInitialization(0, args);
            owner.EmitConstant(relay.Lookup.Arguments[0], 0);
            var at = EmitBranchCall(relay.Lookup, location);

            // keyfind returns false or a tuple. Even a matching key need not have the requested arity.
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitRelayPair(relay.FoundTag, mismatch);
            owner.Op(Jump, LabelTag, update);
            Mark(missing);
            owner.EmitConstant(relay.Default, 0);
            Mark(update);
            owner.Op(IsMap, LabelTag, badMap);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(relay.Property);
            owner.LiteralOperand(relay.Value);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(relay.Option);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            ReloadOutgoingY(args, 1);
            ReloadOutgoingY(arity, 0);
            EmitRetiredBranch(relay.RaiseError, frame, at);

            Mark(badMap);
            EmitBadMapTuple(0);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);
            Mark(fallback);
            ReloadOutgoingY(args, 1);
            owner.Op(Move, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(arity, 0);
            EmitRetiredBranch(relay.Fallback, frame, at);
            EmitPropagatedCatch(propagate);
            cold();
            Mark(mismatch);
            EmitCaseEnd(at);
        }

        private void EmitRelayPair(Atom pair, int mismatch)
        {
            owner.Op(IsTaggedTuple, LabelTag, mismatch);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(pair);
            owner.EmitTuplePart(0, 1, 0);
        }

        private sealed record RelaySelection(Expr.Case Decision, byte Test, List<(Atom Key, Atom? Value)> Rows);

        private RelaySelection? ReadRelaySelection(Expr.Case decision, Pattern.Variable input)
        {
            if (decision is not
                {
                    Value: Expr.Variable value, Clauses: [
                    {
                        Patterns: [var ignored],
                        Guard: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.IsPid or AutoImportNames.IsPort,
                            Arguments: [Expr.Variable checkedValue]
                        } guard,
                        Body: Expr.Variable result
                    }, ..]
                }
                || !IsEffectWildcard(ignored) || !owner.ResolvesErlangBif(guard)
                || value.Name != input.Name || checkedValue.Name != input.Name || result.Name != input.Name)
            {
                return null;
            }

            List<(Atom Key, Atom? Value)> rows = [];
            foreach (var clause in decision.Clauses.Skip(1))
            {
                if (clause is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] }
                    || rows.Any(row => row.Key.Name == key.Name))
                {
                    return null;
                }

                if (clause.Body is Expr.Variable original && original.Name == input.Name)
                {
                    rows.Add((key, null));
                }
                else if (clause.Body is Expr.Literal { Value: Atom replacement })
                {
                    rows.Add((key, replacement));
                }
                else
                {
                    return null;
                }
            }

            return rows.Count < 2 ? null : new(decision, guard.Function == AutoImportNames.IsPid ? IsPid : IsPort, rows);
        }

        private Action EmitRelaySelection(RelaySelection selection, int slot)
        {
            int atoms = Label();
            int done = Label();
            int fail = Label();
            owner.Op(selection.Test, LabelTag, atoms);
            owner.Operand(YRegisterTag, slot);
            ReloadOutgoingY(slot, 1);
            owner.Op(Jump, LabelTag, done);
            Mark(atoms);

            var groups = selection.Rows.OrderBy(row => row.Key, AtomDispatchOrder)
                .GroupBy(row => row.Value).Select(group => (Rows: group, Entry: Label())).ToArray();
            owner.Op(SelectValue, YRegisterTag, slot);
            owner.EmitMembershipSelectTable(
                fail,
                groups.SelectMany(group => group.Rows.Select(row => (row.Key, group.Entry)))
                .OrderBy(row => row.Key, AtomDispatchOrder).Select(row => ((Term)row.Key, row.Entry)).ToArray()
            );
            foreach (var (rows, entry) in groups.Reverse())
            {
                Mark(entry);
                if (rows.Key is { } atom)
                {
                    owner.EmitConstant(atom, 1);
                }
                else
                {
                    ReloadOutgoingY(slot, 1);
                }

                if (entry != groups[0].Entry)
                {
                    owner.Op(Jump, LabelTag, done);
                }
            }
            Mark(done);

            return () =>
            {
                Mark(fail);
                if (CaseSourceLocation(selection.Decision) is { } at)
                {
                    owner.EmitLine(at);
                }
                owner.Op(CaseEnd, YRegisterTag, slot);
            };
        }

        private bool TryEmitStackRelay(FunctionDefinition function)
        {
            if (function.Arity == 0 || function.Clauses.Count is < 1 or > 2
                || function.Clauses[^1] is not { Guard: null, Patterns: var patterns, Body: var body }
                || patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var inputs = patterns.Cast<Pattern.Variable>().ToArray();
            int arity = inputs.Length;
            Expr.Call? prefix = null;
            if (body is Expr.Sequence { Items: [Expr.Call { Arguments: [Expr.Literal, Expr.Variable last] } setup, var tail] })
            {
                if (last.Name != inputs[^1].Name || !BindActionCall(ref setup))
                {
                    return false;
                }

                prefix = setup;
                body = tail;
            }

            if (body is not Expr.Try { After: null, Catches: [var handler], Body: var inner } attempt
                || ReadStackRelay(handler, inputs) is not { } relay)
            {
                return false;
            }

            RelaySelection? selection = null;
            var forwarded = inputs.ToArray();
            if (inner is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Case decision }, var action] })
            {
                if (prefix is null || arity < 2 || !DistinctBindings([.. inputs, bound])
                    || ReadRelaySelection(decision, inputs[1]) is not { } plan)
                {
                    return false;
                }

                forwarded[1] = bound;
                selection = plan;
                inner = action;
            }

            if (inner is not Expr.Call target || !BindActionCall(ref target))
            {
                return false;
            }

            bool direct = MatchesVariables(target.Arguments, forwarded);
            bool insert = prefix is not null && selection is null && arity == 3
                && target.Arguments is [var first, Expr.Literal, var second, var third]
                && MatchesVariables([first, second, third], inputs);
            Action? enter = null;
            Action? result = null;
            Action cold = () => { };
            int frame = arity + 1;
            if (function.Clauses.Count == 2)
            {
                if (arity != 1 || prefix is not null
                    || function.Clauses[0] is not
                    {
                        Patterns: [Pattern.Literal { Value: Atom special }], Guard: null,
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom pair }, Pattern.Variable named] },
                                Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal, Expr.Literal] } initial
                            },
                                Expr.Variable returned]
                        }
                    }
                    || !BindActionCall(ref initial) || named.Name != returned.Name || !DistinctBindings(named)
                    || target.Arguments is not [Expr.Literal, Expr.Variable input, Expr.Literal] || input.Name != inputs[0].Name
                    || attempt.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable part] }],
                        Body: Expr.Variable extracted
                    },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom none }], Body: Expr.Literal { Value: Atom answer } }]
                    || !DistinctBindings(inputs[0], part) || part.Name != extracted.Name || none.Name != answer.Name)
                {
                    return false;
                }

                int normal = Label();
                int badMatch = Label();
                int atom = Label();
                int badResult = Label();
                enter = () =>
                {
                    owner.EmitAtomTest(0, special.Name, normal);
                    EmitFrameAllocation(0, 0);
                    owner.EmitConstant(initial.Arguments[1], 1);
                    owner.EmitConstant(initial.Arguments[2], 2);
                    owner.EmitConstant(initial.Arguments[0], 0);
                    EmitBranchCall(initial, location);
                    owner.EmitRecordTest(
                        badMatch,
                        XRegisterTag,
                        0,
                        pair,
                        2
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitFrameReturn(0);
                    Mark(normal);
                };
                result = () =>
                {
                    owner.Op(IsTuple, LabelTag, atom);
                    owner.Operand(XRegisterTag, 0);
                    EmitRelayPair(key, badResult);
                    owner.EmitFrameReturn(frame);
                    Mark(atom);
                    owner.EmitAtomTest(0, none.Name, badResult);
                    owner.EmitFrameReturn(frame);
                };
                cold = () =>
                {
                    Mark(badMatch);
                    owner.EmitLine(CallLocation(initial, location));
                    owner.Op(BadMatch, XRegisterTag, 0);
                    Mark(badResult);
                    owner.EmitLine(CallLocation(target, location));
                    owner.Op(TryCaseEnd, XRegisterTag, 0);
                };
            }
            else if ((!direct && !insert) || attempt.Clauses.Count != 0
                && (attempt.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable returned], Body: Expr.Variable identity }]
                    || identity.Name != returned.Name || !DistinctBindings([.. forwarded, returned]) || inputs.Any(v => v.Name == returned.Name)))
            {
                return false;
            }

            enter?.Invoke();
            EmitFrameAllocation(arity, frame);
            if (prefix is not null)
            {
                EmitFrameInitialization(arity, frame);
            }
            for (int i = 0; i < arity; i++)
            {
                SaveOutgoingX(arity - 1 - i, i);
            }

            var previous = location;
            if (prefix is not null)
            {
                if (arity != 2)
                {
                    owner.Op(Move, XRegisterTag, arity - 1);
                    owner.Operand(XRegisterTag, 1);
                }
                owner.EmitConstant(prefix.Arguments[0], 0);
                previous = EmitBranchCall(prefix, previous);
            }

            int caught = Label();
            owner.Op(TryEnter, YRegisterTag, arity);
            owner.Operand(LabelTag, caught);
            if (selection is not null)
            {
                cold = EmitRelaySelection(selection, arity - 2);
            }

            if (insert)
            {
                ReloadOutgoingY(1, 2);
                owner.EmitConstant(target.Arguments[1], 1);
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(2, 0);
            }
            else if (prefix is not null)
            {
                for (int i = arity - 1; i >= 0; i--)
                {
                    if (selection is null || i != 1)
                    {
                        ReloadOutgoingY(arity - 1 - i, i);
                    }
                }
            }
            else if (result is not null)
            {
                owner.Op(Move, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitConstant(target.Arguments[2], 2);
                owner.EmitConstant(target.Arguments[0], 0);
            }
            EmitBranchCall(target, previous);
            if (result is null)
            {
                EmitNormalTryReturn(arity, frame, caught);
            }
            else
            {
                owner.Op(TryEnd, YRegisterTag, arity);
                result();
                Mark(caught);
                owner.Op(TryCase, YRegisterTag, arity);
            }
            EmitStackRelay(relay, arity, cold);

            return true;
        }

        private bool TryEmitKeyedModuleLoop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable key, Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable matched, Pattern.Variable module, Pattern.Variable payload] }],
                        Tail: Pattern.Variable rest
                    }],
                    Guard: Expr.Call { DynamicRemote: false, Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable atom] } guard,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable subject] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom method }, Expr.List
                                {
                                    Tail: null,
                                    Items: [Expr.Literal eventName, Expr.Call
                                    {
                                        DynamicRemote: false, Function: AutoImportNames.Self, Arguments: []
                                    } self, Expr.Variable argument]
                                }]
                            } apply
                        },
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call { Module: null, DynamicRemote: false } advance
                        }]
                    } decision
                },
                {
                    Guard: null,
                    Patterns: [Pattern.Variable other, Pattern.List { Items: [var ignored], Tail: Pattern.Variable tail }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                },
                { Guard: null, Patterns: [var first, var second], Body: Expr.Literal result }]
                || !IsEffectWildcard(ignored) || !IsEffectWildcard(first) || !IsEffectWildcard(second)
                || !DistinctBindings(
                    key,
                    module,
                    payload,
                    rest
                )
                || !DistinctBindings(other, tail) || matched.Name != key.Name || atom.Name != module.Name
                || subject.Name != module.Name || receiver.Name != module.Name || argument.Name != payload.Name
                || advance.Function != function.Name || skip.Function != function.Name
                || !MatchesVariables(advance.Arguments, key, rest) || !MatchesVariables(skip.Arguments, other, tail)
                || !owner.ResolvesErlangBif(guard) || !owner.ResolvesErlangBif(self) || !IsDirectExternal(query))
            {
                return false;
            }

            // Only the two proven back edges forward the key. An escaping entry needs the exact comparison.
            HashSet<Atom> seeds = [];
            bool known = HasOnlyLocalCalls(
                function,
                2,
                (_, call) =>
                {
                    if (ReferenceEquals(call, advance) || ReferenceEquals(call, skip))
                    {
                        return true;
                    }

                    if (call.Arguments[0] is not Expr.Literal { Value: Atom seed })
                    {
                        return false;
                    }

                    seeds.Add(seed);

                    return true;
                }
            ) && seeds.Count != 0;
            Atom? singleton = known && seeds.Count == 1 ? seeds.Single() : null;
            int frame = singleton is null ? 4 : 3;
            int done = Label();
            int next = Label();
            int resume = Label();
            int invoke = Label();
            int failure = Label();
            int entry = entries[(function.Name, function.Arity)];

            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            if (singleton is not null)
            {
                owner.EmitRecordTest(
                    next,
                    XRegisterTag,
                    2,
                    singleton,
                    3
                );
            }
            else
            {
                EmitTupleArityGuard(2, 3, next);
                owner.EmitTuplePart(2, 0, 3);
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 3);
                if (known)
                {
                    owner.EmitTypedRegister(0, AtomTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }

            owner.EmitTuplePart(2, 1, 3);
            owner.Op(IsAtom, LabelTag, next);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, frame);
            for (int i = 0; i < frame; i++)
            {
                SaveOutgoingX(3 - i, i);
            }
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(query, location);
            EmitBooleanSelector(resume, invoke, failure);
            ReloadOutgoingY(2, 1);
            if (singleton is null)
            {
                ReloadOutgoingY(3, 0);
            }
            else
            {
                owner.EmitConstant(singleton, 0);
            }
            EmitTailLocal(entry, 2, frame);

            // The payload is dead on the recursive path. Keep its tuple until the dynamic apply.
            Mark(invoke);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(
                1,
                2,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(0, 3);
            owner.EmitConstant(method, 4);
            owner.EmitConstant(eventName.Value, 0);
            owner.EmitCallLine(apply, at);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, frame);
            Mark(next);
            EmitTailLocal(entry, 2, null);
            Mark(done);
            owner.EmitConstant(result.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitClosedCallbackDefaults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is null && (TryEmitStackRelay(function)
                || function.Arity == 2 && TryEmitKeyedModuleLoop(function)))
            {
                return true;
            }

            if (function.Arity == 2 && (TryEmitGuardedPairFold(function) || TryEmitExclusionFold(function))
                || function.Arity == 3 && recursiveClosure is null && TryEmitSharedLookupReplacement(function))
            {
                return true;
            }

            if (recursiveClosure is { GuardFailure: not null, SelfName: null, CaptureCount: 1 })
            {
                return TryEmitGuardedPairDefaults(function);
            }

            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable saved, Value: Expr.Call first },
                    Expr.Match { Pattern: Pattern.Variable constant, Value: var literal },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable values, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Fun { SelfName: null, Clauses.Count: > 0 } callback, Expr.Call source]
                            } map
                        },
                    Expr.Call { Arguments: [var tag, Expr.Tuple { Items: [Expr.FunctionReference reference, Expr.Variable data] }] } consume]
                    }
                }]
                || !DistinctBindings(saved, constant, values) || values.Name != data.Name
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !AttributeLiteral.TryNormalizeConstant(literal, out Term fixedValue)
                || !AttributeLiteral.TryNormalizeConstant(tag, out Term marker)
                || new[] { first, source, map, consume }.Any(c => !TryResolveOrdinaryCallTarget(c, out _))
                || first.Arguments.Concat(source.Arguments).Any(arg => !AttributeLiteral.TryNormalizeConstant(arg, out _)))
            {
                return false;
            }

            // A literal may cross a fun boundary only if no arm shadows its
            // name. Do not rewrite nested scopes or match/guard uses here.
            var clauses = new List<Clause>();
            foreach (var row in callback.Clauses)
            {
                if (row.Patterns.Any(p => p is not (Erlang.Pattern.Variable or Erlang.Pattern.Tuple))
                    || row.Patterns.SelectMany(Semantics.Variables).Any(v => v == constant.Name || v == saved.Name)
                    || row.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any()
                    || row.Guard is not null && LocalFunctionEntries.Walk(row.Guard).OfType<Expr.Variable>().Any(v => v.Name == constant.Name)
                    || LocalFunctionEntries.Walk(row.Body).Any(e => e is not (Expr.Tuple or Expr.Literal or Expr.Variable)))
                {
                    return false;
                }

                clauses.Add(row with
                {
                    Body = BeamTargetedInlining.Rewrite(row.Body, expression =>
                    expression is Expr.Variable use && use.Name == constant.Name ? new Expr.Literal(fixedValue) : expression)
                });
            }

            var reduced = callback with { Clauses = clauses };
            var scope = new Dictionary<string, Term> { [saved.Name] = Nil.Value, [constant.Name] = fixedValue };
            if (!ClosureCaptures.Capture(reduced, scope).Keys.ToHashSet().SetEquals([saved.Name]))
            {
                return false;
            }

            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            var at = Invoke(first, location);
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [saved.Name] = 0 };
            owner.EmitClosureAllocation(1, 1, 1);
            EmitGeneralClosure(
                reduced,
                heapChecked: true,
                destination: 0,
                x0Capture: saved.Name,
                destinationTag: YRegisterTag
            );
            entryCaptureOrder = previous;
            at = Invoke(source, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            at = EmitBranchCall(map, at);
            owner.EmitClosureAllocation(3, 1, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(marker, 0);
            EmitBranchTail(consume, 0, at);

            return true;

            BeamSourceLocation Invoke(Expr.Call call, BeamSourceLocation last)
            {
                for (int i = 1; i <= call.Arguments.Count; i++)
                {
                    int register = i % call.Arguments.Count;
                    AttributeLiteral.TryNormalizeConstant(call.Arguments[register], out Term value);
                    owner.EmitConstant(value, register);
                }

                return EmitBranchCall(call, last);
            }
        }

        private sealed record GuardedPairDefault(int Width, Atom[] Alternatives, Action Emit);

        private GuardedPairDefault? ReadGuardedPairDefault(Clause row)
        {
            if (row is not
                {
                    Patterns: [var pattern, Pattern.Variable capture], Guard: { } guard,
                    Body: Expr.Tuple { Items: [Expr.Variable key, Expr.Tuple { Items: [var first, var second] }] }
                })
            {
                return null;
            }

            IReadOnlyList<Pattern> fields = pattern is Pattern.Tuple tuple ? tuple.Items : [pattern];
            if (fields.Count is < 1 or > 3 || fields.Count == 1 && pattern is not Erlang.Pattern.Variable
                || fields.Any(p => p is not Erlang.Pattern.Variable) || !DistinctBindings([capture, .. fields.Cast<Pattern.Variable>()]))
            {
                return null;
            }

            var names = fields.Cast<Pattern.Variable>().Select(v => v.Name).ToArray();
            int start = fields.Count switch
            {
                1 => 0,
                2 => 2,
                _ => 1
            };
            var checks = Flatten(guard, ErlangOperators.AndAlso).ToArray();
            if (checks.Length != names.Length || names[0] != key.Name)
            {
                return null;
            }

            var alternatives = new SortedSet<Atom>(MapKeyOrder);
            for (int i = 0; i < names.Length; i++)
            {
                if (checks[i] is Expr.Call call && IsTypeCheck(call, AutoImportNames.IsAtom, names[i]))
                {
                    continue;
                }

                if (i == 0 || i != names.Length - 1)
                {
                    return null;
                }

                foreach (var item in Flatten(checks[i], ErlangOperators.OrElse))
                {
                    if (item is not Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable name, Right: Expr.Literal { Value: Atom tag }
                        }
                        || name.Name != names[i] || !alternatives.Add(tag))
                    {
                        return null;
                    }
                }
            }

            if (Operand(first) is not { } left || Operand(second) is not { } right)
            {
                return null;
            }

            return new(
                fields.Count,
                alternatives.ToArray(),
                () =>
            {
                int inner = fields.Count == 1 ? 1 : 0;
                EmitOwnedRecordHeap(6, fields.Count == 1 ? 2 : 4);
                owner.EmitTupleHeader(XRegisterTag, 2, inner);
                left();
                right();
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, start);
                owner.Operand(XRegisterTag, inner);
                owner.instructions.WriteByte(Return);
            }
            );

            Action? Operand(Expr expression)
            {
                if (expression is Expr.Literal literal)
                {
                    return () => owner.LiteralOperand(literal.Value);
                }

                if (expression is not Expr.Variable variable)
                {
                    return null;
                }

                if (variable.Name == capture.Name && names.Length < 3)
                {
                    return () => owner.Operand(XRegisterTag, 1);
                }

                int index = Array.IndexOf(names, variable.Name);

                return index < 0 ? null : () => owner.Operand(XRegisterTag, start + index);
            }

            static IEnumerable<Expr> Flatten(Expr expression, string op) =>
                expression is Expr.Binary binary && binary.Operator == op
                    ? Flatten(binary.Left, op).Concat(Flatten(binary.Right, op)) : [expression];
        }

        private bool TryEmitGuardedPairDefaults(FunctionDefinition function)
        {
            if (function.Clauses is not [var scalar, var specific, var general, var triple]
                || ReadGuardedPairDefault(scalar) is not { Width: 1, Alternatives.Length: 0 } one
                || ReadGuardedPairDefault(specific) is not { Width: 2, Alternatives.Length: >= 2 } selected
                || ReadGuardedPairDefault(general) is not { Width: 2, Alternatives.Length: 0 } fallback
                || ReadGuardedPairDefault(triple) is not { Width: 3, Alternatives.Length: >= 2 } three)
            {
                return false;
            }

            int tuple = Label();
            int wider = Label();
            int matched = Label();
            int narrower = Label();
            int accepted = Label();
            int other = Label();
            int failure = Label();
            Check(0, tuple);
            one.Emit();
            Mark(tuple);
            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitTwoArities(
                2,
                narrower,
                3,
                wider,
                failure
            );
            Mark(wider);
            Select(three, failure, matched);
            Mark(narrower);
            Select(selected, other, accepted);
            Mark(other);
            Check(3, failure);
            fallback.Emit();
            Mark(failure);
            EmitClosureFailureCall(1);

            return true;

            void Check(int input, int reject)
            {
                owner.Op(IsAtom, LabelTag, reject);
                owner.Operand(XRegisterTag, input);
            }

            void Select(GuardedPairDefault plan, int reject, int success)
            {
                for (int i = 0; i < plan.Width; i++)
                {
                    int register = 4 - plan.Width + i;
                    owner.EmitTuplePart(0, i, register);
                    if (i + 1 != plan.Width)
                    {
                        Check(register, failure);
                    }
                }

                owner.Op(SelectValue, XRegisterTag, 3);
                owner.Operand(LabelTag, reject);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2 * plan.Alternatives.Length);
                foreach (var atom in plan.Alternatives)
                {
                    owner.LiteralOperand(atom);
                    owner.Operand(LabelTag, success);
                }

                Mark(success);
                plan.Emit();
            }
        }

        // In beam_core_to_ssa, match_clause obtains a fresh vector for
        // each tuple constructor. new_vars prepends each fresh name. The
        // ordered free-variable set therefore visits fields from right to
        // left, after the surrounding parameters and earlier constructors.
        private bool TryOrderProjectedCaptures(Expr.Fun closure, string[] captures)
        {
            if (!CanUseEntryTypeFacts() || captures.Length < 2 || parentFunction is not { } parent
                || recursiveClosure is not null || closure.SelfName is not null
                || closure.Clauses is not [{ Guard: null, Body: Expr.Call { DynamicRemote: true } }])
            {
                return false;
            }

            foreach (var row in parent.Clauses)
            {
                var origins = row.Patterns.OfType<Pattern.Variable>().Select(input => input.Name).ToList();
                int positional = origins.Count;
                foreach (var tuple in row.Patterns.OfType<Pattern.Tuple>())
                {
                    AppendFields(tuple, origins);
                }

                if (Find(row.Body, origins, positional))
                {
                    return true;
                }
            }

            return false;

            static void AppendFields(Pattern.Tuple tuple, List<string> origins)
            {
                foreach (var field in tuple.Items.Reverse().OfType<Pattern.Variable>())
                {
                    origins.Add(field.Name);
                }
            }

            bool Find(Expr expression, List<string> origins, int positional)
            {
                if (ReferenceEquals(expression, closure))
                {
                    if (!origins.Skip(positional).Any(captures.Contains))
                    {
                        return false;
                    }

                    var order = origins.Where(captures.Contains).ToArray();
                    if (order.Length != captures.Length || order.Distinct(StringComparer.Ordinal).Count() != order.Length)
                    {
                        return false;
                    }

                    order.CopyTo(captures, 0);

                    return true;
                }

                switch (expression)
                {
                    case Expr.Sequence sequence:
                        var bound = new List<string>(origins);
                        foreach (var item in sequence.Items)
                        {
                            if (Find(item, bound, positional))
                            {
                                return true;
                            }

                            if (item is Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Variable })
                            {
                                AppendFields(tuple, bound);
                            }
                        }

                        return false;
                    case Expr.Match match:
                        return Find(match.Value, origins, positional);
                    case Expr.Case decision:
                        foreach (var branch in decision.Clauses)
                        {
                            var local = new List<string>(origins);
                            foreach (var pattern in branch.Patterns.OfType<Pattern.Tuple>())
                            {
                                AppendFields(pattern, local);
                            }

                            if (Find(branch.Body, local, positional))
                            {
                                return true;
                            }
                        }

                        return false;
                    case Expr.Tuple product:
                        return product.Items.Any(item => Find(item, origins, positional));
                    default:
                        return false;
                }
            }
        }

        private void OrderInlineCallCaptures(Expr.Fun closure, string[] captures)
        {
            if (!CanUseEntryTypeFacts() || captures.Length < 2 || parentFunction is not { } parent
                || owner.SourceModule?.DeclaredFunctions.FirstOrDefault(f => f.Name == parent.Name && f.Arity == parent.Arity)
                    ?.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: [.., Expr.Call final] } sequence } row]
                || !HasUnconditionalParameters(row)
                || final.Arguments.OfType<Expr.Fun>().Count(f => f.DeclarationLine == closure.DeclarationLine) != 1)
            {
                return;
            }

            // Core names entry arguments by position. Named local let-bindings
            // introduced by calls follow them in atom order, including imports.
            var parameters = row.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            var named = new HashSet<string>(StringComparer.Ordinal);
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (expression is not Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call { DynamicRemote: false } call }
                    || binding.Name.StartsWith('\0') || !named.Add(binding.Name) || parameters.Contains(binding.Name)
                    || !TryResolveOrdinaryCallTarget(call, out var module) || module is null or ErlangModuleNames.Module)
                {
                    return;
                }
            }

            if (!captures.All(name => parameters.Contains(name) || named.Contains(name)))
            {
                return;
            }

            var sorted = parameters.Where(captures.Contains)
                .Concat(captures.Where(named.Contains).OrderBy(name => Term.A(name), MapKeyOrder)).ToArray();
            if (sorted.Length == captures.Length)
            {
                sorted.CopyTo(captures, 0);
            }
        }

        // The checked tuple survives both calls. Sink its only projection to
        // the closure, and reuse the second argument's slot for the first result.
        private bool TryEmitProjectedCallbackTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || function.IsInlineFailure || parentFunction is null || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right, Pattern.Tuple tuple],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable first, Value: Expr.Call { Arguments: [Expr.Variable a] } leftCall },
                        Expr.Match { Pattern: Pattern.Variable second, Value: Expr.Call { Arguments: [Expr.Variable b] } rightCall },
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, var seed, Expr.Variable items] } tail
                    ]
                    }
                }]
                || !ReadOnlyField(tuple, out int field, out var tag) || tuple.Items[field] is not Pattern.Variable projected
                || !DistinctBindings(
                    left,
                    right,
                    projected,
                    first,
                    second
                )
                || left.Name != a.Name || right.Name != b.Name || items.Name != first.Name
                || !TryResolveOrdinaryCallTarget(leftCall, out var firstModule)
                || !TryResolveOrdinaryCallTarget(rightCall, out var secondModule)
                || !TryResolveOrdinaryCallTarget(tail, out var tailModule)
                || !AttributeLiteral.TryNormalizeConstant(seed, out Term initial)
                || callback.Clauses[0].Patterns.Count + 2 > BeamWire.MaximumArity)
            {
                return false;
            }

            var bindings = new[] { left, right, projected, first, second }
                .ToDictionary(variable => variable.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(callback, bindings);
            if (captures.Count != 2 || !captures.ContainsKey(projected.Name) || !captures.ContainsKey(second.Name))
            {
                return false;
            }

            // A failed match must reach func_info before either producer runs.
            owner.EmitRecordTest(
                owner.nextLabel - 2,
                XRegisterTag,
                2,
                tag,
                tuple.Items.Count
            );
            peakSlot = Math.Max(peakSlot, 2);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(leftCall with { Module = firstModule }, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(rightCall with { Module = secondModule }, at);
            owner.EmitClosureAllocation(captures.Count, 1, 1);
            EmitSavedTuplePart(
                0,
                field,
                XRegisterTag,
                1
            );

            // beam_core_to_ssa appends free variables in Core term order.
            // The numeric match variable precedes the named call binding.
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [projected.Name] = 0, [second.Name] = 1 };
            try
            {
                EmitGeneralClosure(callback, heapChecked: true,
                    captureRegisters: new Dictionary<string, int> { [projected.Name] = 1, [second.Name] = 0 });
            }
            finally
            {
                entryCaptureOrder = previous;
            }

            ReloadOutgoingY(1, 2);
            owner.EmitConstant(initial, 1);
            EmitBranchTail(tail with { Module = tailModule }, 2, at);

            return true;
        }

        private bool TryEmitCapturedRecordPaths(FunctionDefinition function)
        {
            if (TryEmitProjectedCallbackTail(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row]
                || !HasUnconditionalParameters(row))
            {
                return false;
            }

            if (recursiveClosure is { SelfName: null, GuardFailure: null } closure && closure.CaptureCount == function.Arity)
            {
                return TryEmitProjectedCaptureUpdate(row, sequence);
            }

            if (recursiveClosure is not null || row.Patterns is not [Pattern.Variable parameter] || sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Pattern.Variable first,
                    Value: Expr.Call { Arguments: [var keyA, Expr.Variable firstSource] } readA
                },
                    Expr.Match
                {
                    Pattern: Pattern.Variable second,
                    Value: Expr.Call { Arguments: [var keyB, Expr.Variable secondSource] } readB
                },
                    Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable captured] },
                    Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, var extra] } combine
                } match,
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback] } launch]
                || !DistinctBindings(
                    parameter,
                    first,
                    second,
                    captured
                ) || parameter.Name != firstSource.Name
                || parameter.Name != secondSource.Name || first.Name != a.Name || second.Name != b.Name
                || !TryResolveOrdinaryCallTarget(readA, out _) || !TryResolveOrdinaryCallTarget(readB, out _)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(launch, out _)
                || !AttributeLiteral.TryNormalizeConstant(keyA, out var firstKey) || !AttributeLiteral.TryNormalizeConstant(keyB, out var secondKey)
                || !AttributeLiteral.TryNormalizeConstant(extra, out var constant))
            {
                return false;
            }

            var scope = new[] { parameter, first, second, captured }.ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            if (!ClosureCaptures.Capture(callback, scope).Keys.ToHashSet().SetEquals([parameter.Name, captured.Name]))
            {
                return false;
            }

            int badmatch = Label();
            EmitBranchFrame(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(firstKey, 0);
            var at = EmitBranchCall(readA, location);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(secondKey, 0);
            at = EmitBranchCall(readB, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(constant, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(combine, at);
            owner.EmitCatchTagTest(0, tag.Name, badmatch);
            owner.EmitClosureAllocation(2, 1, 1);
            owner.EmitTuplePart(0, 1, 0);
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [parameter.Name] = 0, [captured.Name] = 1 };
            variables.Add(parameter.Name, 0);
            EmitGeneralClosure(callback, heapChecked: true, x0Capture: captured.Name);
            variables.Remove(parameter.Name);
            entryCaptureOrder = previous;
            EmitBranchTail(launch, 1, at);
            Mark(badmatch);
            EmitAccumulatorMatchFailure(
                match,
                combine,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitProjectedCaptureUpdate(Clause row, Expr.Sequence sequence)
        {
            if (sequence.Items is not [
                Expr.Call
                {
                    Arguments: [Expr.Variable ownerArg, var mode,
                    Expr.Call
                    {
                        Arguments: [var selector, Expr.Tuple
                        {
                            Items: [
                        Expr.Call { Arguments: [var field, Expr.Variable input] } project, var suffix]
                        }]
                    } wrap]
                } first,
                .., Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call { Arguments: [Expr.Variable subject] } query },
                Expr.RecordUpdate { Value: Expr.Variable source, Fields.Count: > 1, FailureSourceLine: > 0 } update]
                || input.Name != source.Name || ownerArg.Name != subject.Name || subject.Name == source.Name
                || !AttributeLiteral.TryNormalizeConstant(field, out var key) || !AttributeLiteral.TryNormalizeConstant(mode, out var kind)
                || !AttributeLiteral.TryNormalizeConstant(selector, out var tag) || !AttributeLiteral.TryNormalizeConstant(suffix, out var tail)
                || new[] { first, wrap, project, query }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || !DistinctBindings([.. row.Patterns.Cast<Pattern.Variable>(), value]))
            {
                return false;
            }

            int size = row.Patterns.Count;
            var slots = row.Patterns.Cast<Pattern.Variable>().Select((p, i) => (p.Name, Slot: size - 1 - i))
                .ToDictionary(p => p.Name, p => p.Slot);
            if (!slots.TryGetValue(source.Name, out int record) || !slots.TryGetValue(subject.Name, out int saved))
            {
                return false;
            }

            var effects = new List<EntryCall>();
            foreach (var expression in sequence.Items.Skip(1).SkipLast(2))
            {
                if (expression is not Expr.Call call || ReadEntryCall(call, []) is not { } plan)
                {
                    return false;
                }

                effects.Add(plan);
            }

            var fields = new List<(int Index, int Tag, int Source, Term? Literal)>();
            foreach (var replacement in update.Fields.OrderBy(f => f.Index))
            {
                int index = replacement.Index;
                if (index <= 0 || index >= update.Arity || fields.Any(f => f.Index == index))
                {
                    return false;
                }

                if (replacement.Value is Expr.Variable variable && variable.Name == value.Name)
                {
                    fields.Add((index, XRegisterTag, 0, null));
                }
                else if (replacement.Value is Expr.Variable capture && slots.TryGetValue(capture.Name, out int slot) && slot != saved)
                {
                    fields.Add((index, YRegisterTag, slot, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(replacement.Value, out var constant))
                {
                    fields.Add((index, 0, 0, constant));
                }
                else
                {
                    return false;
                }
            }

            int bad = Label();
            EmitBranchFrame(size, 0);
            owner.MoveRegister(
                XRegisterTag,
                size - 1 - record,
                XRegisterTag,
                1
            );
            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(project, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tail);
            owner.EmitConstant(tag, 0);
            at = EmitBranchCall(wrap, at);
            owner.EmitConstant(kind, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(saved, 0);
            at = EmitBranchCall(first, at);
            foreach (var effect in effects)
            {
                EmitEntryCall(effect, at);
                at = CallLocation(effect.Call, at);
            }

            ReloadOutgoingY(saved, 0);
            EmitFrameInitialization(saved, saved + 1);
            EmitBranchCall(query, at);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                record,
                Term.A(update.Name),
                update.Arity
            );
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                record,
                0,
                fields.ToArray()
            );
            owner.EmitFrameReturn(size);
            Mark(bad);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(BadRecord, YRegisterTag, record);

            return true;
        }

        private bool TryEmitClosedMatchBody(FunctionDefinition function)
        {
            if (function.Arity != 0 || !CanUseEntryTypeFacts() || recursiveClosure?.SelfName is not null
                || owner.receiveScratchRegisters is not null || owner.IsDeclaredNative((function.Name, 0))
                || function.IsInlineFailure || function.Clauses is not [{ Guard: null, Patterns: [], Body: var body }])
            {
                return false;
            }

            if (body is Expr.List { Tail: null } list && list.Items.Count is >= 2 and < FirstReservedXRegister)
            {
                var items = new List<(Term Key, Expr.Fun Lambda)>();
                foreach (var item in list.Items)
                {
                    if (item is not Expr.Tuple
                        {
                            Items: [var key, Expr.Fun { SelfName: null, Clauses: [{ Patterns: [], Guard: null }] } lambda]
                        }
                        || !TryFoldSourceConstant(key, out var tag))
                    {
                        return false;
                    }

                    items.Add((tag, lambda));
                }

                // There are no parameters or earlier bindings to capture. All
                // funs are constructed in source order, then packed backwards.
                owner.EmitClosureAllocation(items.Count * (3 + ConsHeapWords), 0, items.Count);
                for (int index = 0; index < items.Count; index++)
                {
                    EmitGeneralClosure(items[index].Lambda, heapChecked: true, destination: index);
                }

                for (int index = items.Count - 1; index >= 0; index--)
                {
                    owner.EmitTupleHeader(XRegisterTag, 2, index);
                    owner.LiteralOperand(items[index].Key);
                    owner.Operand(XRegisterTag, index);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, index), index + 1 == items.Count ? null : index + 1, index);
                }
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (ReadClosedMatch(body) is { } match)
            {
                return TryEmitSelectedConstant(match) || TryEmitBooleanMatch(match)
                    || recursiveClosure is null && TryEmitDirectNumericMatch(match);
            }

            return body is Expr.Sequence sequence && TryEmitEffectMatches(sequence.Items);
        }

        private static Expr MatchOperand(Expr value)
        {
            while (value is Expr.Block or Expr.Sequence { Items.Count: 1 })
            {
                value = value is Expr.Block block ? block.Body : ((Expr.Sequence)value).Items[0];
            }

            return value;
        }

        private sealed record ClosedMatch(
            Expr Expected,
            string Binding,
            Expr Actual,
            Term Success,
            string Variable,
            Expr.Call Failure,
            Term Tag,
            Expr.List Details
        );

        private ClosedMatch? ReadClosedMatch(Expr expression)
        {
            Expr body = MatchOperand(expression);
            if (body is Expr.Apply
                {
                    Arguments: [], Function: Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns: [], Body: var inner }] }
                })
            {
                body = MatchOperand(inner);
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable expected, Value: var source },
                        Expr.Case
                    {
                        Value: var actual, Clauses: [
                        { Guard: null, Patterns: [Pattern.Variable tested], Body: var success },
                        {
                            Guard: null, Patterns: [Pattern.Variable variable],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Error,
                                Arguments: [Expr.Tuple { Items: [var tag, Expr.List { Tail: null, Items.Count: > 0 } details] }]
                            } error
                        }]
                    }]
                }
                || !DistinctBindings(expected, variable) || expected.Name != tested.Name
                || !owner.ResolvesErlangBif(error) || !TryFoldSourceConstant(tag, out var label)
                || !TryFoldSourceConstant(success, out var result))
            {
                return null;
            }

            return new(
                MatchOperand(source),
                expected.Name,
                MatchOperand(actual),
                result,
                variable.Name,
                error,
                label,
                details
            );
        }

        private bool TryEmitSelectedConstant(ClosedMatch match)
        {
            if (match.Actual is not Expr.Case
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater or ErlangOperators.Less,
                        Left: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var argument] } call,
                        Right: Expr.Literal { Value: Integer bound }
                    } comparison
                } decision
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || !TryFoldSourceConstant(argument, out var value) || value is not Integer number
                || !TryFoldSourceConstant(match.Expected, out var constant) || constant is not Integer expected
                || !entries.ContainsKey((call.Function, 1)) || owner.IsDeclaredNative((call.Function, 1))
                || !localFunctions.TryGetValue((call.Function, 1), out var local) || local.IsInlineFailure
                || local.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Variable returned }]
                || returned.Name != input.Name || IsWildcard(input))
            {
                return false;
            }

            bool selected = comparison.Operator == ErlangOperators.Greater
                ? number.Value > bound.Value : number.Value < bound.Value;
            if (!TryFoldSourceConstant(selected ? yes : no, out var actual)
                || actual is not Integer result || result.Value != expected.Value)
            {
                return false;
            }

            // A known result does not license deleting the call.
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(number, 0);
            EmitBranchCall(call, location);
            owner.EmitConstant(match.Success, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private sealed record ClosedFailure(
            Term Tag,
            IReadOnlyList<Term> Prefix,
            Term ValueTag,
            Expr.Call Error
        );

        private static ClosedFailure? ReadClosedFailure(ClosedMatch match, Term expected)
        {
            if (match.Details.Items[^1] is not Expr.Tuple { Items: [var key, Expr.Variable variable] }
                || variable.Name != match.Variable || !TryFoldSourceConstant(key, out var tag))
            {
                return null;
            }

            var known = new Dictionary<string, Term>(StringComparer.Ordinal) { [match.Binding] = expected };
            var prefix = new List<Term>();
            foreach (var item in match.Details.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out var literal, known))
                {
                    return null;
                }

                prefix.Add(literal);
            }

            return new(
                match.Tag,
                prefix,
                tag,
                match.Failure
            );
        }

        private void EmitClosedFailure(
            ClosedFailure failure,
            bool constructValue,
            int slots,
            BeamSourceLocation previous
        )
        {
            EmitOwnedRecordHeap((constructValue ? 6 : 3) + ConsHeapWords * (failure.Prefix.Count + 1), 1);
            if (constructValue)
            {
                EmitMatchPair(failure.ValueTag);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int index = failure.Prefix.Count - 1; index >= 0; index--)
            {
                EmitBranchCons(() => owner.LiteralOperand(failure.Prefix[index]), 0, 0);
            }

            EmitMatchPair(failure.Tag);
            EmitBranchTail(failure.Error, slots, previous);
        }

        private void EmitMatchPair(Term marker)
        {
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(marker);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitDirectNumericMatch(ClosedMatch match)
        {
            if (!TryFoldSourceConstant(match.Expected, out var expected)
                || ReadClosedFailure(match, expected) is not { } failure
                || match.Actual is not Expr.Apply
                {
                    Arguments: [var value],
                    Function: Expr.Fun
                    {
                        SelfName: null, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Variable input],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                Left: Expr.Variable variable
                            } operation
                        }]
                    } fun
                } apply
                || IsWildcard(input) || input.Name != variable.Name
                || !TryFoldSourceConstant(value, out var argument)
                || !TryFoldSourceConstant(operation.Right, out var step) || step is not Integer)
            {
                return false;
            }

            int ordinal = fun.CoreOrdinal ?? 0;
            string name = owner.ReadSsaClosureName(parentFunction!, fun, ordinal) ?? AnonymousClosureName(parentFunction!, ordinal);
            if (entries.ContainsKey((name, 1)))
            {
                return false;
            }

            int failed = Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument, 0);
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(LocalCall, BeamWire.UnsignedTag, 1);
            int position = checked((int)owner.instructions.Position);
            owner.Operand(LabelTag, 0);
            int boundary = owner.closures.Count;
            if (!owner.directLambdaBodies.TryGetValue(boundary, out var definitions))
            {
                definitions = [];
                owner.directLambdaBodies.Add(boundary, definitions);
            }

            definitions.Add(() =>
            {
                BeamSourceLocation source = fun.DeclarationLine == 0 ? location : new(fun.DeclarationFile, fun.DeclarationLine);
                owner.StartFunction(
                    name,
                    1,
                    source,
                    exported: false
                );
                owner.deferredLabelOperands.Add((position, owner.nextLabel - 1));
                owner.EmitArithmeticLine(operation.SourceLine, ref source);
                EmitCheckedArithmetic(operation.Operator, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(step);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            });

            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(expected);
            owner.EmitConstant(match.Success, 0);
            owner.EmitFrameReturn();
            Mark(failed);
            EmitClosedFailure(
                failure,
                true,
                0,
                at
            );

            return true;
        }

        private sealed record ClosedProjection(
            Expr.Call Produce,
            Expr.Call Query,
            Term Option,
            Atom Outer,
            Atom Inner,
            int Arity
        );

        private ClosedProjection? ReadClosedProjection(Expr expression)
        {
            if (MatchOperand(expression) is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Call { Arguments: [] } produce, var option] } query,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom outer }, Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom inner }, ..]
                            } tuple]
                        }],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    },
                    {
                        Guard: null, Patterns: [var any],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                    }]
                }
                || !IsWildcard(any) || tuple.Items.Skip(1).Any(field => !IsWildcard(field))
                || !TryFoldSourceConstant(option, out var literal)
                || !TryResolveOrdinaryCallTarget(produce, out _)
                    && !(produce.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(produce))
                || !TryResolveOrdinaryCallTarget(query, out _)
                    && !(query.Function == AutoImportNames.ProcessInfo && owner.ResolvesErlangBif(query)))
            {
                return null;
            }

            return new(
                produce,
                query,
                literal,
                outer,
                inner,
                tuple.Items.Count
            );
        }

        private BeamSourceLocation EmitClosedProjection(ClosedProjection projection, int reject, BeamSourceLocation at)
        {
            // group_leader/0 cannot fail, so OTP suppresses its line.
            if (projection.Produce.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(projection.Produce))
            {
                Call(projection.Produce.Module, projection.Produce.Function, 0);
            }
            else
            {
                at = EmitBranchCall(projection.Produce, at);
            }

            owner.EmitConstant(projection.Option, 1);
            at = EmitBranchCall(projection.Query, at);
            EmitDetailRecordTest(
                0,
                2,
                projection.Outer,
                reject
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                projection.Arity,
                projection.Inner,
                reject
            );

            return at;
        }

        private static bool IsClosedPositiveMatch(Expr expression)
        {
            var input = expression is Expr.Unary { Operator: ErlangOperators.Not } negated ? MatchOperand(negated.Operand) : expression;
            if (input is not Expr.Case
                {
                    Value: var literal, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.List { Tail: var tail } pattern],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    },
                    {
                        Guard: null, Patterns: [var other],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                    }]
                }
                || !IsWildcard(other) || tail is not null && !IsWildcard(tail)
                || pattern.Items.Any(item => item is not Pattern.Literal { Value: Integer })
                || !TryFoldSourceConstant(literal, out var rest))
            {
                return false;
            }

            bool matched = true;
            foreach (var expected in pattern.Items.Cast<Pattern.Literal>())
            {
                if (rest is not Cons cell || cell.Head is not Integer actual || !actual.Equals(expected.Value))
                {
                    matched = false;
                    break;
                }

                rest = cell.Tail;
            }

            matched &= tail is not null || rest is Nil;

            return expression is Expr.Unary ? !matched : matched;
        }

        private bool TryEmitBooleanMatch(ClosedMatch match)
        {
            if (match.Expected is not Expr.Call
                {
                    Function: AutoImportNames.IsProcessAlive,
                    Arguments: [Expr.Call { Function: AutoImportNames.Self, Arguments: [] } self]
                } alive
                || !owner.ResolvesErlangBif(alive) || !owner.ResolvesErlangBif(self)
                || match.Details.Items[^1] is not Expr.Case
                {
                    Value: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable inverted },
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Variable tested], Body: var negative },
                    { Guard: null, Patterns: [var other], Body: Expr.Tuple { Items: [var marker, Expr.Variable result] } }]
                }
                || inverted.Name != match.Binding || tested.Name != match.Variable || result.Name != match.Variable
                || !IsWildcard(other) || !TryFoldSourceConstant(negative, out var falseValue)
                || !TryFoldSourceConstant(marker, out var unexpected))
            {
                return false;
            }

            var prefix = new List<Term>();
            foreach (var detail in match.Details.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(detail, out var value))
                {
                    return false;
                }

                prefix.Add(value);
            }

            var projection = ReadClosedProjection(match.Actual);
            if (projection is null && !IsClosedPositiveMatch(match.Actual))
            {
                return false;
            }

            int slots = projection is null ? 0 : 1;
            EmitFrameAllocation(0, slots);
            EmitFrameInitialization(0, slots);
            EmitReceiverSelf(0);
            var at = EmitBranchCall(alive, location);
            if (projection is not null)
            {
                int no = Label();
                int join = Label();
                SaveOutgoingX(0, 0);
                at = EmitClosedProjection(projection, no, at);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
                JumpTo(join);
                Mark(no);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                Mark(join);
            }

            int mismatch = Label();
            int alternate = Label();
            int report = Label();
            if (projection is null)
            {
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, mismatch);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, mismatch);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.Operand(YRegisterTag, 0);
            }

            owner.EmitConstant(match.Success, 0);
            owner.EmitFrameReturn(slots);
            Mark(mismatch);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Not, 1));
            owner.Operand(projection is null ? XRegisterTag : YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            if (projection is null)
            {
                // The scrutinee is true and is_process_alive/1 returns a
                // boolean. Match against its complement with inverted arms.
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, alternate);
                owner.EmitConstant(Term.Tuple(unexpected, Term.A(ErlangBooleanAtoms.True)), 0);
                JumpTo(report);
                Mark(alternate);
                owner.EmitConstant(falseValue, 0);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, alternate);
                owner.EmitTypedRegister(1, AtomTypeBits);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.EmitConstant(falseValue, 0);
                JumpTo(report);
                Mark(alternate);
                EmitOwnedRecordHeap(3, 1);
                EmitMatchPair(unexpected);
            }

            Mark(report);
            EmitClosedFailure(
                new(
                    match.Tag,
                    prefix,
                    unexpected,
                    match.Failure
                ),
                false,
                slots,
                at
            );

            return true;
        }

        private sealed record EffectMatch(
            Expr.Call Effect,
            List<(int Destination, Term Value)> Arguments,
            ClosedProjection Projection,
            Expr.Call Positive,
            Term Negative,
            Term Expected,
            ClosedFailure Failure,
            Term Success
        );

        private bool TryEmitEffectMatches(IReadOnlyList<Expr> expressions)
        {
            if (expressions.Count < 2 || expressions.Count % 2 != 0)
            {
                return false;
            }

            var stages = new List<EffectMatch>();
            for (int index = 0; index < expressions.Count; index += 2)
            {
                if (expressions[index] is not Expr.Call effect || !TryResolveOrdinaryCallTarget(effect, out _)
                    || effect.Arguments.Count > FirstReservedXRegister
                    || MatchOperand(expressions[index + 1]) is not Expr.Apply
                    || ReadClosedMatch(expressions[index + 1]) is not { Actual: Expr.Case decision } match
                    || !ReadBooleanBranches(decision, out var yes, out var no)
                    || ReadClosedProjection(decision.Value) is not { } projection
                    || yes is not Expr.Call { Arguments: [] } fetch || !TryResolveOrdinaryCallTarget(fetch, out _)
                    || !TryFoldSourceConstant(no, out var empty)
                    || !TryFoldSourceConstant(match.Expected, out var expected)
                    || ReadClosedFailure(match, expected) is not { } failure)
                {
                    return false;
                }

                var arguments = new List<(int Destination, Term Value)>();
                foreach (var argument in effect.Arguments)
                {
                    if (!TryFoldSourceConstant(argument, out var value))
                    {
                        return false;
                    }

                    arguments.Add((arguments.Count, value));
                }

                stages.Add(new(
                    effect,
                    arguments,
                    projection,
                    fetch,
                    empty,
                    expected,
                    failure,
                    match.Success
                ));
            }

            var at = location;
            var failures = new Stack<(int Label, ClosedFailure Failure)>();
            EmitFrameAllocation(0, 0);
            foreach (var stage in stages)
            {
                owner.EmitIndependentCallMoves(stage.Arguments);
                at = EmitBranchCall(stage.Effect, at);
                int missing = Label();
                int join = Label();
                int failed = Label();
                at = EmitClosedProjection(stage.Projection, missing, at);
                at = EmitBranchCall(stage.Positive, at);
                JumpTo(join);
                Mark(missing);
                owner.EmitConstant(stage.Negative, 0);
                Mark(join);
                owner.Op(ExactEqualTest, LabelTag, failed);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(stage.Expected);
                failures.Push((failed, stage.Failure));
            }

            owner.EmitConstant(stages[^1].Success, 0);
            owner.EmitFrameReturn();
            foreach (var (label, failure) in failures)
            {
                Mark(label);
                EmitClosedFailure(
                    failure,
                    true,
                    0,
                    at
                );
                at = CallLocation(failure.Error, at);
            }

            return true;
        }


        // Join the target identity at every incoming call, including
        // single-assignment aliases. A same-shaped but different lambda
        // does not constitute a single target.
        private LiftedClosure? KnownUnaryClosure(FunctionDefinition function, int argument)
        {
            LiftedClosure? found = null;
            if (!HasOnlyLocalCalls(function, function.Arity, Accept))
            {
                return null;
            }

            return found;

            bool Accept(FunctionDefinition caller, Expr.Call call) =>
                caller.Clauses.Any(row => HasUnshadowedInvocation(row, call))
                && HasKnownArgumentBinding(
                    caller,
                    call,
                    argument,
                    Check
                );

            bool Check(Expr expression)
            {
                if (expression is not Expr.Fun { SelfName: null } source
                    || owner.closures.Where(c => ReferenceEquals(c.SourceLambda, source)).ToArray() is not
                        [{ Arity: 1, CaptureCount: 0 } target]
                    || entries.ContainsKey((target.Name, target.Arity))
                    || found is not null && !ReferenceEquals(found, target))
                {
                    return false;
                }

                found = target;

                return true;
            }
        }

        private bool TryEmitSplitClosureCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: not null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable input],
                    Body: Expr.Apply { Function: Expr.Variable apply, Arguments: [Expr.Variable passed] }
                } head,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right,
                  Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [
                      Expr.Apply { Function: Expr.Variable a, Arguments: [Expr.Variable one] } item],
                            Tail: Expr.Apply { Function: Expr.Variable b, Arguments: [Expr.Variable two] } rest
                        }]
                    } tail
                }]
                || !HasUnconditionalParameters(head) || !DistinctBindings(
                    left,
                    right,
                    x,
                    y
                )
                || first.Name != apply.Name || input.Name != passed.Name || left.Name != a.Name || right.Name != b.Name
                || x.Name != one.Name || y.Name != two.Name
                || ReadEntryTypeGuard(head, head.Guard) is not { Opcode: IsList, Register: 2 }
                || !TryResolveOrdinaryCallTarget(tail, out var module)
                || KnownUnaryClosure(function, 0) is not { } primary || KnownUnaryClosure(function, 1) is not { } secondary)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int pair = Label();
            int entry = owner.DeferListClosureTarget(primary.Name);
            owner.Op(IsList, LabelTag, pair);
            owner.Operand(XRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 2);
            EmitTailLocal(entry, 1, null);
            Mark(pair);
            owner.EmitTupleCheck(2, 2, failure);
            EmitFrameAllocation(3, 1);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(
                2,
                1,
                0,
                XRegisterTag,
                YRegisterTag
            );
            var line = location;
            owner.EmitArithmeticLine(item.SourceLine, ref line);
            owner.EmitFieldCall(1, entry);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitArithmeticLine(rest.SourceLine, ref line);
            owner.EmitFieldCall(1, owner.DeferListClosureTarget(secondary.Name));
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchTail(tail with { Module = module }, 1, line);

            return true;
        }

        private bool TryEmitTaggedClosureAlternatives(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.Clauses is not [
                {
                    Patterns: [AliasPattern alias, Erlang.Pattern.Variable first, Erlang.Pattern.Variable unused],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual,
                        Left: Expr.Variable key, Right: Expr.Literal { Value: Integer threshold }
                    },
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom yes },
                    Expr.Apply { Function: Expr.Variable f, Arguments: [Expr.Variable x] } primary]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable other, _, Erlang.Pattern.Variable second],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom no },
                    Expr.Apply { Function: Expr.Variable g, Arguments: [Expr.Variable y] } fallback]
                    }
                } otherwise]
                || !HasUnconditionalParameters(otherwise)
                || !TryReadPatternAlias(alias, out var input, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || tuple.Items is not [Erlang.Pattern.Variable selector, ..]
                || tuple.Items.Skip(1).Any(item => !IsWildcard(item))
                || !DistinctBindings(selector, input, first) || unused.Name == input.Name
                || unused.Name == first.Name || unused.Name == selector.Name || selector.Name != key.Name
                || first.Name != f.Name || second.Name != g.Name || x.Name != input.Name || y.Name != other.Name
                || KnownUnaryClosure(function, 1) is not { } left || KnownUnaryClosure(function, 2) is not { } right)
            {
                return false;
            }

            int alternate = Label();
            owner.EmitTupleCheck(0, tuple.Items.Count, alternate);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, alternate);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(threshold);
            ReturnTag(primary, left, yes);
            Mark(alternate);
            ReturnTag(fallback, right, no);

            return true;

            void ReturnTag(Expr.Apply invoke, LiftedClosure target, Atom tag)
            {
                EmitFrameAllocation(1, 0);
                var at = location;
                owner.EmitArithmeticLine(invoke.SourceLine, ref at);
                owner.EmitFieldCall(1, owner.DeferListClosureTarget(target.Name));
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn();
            }
        }

        private bool TryEmitKnownValidation(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable initial, Erlang.Pattern.Variable predicate, Erlang.Pattern.Variable input],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } both,
                    Body: Expr.Sequence
                    {
                        Items: [
                      Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Module: null, DynamicRemote: false } lookup },
                      Expr.Case
                        {
                            Value: Expr.Apply { Function: Expr.Variable apply, Arguments: [Expr.Variable value] } check,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom good }], Body: Expr.Variable returned },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom bad }],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Exit, Arguments: [
                                  Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable name, Expr.Variable argument] }]
                                } exit
                            }]
                        }]
                    }
                } clause]
                || !DistinctBindings(
                    key,
                    initial,
                    predicate,
                    input,
                    saved
                )
                || !MatchesVariables(
                    lookup.Arguments,
                    key,
                    input,
                    initial
                ) || !entries.ContainsKey((lookup.Function, 3))
                || check.Arguments.Count != 1 || apply.Name != predicate.Name || saved.Name != value.Name
                || saved.Name != returned.Name || argument.Name != saved.Name || name.Name != key.Name
                || good.Equals(bad) || !owner.ResolvesErlangBif(exit)
                || ReadEntryTypeGuard(clause, both.Left) is not { Opcode: IsList, Register: 3 }
                || ReadEntryTypeGuard(clause, both.Right) is not { Opcode: IsFunction, Register: 2 }
                || KnownUnaryClosure(function, 2) is not { SourceLambda: { } lambda } validator
                || !lambda.Clauses.All(row => row.Body is Expr.Literal { Value: Atom tag } && (tag.Equals(good) || tag.Equals(bad)))
                || ReadClosedSingletonArgument(function, 0) is not Atom constant)
            {
                return false;
            }

            Term? fallback = null;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (_, call) =>
                {
                    if (call.Arguments[1] is not Expr.Literal { Value: Integer number }
                        || fallback is not null && !fallback.Equals(number))
                    {
                        return false;
                    }

                    fallback = number;

                    return true;
                }
            ) || fallback is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int rejected = Label();
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 3);
            EmitFrameAllocation(4, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitOrderedTailMoves([(1, 3)], [(2, fallback)]);
            var previous = EmitBranchCall(lookup, location);
            SaveOutgoingX(0, 0);
            owner.EmitArithmeticLine(check.SourceLine, ref previous);
            owner.EmitFieldCall(1, owner.DeferListClosureTarget(validator.Name));
            EmitExactInput(0, good, rejected);
            owner.MoveToX0(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(rejected);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(error);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 0);
            EmitBranchTail(exit with { Module = ErlangModuleNames.Module }, 1, previous);

            return true;
        }

        // beam_ssa_type:opt_fun_call/7 can replace a fun passed between
        // functions by its local target when its environment is empty.
        // Keep the original make_fun and the caller's argument evaluation.
        private bool TryEmitKnownClosureCalls(FunctionDefinition function, Clause clause)
        {
            if (function.Arity == 0 || clause.Body is not Expr.Sequence { Items: [_, .., Expr.Call] } sequence
                || !sequence.Items.Any(item => item is Expr.Apply or Expr.Match { Value: Expr.Apply }
                    || item is Expr.Call call && call.Arguments.Any(arg => arg is Expr.Apply)
                    || item is Expr.Match { Value: Expr.Call nested } && nested.Arguments.Any(arg => arg is Expr.Apply)))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var item in sequence.Items.SelectMany(LocalFunctionEntries.Walk))
            {
                if (item is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension)
                {
                    return false;
                }

                if (item is Expr.Apply { Function: Expr.Variable variable, Arguments.Count: 1 })
                {
                    int index = Array.IndexOf(parameters, variable.Name);
                    if (index < 0)
                    {
                        return false;
                    }

                    inputs[variable.Name] = index;
                }
            }

            var targets = new Dictionary<string, LiftedClosure>(StringComparer.Ordinal);
            if (inputs.Count == 0)
            {
                return false;
            }

            foreach (var (name, argument) in inputs)
            {
                if (KnownUnaryClosure(function, argument) is not { } known)
                {
                    return false;
                }

                targets.Add(name, known);
            }

            var body = sequence with { Items = sequence.Items.Select(Replace).ToArray() };
            var bound = new Dictionary<(string Name, int Arity), int>(entries);
            foreach (var target in targets.Values)
            {
                bound[(target.Name, target.Arity)] = 0;
            }

            // Plan on an isolated entry map. A rejected plan cannot register
            // deferred targets, consume labels or change the caller's frame.
            var emitter = new GeneralEmitter(
                owner,
                bound,
                localFunctions,
                location,
                frameSize,
                lexicalOwner: function
            );
            if (emitter.ReadSavedCallSequence(body, parameters) is not { } plan)
            {
                return false;
            }

            foreach (var target in targets.Values)
            {
                bound[(target.Name, target.Arity)] = owner.DeferListClosureTarget(target.Name);
            }

            emitter.EmitSavedCallSequence(plan);

            return true;

            Expr Replace(Expr expression) => expression switch
            {
                Expr.Match { Pattern: Erlang.Pattern.Variable } match => match with { Value = Replace(match.Value) },
                Expr.Call { DynamicRemote: false } call => call with { Arguments = call.Arguments.Select(Replace).ToArray() },
                Expr.Apply { Function: Expr.Variable variable, Arguments.Count: 1 } apply
                    when targets.TryGetValue(variable.Name, out var target) =>
                    new Expr.Call(null, target.Name, apply.Arguments) { SourceLine = apply.SourceLine },
                _ => expression
            };
        }

        private bool TryEmitClosurePipelines(FunctionDefinition function)
        {
            if (recursiveClosure is null && CanUseEntryTypeFacts() && owner.receiveScratchRegisters is null
                && !function.IsInlineFailure && !owner.IsDeclaredNative((function.Name, function.Arity))
                && (TryEmitSplitClosureCalls(function) || TryEmitTaggedClosureAlternatives(function) || TryEmitKnownValidation(function)))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            return recursiveClosure is null ? TryEmitKnownClosureCalls(function, clause) || TryEmitCallThenClosure(clause)
                : recursiveClosure.SelfName is null && (TryEmitCapturedArithmetic(clause) || TryEmitCapturedChoice(clause));
        }

        // A lifted callee can overwrite its last two arguments as soon as their
        // arithmetic consumer runs. The leading operands already occupy the tail ABI.
        private bool TryEmitCapturedArithmetic(Clause clause)
        {
            if (clause.Body is not Expr.Call { Module: null, DynamicRemote: false } tail
                || tail.Arguments is not [.., Expr.Binary { Left: Expr.Variable l, Right: Expr.Variable r } op]
                || !IsIntegerRegisterArithmetic(op.Operator)
                || clause.Patterns.Count != tail.Arguments.Count + 1
                || clause.Patterns is not [.., Pattern.Variable left, Pattern.Variable right]
                || l.Name != left.Name || r.Name != right.Name
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
            {
                return false;
            }

            int target = tail.Arguments.Count - 1;
            for (int i = 0; i < target; i++)
            {
                if (tail.Arguments[i] is not Expr.Variable input || clause.Patterns[i] is not Pattern.Variable bound
                    || input.Name != bound.Name)
                {
                    return false;
                }
            }

            var at = location;
            owner.EmitArithmeticLine(op.SourceLine, ref at);
            EmitCheckedArithmetic(op.Operator, target + 2);
            owner.Operand(XRegisterTag, target);
            owner.Operand(XRegisterTag, target + 1);
            owner.Operand(XRegisterTag, target);
            owner.EmitCallLine(tail, at);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, null);

            return true;
        }

        // Walk unary wrappers from the outside. A closed fun has no live inputs
        // and its allocation may follow evaluation of the complete first argument.
        private bool TryEmitCallThenClosure(Clause clause)
        {
            var after = new Stack<Expr.Call>();
            Expr body = clause.Body;
            while (body is Expr.Call { Arguments: [Expr.Call child] } layer && TryResolveOrdinaryCallTarget(layer, out _))
            {
                after.Push(layer);
                body = child;
            }

            if (body is not Expr.Call { Arguments: [Expr.Call start, Expr.Fun { SelfName: null } fun] } bind
                || !TryResolveOrdinaryCallTarget(bind, out _))
            {
                return false;
            }

            var before = new Stack<Expr.Call>();
            while (start is { Arguments: [Expr.Call inner] } && TryResolveOrdinaryCallTarget(start, out _))
            {
                before.Push(start);
                start = inner;
            }

            if (!TryResolveOrdinaryCallTarget(start, out _))
            {
                return false;
            }

            var at = location;
            if (clause.Patterns is [] && start.Arguments is [])
            {
                EmitFrameAllocation(0, 0);
            }
            else if (clause.Patterns is [Pattern.Variable input] && start.Arguments is [
                Expr.Literal first, Expr.Binary
            {
                Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                Left: Expr.Variable read, Right: Expr.Literal { Value: Integer amount }
            } op]
                && read.Name == input.Name && ClosureCaptures.Capture(fun, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count == 0)
            {
                owner.EmitArithmeticLine(op.SourceLine, ref at);
                EmitCheckedArithmetic(op.Operator, 1);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(amount);
                owner.Operand(XRegisterTag, 0);
                EmitFrameAllocation(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(first.Value, 0);
            }
            else
            {
                return false;
            }

            at = EmitBranchCall(start, at);
            foreach (var call in before)
            {
                at = EmitBranchCall(call, at);
            }

            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(fun, heapChecked: true, destination: 1);
            after.Push(bind);
            while (after.Count > 1)
            {
                at = EmitBranchCall(after.Pop(), at);
            }
            EmitBranchTail(after.Pop(), 0, at);

            return true;
        }

        private bool TryEmitCapturedChoice(Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, ..] || recursiveClosure!.CaptureCount != clause.Patterns.Count - 1
                || clause.Body is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Integer a }], Body: var constant },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Integer b }], Body: var singleton },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Pattern.Variable saved,
                                Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } fallback] } prepare
                            },
                            Expr.Call finish]
                        }
                    }]
                }
                || selector.Name != key.Name || a.Value >= b.Value || !AttributeLiteral.TryNormalizeConstant(constant, out var literal)
                || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), saved])
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            Expr? item = singleton switch
            {
                Expr.List { Items: [var value], Tail: null } => value,
                Expr.Tuple { Items: [var value] } => value,
                _ => null
            };
            var consume = finish.Arguments is [Expr.Call middle] ? middle : finish;
            if (item is not Expr.Call { Arguments: [Expr.Fun { SelfName: null } single] } create
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || consume.Arguments is not [Expr.Variable original, Expr.Variable result]
                || original.Name != key.Name || result.Name != saved.Name)
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>().Select((p, i) => (p.Name, i)).ToDictionary(x => x.Name, x => x.i);
            var bindings = registers.ToDictionary(pair => pair.Key, _ => (Term)Nil.Value);
            var small = ClosureCaptures.Capture(single, bindings);
            if (small.ContainsKey(key.Name))
            {
                return false;
            }

            int other = Label();
            int empty = Label();
            int one = Label();
            owner.EmitMembershipSelect(0, other, [(a, empty), (b, one)]);
            Mark(one);
            EmitThunk(single, small.Count, 0);
            EmitBranchCall(create, location);
            EmitOwnedRecordHeap(2, 1);
            if (singleton is Expr.List)
            {
                owner.EmitListFromCallResults(0);
            }
            else
            {
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0));
            }
            owner.EmitFrameReturn(0);
            Mark(empty);
            owner.EmitConstant(literal, 0);
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitThunk(fallback, ClosureCaptures.Capture(fallback, bindings).Count, 1);
            var at = EmitBranchCall(prepare, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            if (ReferenceEquals(consume, finish))
            {
                EmitBranchTail(finish, 1, at);
            }
            else
            {
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(consume, at);
                EmitBranchTail(finish, 0, at);
            }

            return true;

            void EmitThunk(Expr.Fun thunk, int count, int slots)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, slots);
                owner.EmitClosureHeap(count, registers.Count, 1);
                if (slots != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                }

                // Outer bindings precede this fun's own argument in lexical order.
                var previous = entryCaptureOrder;
                entryCaptureOrder = registers.Where(p => p.Value != 0).ToDictionary(p => p.Key, p => p.Value);
                EmitGeneralClosure(thunk, heapChecked: true, captureRegisters: registers);
                entryCaptureOrder = previous;
            }
        }

        private int anonymousFailureOrdinal;
        private IReadOnlyDictionary<string, int>? entryCaptureOrder;

        private bool TryEmitClosureArgumentTail(FunctionDefinition function)
        {
            if (TryEmitProjectedReferenceTail(function) || TryEmitDeclaredReferenceArgumentTail(function)
                || TryEmitForwardedClosureArgumentTail(function))
            {
                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } closure]
                    } call
                } clause]
                || !HasUnconditionalParameters(clause)
                || !TryResolveOrdinaryCall(call, out string? module, preparedArgument: 0))
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>()
                .Select((parameter, register) => (parameter.Name, Register: register))
                .Where(parameter => parameter.Name != VariableScopeNames.Wildcard)
                .ToDictionary(parameter => parameter.Name, parameter => parameter.Register, StringComparer.Ordinal);
            var bindings = registers.ToDictionary(entry => entry.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (closure.Clauses[0].Patterns.Count + ClosureCaptures.Capture(closure, bindings).Count
                > BeamWire.MaximumArity)
            {
                return false;
            }

            EmitGeneralClosure(closure, captureRegisters: registers);
            EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);

            return true;
        }

        private bool TryEmitRetainedClosureWithSeed(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity >= FirstReservedXRegister
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: null, Arguments: [Expr.Call
                        {
                            DynamicRemote: false, Module: not null, Arguments: [
                                    Expr.Fun { SelfName: null } closure,
                                    var seed,
                                    Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] } collect]
                        } reduce]
                    } finish
                } clause]
                || !HasUnconditionalParameters(clause) || !HasOrdinaryClosedTryTarget(finish)
                || !TryFoldSourceConstant(seed, out var initial)
                || !TryResolveOrdinaryCallTarget(collect, out _) || !TryResolveOrdinaryCallTarget(reduce, out _))
            {
                return false;
            }

            var scope = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            int input = Array.FindIndex(scope, item => item.Name == argument.Name);
            if (input < 0 || scope.Any(IsWildcard) || !DistinctBindings(scope))
            {
                return false;
            }

            var registers = scope.Select((parameter, index) => (parameter.Name, index))
                .ToDictionary(item => item.Name, item => item.index, StringComparer.Ordinal);
            int captures = ClosureCaptures.Capture(closure, scope.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count;
            // Only the closure survives the call. A constant has no effects
            // and is materialized directly in its final argument register.
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(captures, function.Arity, 1);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destinationTag: YRegisterTag,
                captureRegisters: registers
            );
            if (input != 0)
            {
                owner.MoveToX0(XRegisterTag, input);
            }
            var at = EmitBranchCall(collect, location);
            owner.EmitConstant(initial, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(reduce, at);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 1, entries[(finish.Function, 1)]), 1, 0);

            return true;
        }

        private bool TryEmitFoldRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 2
                || function.Clauses.Any(row => row.Guard is not null)
                || ReadReferenceFold(function.Clauses[^1]) is not { } fallback)
            {
                return false;
            }

            // Plan each arm before emitting anything. A failed list length
            // test skips the atom column, but a non-list can still enter it.
            var pair = ReadPairFold(function.Clauses[0]);
            var atoms = new List<(Atom Key, Action Emit)>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in function.Clauses.Skip(pair is null ? 0 : 1).SkipLast(1))
            {
                if (ReadCapturedFold(row) is not { } branch || !seen.Add(branch.Key.Name))
                {
                    return false;
                }
                atoms.Add(branch);
            }

            int next = Label();
            int rest = atoms.Count == 0 || pair is null ? next : Label();
            int failure = pair is null ? 0 : Label();
            if (pair is not null)
            {
                owner.EmitNonemptyList(0, next);
                owner.Op(GetTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.EmitNonemptyList(2, rest);
                owner.Op(GetTail, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
                owner.Op(IsNil, LabelTag, rest);
                owner.Operand(XRegisterTag, 2);
                pair.Value.Emit(failure);
                Mark(next);
            }

            for (int index = 0; index < atoms.Count; index++)
            {
                int skip = index + 1 == atoms.Count ? rest : Label();
                var (key, emit) = atoms[index];
                owner.EmitAtomTest(0, key.Name, skip);
                emit();
                Mark(skip);
            }
            fallback();
            if (pair is { } selected)
            {
                EmitBinaryDetailBadMatch(failure, selected.Match, selected.Producer);
            }

            return true;
        }

        private (Expr.Match Match, Expr.Call Producer, Action<int> Emit)? ReadPairFold(Clause row)
        {
            if (row is not
                {
                    Patterns: [AliasPattern alias, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.List { Items: [Pattern.Variable first, Pattern.Variable second], Tail: null },
                            Value: Expr.Call { Arguments: [Expr.Variable list, Expr.Variable context] } producer
                        } match,
                        Expr.Match
                        {
                            Pattern: Pattern.Variable joined,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.List
                                {
                                    Items: [Expr.Variable head],
                                    Tail: Expr.Call { Arguments: [Expr.Variable tail] } map
                                }]
                            } combine
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable seed,
                                Expr.Call
                            {
                                Arguments: [
                                    Expr.List { Items: [var prefix], Tail: Expr.Variable original },
                                    Expr.List { Items: [var start, Expr.Variable middle, var end], Tail: null }]
                            } zip]
                        } reduce]
                    }
                }
                || !TryReadPatternAlias(alias, out var keys, out var shape)
                || shape is not Pattern.List { Items: [var a, var b], Tail: null }
                || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                || !DistinctBindings(
                    keys,
                    input,
                    first,
                    second,
                    joined
                )
                || list.Name != keys.Name || context.Name != input.Name || head.Name != first.Name || tail.Name != second.Name
                || seed.Name != input.Name || original.Name != keys.Name || middle.Name != joined.Name
                || !TryFoldSourceConstant(prefix, out var tag) || !TryFoldSourceConstant(start, out var left)
                || !TryFoldSourceConstant(new Expr.List([end], null), out var right)
                || !HasOrdinaryClosedTryTarget(producer) || !HasOrdinaryClosedTryTarget(map)
                || localFunctions[(producer.Function, 2)] is not
                {
                    HasProperListResult: true, RecursiveGenerator.Qualifiers: [ComprehensionQualifier.Generator
                    { Pattern: Erlang.Pattern.Variable, Strict: false }]
                }
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(zip, out _)
                || !TryResolveOrdinaryCallTarget(reduce, out _)
                || ClosureCaptures.Capture(closure, new[] { keys, input, first, second, joined }
                    .ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count != 0)
            {
                return null;
            }

            return (match, producer, Emit);

            void Emit(int failure)
            {
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                var at = EmitBranchCall(producer, location);
                // The unfiltered mapper cannot return nil for a two-cell input.
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitNonemptyList(1, failure);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.Op(IsNil, LabelTag, failure);
                owner.EmitTypedRegister(1, ProperListTypeBits);
                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(map, at);
                EmitOwnedRecordHeap(2, 1);
                owner.Op(PutList, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitFrameInitialization(0, 1);
                at = EmitBranchCall(combine, at);

                owner.EmitClosureAllocation(6, 1, 1);
                EmitGeneralClosure(closure, heapChecked: true, destinationTag: YRegisterTag);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(tag);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                EmitFormattingSingleton(XRegisterTag, 0, right);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(left);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 2);
                at = EmitBranchCall(zip, at);
                ReloadOutgoingY(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(1, 0);
                EmitBranchTail(reduce, 2, at);
            }
        }

        private (Atom Key, Action Emit)? ReadCapturedFold(Clause row)
        {
            if (row is not
                {
                    Patterns: [AliasPattern alias, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable saved,
                            Value: Expr.Call { Arguments: [var literal, Expr.Variable first] } read
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable items,
                            Value: Expr.Call { Arguments: [Expr.Variable second] } collect
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable initial,
                            Value: Expr.Call { Arguments: [Expr.Variable index, Expr.Variable third] } fetch
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable transformed,
                            Value: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable argument] } map] } combine
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable output,
                            Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } closure,
                                Expr.Variable seed, Expr.Variable source]
                            } reduce, Expr.Variable context]
                        } finish]
                    }
                }
                || !TryReadPatternAlias(alias, out var key, out var shape)
                || shape is not Pattern.Literal { Value: Atom tag }
                || !DistinctBindings(
                    input,
                    key,
                    saved,
                    items,
                    initial,
                    transformed
                )
                || first.Name != input.Name || second.Name != input.Name || third.Name != input.Name
                || index.Name != key.Name || output.Name != key.Name || context.Name != input.Name
                || argument.Name != initial.Name || seed.Name != initial.Name || source.Name != items.Name
                || !TryFoldSourceConstant(literal, out var lookup)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !TryResolveOrdinaryCallTarget(combine, out _) || !TryResolveOrdinaryCallTarget(reduce, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            var bindings = new[] { input, key, saved, items, initial, transformed }
                .ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, bindings);
            if (captures.Count != 2 || !captures.ContainsKey(saved.Name) || !captures.ContainsKey(transformed.Name))
            {
                return null;
            }

            return (tag, Emit);

            void Emit()
            {
                EmitFrameAllocation(2, 4);
                EmitFrameInitialization(0, 3);
                SaveOutgoingX(1, 3);
                owner.EmitConstant(lookup, 0);
                var at = EmitBranchCall(read, location);
                SaveOutgoingX(0, 2);
                ReloadOutgoingY(3, 0);
                at = EmitBranchCall(collect, at);
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(3, 1);
                owner.EmitConstant(tag, 0);
                at = EmitBranchCall(fetch, at);
                SaveOutgoingX(0, 0);
                at = EmitBranchCall(map, at);
                at = EmitBranchCall(combine, at);

                // Capture the last call directly from X0 alongside the older
                // value that crossed all intermediate calls in the frame.
                var previous = variables;
                variables = new(StringComparer.Ordinal) { [saved.Name] = 2 };
                try
                {
                    owner.EmitClosureAllocation(captures.Count, 1, 1);
                    EmitGeneralClosure(
                        closure,
                        heapChecked: true,
                        captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [transformed.Name] = 0 }
                    );
                }
                finally
                {
                    variables = previous;
                }

                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 2);
                EmitRangeTrim(3, 1);
                at = EmitBranchCall(reduce, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 2);
                owner.EmitConstant(tag, 0);
                EmitBranchTail(finish, 1, at);
            }
        }

        private Action? ReadReferenceFold(Clause row)
        {
            if (row is not
                {
                    Patterns: [Pattern.Variable key, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable rows,
                            Value: Expr.Call { Arguments: [var literal, Expr.Variable first] } fetch
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable values,
                            Value: Expr.Call { Arguments: [Expr.Variable list, Expr.Variable field] } map
                        },
                        Expr.Call
                        {
                            Arguments: [Expr.Variable output,
                            Expr.Call
                            {
                                Arguments: [Expr.FunctionReference reference,
                                Expr.Call { Arguments: [Expr.Variable index, Expr.Variable second] } read,
                                Expr.Variable source]
                            } reduce, Expr.Variable context]
                        } finish]
                    }
                }
                || !DistinctBindings(
                    key,
                    input,
                    rows,
                    values
                ) || first.Name != input.Name || second.Name != input.Name
                || list.Name != rows.Name || field.Name != key.Name || output.Name != key.Name || index.Name != key.Name
                || source.Name != values.Name || context.Name != input.Name || !TryFoldSourceConstant(literal, out var lookup)
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(reduce, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(2, 4);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 2);
                SaveOutgoingX(0, 3);
                owner.EmitConstant(lookup, 0);
                var at = EmitBranchCall(fetch, location);
                ReloadOutgoingY(3, 1);
                at = EmitBranchCall(map, at);

                owner.EmitClosureAllocation(0, 1, 1);
                owner.EmitDeclaredFunctionReference(
                    reference,
                    entry,
                    1,
                    YRegisterTag
                );
                ReloadOutgoingY(3, 2);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(2, 1);
                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(read, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(2, 2);
                at = EmitBranchCall(reduce, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 0);
                EmitBranchTail(finish, 2, at);
            };
        }

        // A named fun, a tuple of constants and non-failing BIFs, or a
        // projection from a proven record introduces no intervening call.
        // Keep the incoming arguments in X until the parallel tail shuffle.
        private bool TryEmitOutgoingValues(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row)
                || function.Arity < 1 || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (row.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Variable source }, Expr.Call use]
                })
            {
                return TryEmitProvenFieldArguments(
                    function,
                    inputs,
                    tuple,
                    source,
                    use
                );
            }

            if (row.Body is not Expr.Call call || call.Arguments.Count != inputs.Length + 1
                || !BindActionCall(ref call) || call.Module == ErlangModuleNames.Module
                || !DistinctBindings(inputs))
            {
                return false;
            }

            int free = inputs.Length;
            int destination = 0;
            while (destination < free && call.Arguments[destination] is Expr.Variable parameter
                && parameter.Name == inputs[destination].Name)
            {
                destination++;
            }

            if (!MatchesVariables(call.Arguments.Skip(destination + 1).ToArray(), inputs.Skip(destination).ToArray()))
            {
                return false;
            }

            var extra = call.Arguments[destination];
            if (extra is Expr.FunctionReference reference && destination > 0 && destination < free
                && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
            {
                owner.EmitClosureAllocation(0, free, 1);
                owner.EmitDeclaredFunctionReference(reference, entry, free);
            }
            else if (destination != free || extra is Expr.RecordConstruction { Wildcard: not null }
                || ExpandTuple(extra) is not { } product
                || !TryEmitInvariantTupleArgument(product, free))
            {
                return false;
            }

            if (destination != free)
            {
                var moves = new List<(int Destination, int Source)> { (destination, free) };
                for (int i = destination; i < free; i++)
                {
                    moves.Add((i + 1, i));
                }

                owner.EmitOrderedTailMoves(moves, []);
            }

            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitInvariantTupleArgument(Expr.Tuple tuple, int destination)
        {
            var fields = new List<Term?>();
            foreach (var value in tuple.Items)
            {
                if (value is Expr.Call { Function: AutoImportNames.Self, Arguments: [], DynamicRemote: false } self
                    && owner.ResolvesErlangBif(self))
                {
                    fields.Add(null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(value, out var item))
                {
                    fields.Add(item);
                }
                else
                {
                    return false;
                }
            }

            if (!fields.Contains(null))
            {
                return false;
            }

            EmitOwnedRecordHeap(fields.Count + 1, destination);
            EmitZeroGuardBif(AutoImportNames.Self, destination);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, destination);
            foreach (var field in fields)
            {
                if (field is null)
                {
                    owner.Operand(XRegisterTag, destination);
                }
                else
                {
                    owner.LiteralOperand(field);
                }
            }

            return true;
        }

        private bool TryEmitProvenFieldArguments(
            FunctionDefinition function,
            Erlang.Pattern.Variable[] inputs,
            Erlang.Pattern.Tuple tuple,
            Expr.Variable source,
            Expr.Call call
        )
        {
            if (ReadEventRecord(tuple) is not { Fields.Count: > 0 } record
                || !BindActionCall(ref call) || call.Module == ErlangModuleNames.Module
                || !DistinctBindings(inputs) || inputs.Any(v => record.Fields.ContainsKey(v.Name))
                || inputs.Length + record.Fields.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int basis = Array.FindIndex(inputs, parameter => parameter.Name == source.Name);
            var arguments = call.Arguments.OfType<Expr.Variable>().Select(v => v.Name).ToArray();
            if (basis < 0 || arguments.Length != call.Arguments.Count || arguments.Distinct(StringComparer.Ordinal).Count() != arguments.Length
                || !record.Fields.Keys.All(arguments.Contains) || !HasProvenRecordInput(
                    function,
                    basis,
                    record.Tag.Name,
                    record.Count
                ))
            {
                return false;
            }

            // The final extraction can consume the tuple if there is no
            // later read. Otherwise keep its register in the permutation.
            var registers = inputs.Select((v, i) => (v.Name, i)).ToDictionary(pair => pair.Name, pair => pair.i, StringComparer.Ordinal);
            var fields = record.Fields.OrderBy(pair => pair.Value).ToArray();
            bool retain = arguments.Contains(source.Name);
            for (int i = 0; i < fields.Length; i++)
            {
                int target = !retain && i == fields.Length - 1 ? basis : inputs.Length + i;
                registers.Add(fields[i].Key, target);
            }

            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < arguments.Length; i++)
            {
                if (!registers.TryGetValue(arguments[i], out int register))
                {
                    return false;
                }

                if (register != i)
                {
                    moves.Add((i, register));
                }
            }

            foreach (var field in fields)
            {
                owner.EmitTuplePart(basis, field.Value, registers[field.Key]);
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitBoundClosureArgumentTail(FunctionDefinition function)
        {
            if (TryEmitOutgoingValues(function) || TryEmitFoldRows(function))
            {
                return true;
            }

            if (TryEmitCapturedDifference(function) || TryEmitRetainedClosureWithSeed(function))
            {
                return true;
            }

            // Propagate a single-use binding before assigning registers.
            // The original fun remains visible to the result type decision
            // below. At the instruction level the annotation is already lost.
            if (function.Clauses is [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable binding,
                            Value: Expr.Fun { SelfName: null } bound
                        }, Expr.Call { DynamicRemote: false } use]
                    }
                } single] && !IsWildcard(binding)
                && single.Patterns.All(pattern => pattern is Pattern.Variable variable && variable.Name != binding.Name))
            {
                var positions = use.Arguments.Select((argument, index) => (argument, index))
                    .Where(pair => pair.argument is Expr.Variable name && name.Name == binding.Name)
                    .Select(pair => pair.index).ToArray();
                if (positions is [int position])
                {
                    var arguments = use.Arguments.ToArray();
                    arguments[position] = bound;

                    return TryEmitForwardedClosureArgumentTail(function with { Clauses = [single with { Body = use with { Arguments = arguments } }] });
                }
            }

            return false;
        }

        private bool TryEmitForwardedClosureArgumentTail(FunctionDefinition function, int? failure = null)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Body: Expr.Call call } clause]
                || function.Arity == 0 || call.Arguments.Count <= function.Arity
                || call.Arguments.Count >= FirstReservedXRegister
                || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var incoming = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(incoming))
            {
                return false;
            }

            // Retain every incoming argument in its original register through
            // the heap check. The new closure can be placed immediately after
            // the live prefix even if it precedes the final argument in source.
            int slot = 0;
            while (slot < incoming.Length && call.Arguments[slot] is Expr.Variable forwarded
                && forwarded.Name == incoming[slot].Name)
            {
                slot++;
            }

            if (slot < incoming.Length - 1
                || call.Arguments[slot] is not Expr.Fun { SelfName: null } closure
                || slot < incoming.Length && (call.Arguments[slot + 1] is not Expr.Variable last
                    || last.Name != incoming[^1].Name)
                || !TryResolveOrdinaryCall(call, out string? module, preparedArgument: slot)
                || module == ErlangModuleNames.Module)
            {
                return false;
            }

            var extra = new List<(int Destination, Term Value)>();
            for (int i = incoming.Length + 1; i < call.Arguments.Count; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[i], out var value))
                {
                    return false;
                }

                extra.Add((i, value));
            }

            var bindings = incoming.ToDictionary(parameter => parameter.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(closure, bindings).Count != 0)
            {
                return false;
            }

            // A fun_type annotation for a constrained result separates the
            // make_fun from the swap. An identity exit leaves them adjacent
            // and beam_block:swap_opt_block can retarget the definition.
            bool identity = slot == incoming.Length - 1 && extra.Count == 0
                && closure.Clauses is [.., { Guard: null, Body: Expr.Variable result } fallback]
                && HasUnconditionalParameters(fallback)
                && fallback.Patterns.OfType<Erlang.Pattern.Variable>().Any(parameter =>
                    !IsWildcard(parameter) && parameter.Name == result.Name);
            if (clause.Guard is not null)
            {
                if (!identity || failure is not int reject
                    || ReadEntryTypeGuard(clause, clause.Guard) is not (var test, var input))
                {
                    return false;
                }

                EmitProjectionTest(test, input, reject);
            }

            if (identity)
            {
                owner.EmitClosureAllocation(0, incoming.Length, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    slot,
                    XRegisterTag,
                    incoming.Length
                );
                EmitGeneralClosure(closure, heapChecked: true, destination: slot);
                EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);

                return true;
            }

            int destination = incoming.Length;
            owner.EmitClosureAllocation(0, destination, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: destination);
            owner.EmitOrderedTailMoves(slot == destination ? [] : [(slot, destination), (destination, slot)], extra);
            EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);

            return true;
        }

        private bool TryEmitProjectedReferenceTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Call
                    {
                        Arguments: [var first, Expr.FunctionReference reference, ..]
                    } call
                }]
                || call.Arguments.Count >= FirstReservedXRegister
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(call, out string? module) || module == ErlangModuleNames.Module)
            {
                return false;
            }

            Expr.Call? element = first as Expr.Call;
            if (element is not null && (!IsElementGuardCall(element) || !owner.ResolvesErlangBif(element)
                || element.Arguments[0] is not Expr.Literal { Value: Integer }))
            {
                return false;
            }

            if ((element is null ? first : element.Arguments[1]) is not Expr.Variable input
                || input.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            var path = pattern is Pattern.Tuple tuple ? ReadTaggedProjection(tuple, input.Name) : null;
            if (path is null && (pattern is not Pattern.Variable parameter || parameter.Name != input.Name))
            {
                return false;
            }

            var constants = new List<(int Destination, Term Value)>();
            for (int index = 2; index < call.Arguments.Count; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[index], out Term value))
                {
                    return false;
                }

                constants.Add((index, value));
            }

            // Keep the original X0 for function_clause until the final head test succeeds.
            if (path is not null)
            {
                int failure = owner.nextLabel - 2;
                int source = 0;
                for (int index = 0; index < path.Count; index++)
                {
                    var (tag, arity, field) = path[index];
                    owner.Op(IsTaggedTuple, LabelTag, failure);
                    owner.Operand(XRegisterTag, source);
                    owner.Operand(BeamWire.UnsignedTag, arity);
                    owner.LiteralOperand(tag);
                    int destination = index == path.Count - 1 ? 0 : 1;
                    owner.EmitTuplePart(source, field, destination);
                    source = destination;
                }
            }

            BeamSourceLocation previous = location;
            if (element is not null)
            {
                owner.EmitCallLine(element, location);
                EmitElementInstruction(failure: 0);
                owner.LiteralOperand(((Expr.Literal)element.Arguments[0]).Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                previous = CallLocation(element, location);
            }

            // Only X0 crosses the heap check. Building a local reference does not clobber it.
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 1);
            owner.EmitOrderedTailMoves([], constants);
            EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count, previous);

            return true;
        }

        private bool TryEmitDeclaredReferenceArgumentTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } incoming],
                    Body: Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [Expr.FunctionReference, Expr.Variable forwarded]
                    } call
                }]
                || forwarded.Name != incoming.Name
                || ReadEntryCall(call, [incoming.Name], allowFunctionArgument: true) is not
                {
                    Module: not ErlangModuleNames.Module,
                    FunctionArgument: { } reference,
                } tail)
            {
                return false;
            }

            // beam_ssa_codegen emits fun_type only for a known result.
            // With no annotation between make_fun and the swap, beam_block
            // can move the incoming argument first and write directly to X0.
            var key = (reference.Reference.Name, reference.Reference.Arity);
            bool untyped = !owner.IsDeclaredNative(key) && localFunctions.TryGetValue(key, out var target)
                && target.Clauses.All(row => HasOpaqueCallResult(row.Body));
            owner.EmitClosureAllocation(0, 1, 1);
            if (untyped)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitDeclaredFunctionReference(reference.Reference, reference.Entry, 0);
            }
            else
            {
                owner.EmitDeclaredFunctionReference(reference.Reference, reference.Entry, 1);
                owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            }

            EmitRegisterTailTarget(call with { Module = tail.Module }, call.Arguments.Count);

            return true;
        }

        private static bool HasOpaqueCallResult(Expr expression)
        {
            Expr last = expression is Expr.Sequence sequence ? sequence.Items[^1] : expression;

            return last is Expr.Call { DynamicRemote: false, Module: { } module } && HasOpaqueExternalResult(module);
        }

        private bool TryEmitRegisterCapturedClosure(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Fun { SelfName: null } closure } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var registers = clause.Patterns.Cast<Pattern.Variable>()
                .Select((parameter, register) => (parameter.Name, Register: register))
                .Where(parameter => parameter.Name != VariableScopeNames.Wildcard)
                .ToDictionary(parameter => parameter.Name, parameter => parameter.Register, StringComparer.Ordinal);
            // beam_core_to_ssa builds the free set before the lifted
            // parameter suffix exists. Captured entry arguments retain their
            // original identifiers and precede this lambda's local arguments.
            var previous = entryCaptureOrder;
            if (previous is null && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && recursiveClosure is { SourceLambda: { SelfName: null } source, LexicalOwner: { } lexical, CaptureCount: > 0 } lifted)
            {
                int local = function.Arity - lifted.CaptureCount;
                var outer = registers.Where(pair => pair.Value >= local).ToArray();
                if (outer.Length == lifted.CaptureCount && lexical.Clauses.Any(row => HasUnconditionalParameters(row)
                    && LocalFunctionEntries.Walk(row.Body).Any(value => ReferenceEquals(value, source))
                    && outer.All(pair => row.Patterns.OfType<Erlang.Pattern.Variable>().Any(arg => arg.Name == pair.Key))))
                {
                    entryCaptureOrder = outer.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                }
            }
            EmitGeneralClosure(closure, captureRegisters: registers);
            entryCaptureOrder = previous;
            owner.instructions.WriteByte(Return);

            return true;
        }

        private void RecordCapturedFunctionGuards(
            FunctionDefinition parent,
            Expr.Fun closure,
            IReadOnlyList<string> captures
        )
        {
            if (captures.Count == 0 || !CanUseEntryTypeFacts() || closure.SelfName is not null)
            {
                return;
            }

            // Only successful guards on the lexical path to this creation
            // constrain captures. A sibling clause or a different fun does not.
            foreach (Clause clause in parent.Clauses)
            {
                VisitClause(clause);
            }

            void VisitClause(Clause clause)
            {
                if (clause.Guard is Expr.Call { Arguments: [Expr.Variable variable, ..] } guard
                    && captures.Contains(variable.Name) && owner.ResolvesErlangBif(guard)
                    && guard.Function == AutoImportNames.IsFunction && !guard.DynamicRemote
                    && guard.Arguments.Count is 1 or 2 && ContainsCreation(clause.Body))
                {
                    if (guard.Arguments.Count == 1)
                    {
                        RecordUses(variable.Name, null);
                    }
                    else if (guard.Arguments[1] is Expr.Literal { Value: Integer arity }
                        && arity.Value >= 0 && arity.Value <= BeamWire.MaximumArity)
                    {
                        RecordUses(variable.Name, (int)arity.Value);
                    }
                }

                VisitBranches(clause.Body);
            }

            void VisitBranches(Expr expression)
            {
                if (expression is Expr.Case choice)
                {
                    foreach (Clause branch in choice.Clauses)
                    {
                        VisitClause(branch);
                    }

                    return;
                }

                if (expression is Expr.If conditional)
                {
                    foreach (Clause branch in conditional.Clauses)
                    {
                        VisitClause(branch);
                    }

                    return;
                }

                if (!StartsScope(expression))
                {
                    foreach (Expr child in LocalFunctionEntries.Children(expression))
                    {
                        VisitBranches(child);
                    }
                }
            }

            bool ContainsCreation(Expr expression) =>
                ReferenceEquals(expression, closure)
                || !StartsScope(expression) && LocalFunctionEntries.Children(expression).Any(ContainsCreation);

            static bool StartsScope(Expr expression) =>
                expression is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension;

            void RecordUses(string name, int? arity)
            {
                foreach (Clause clause in closure.Clauses)
                {
                    if (!clause.Patterns.SelectMany(Semantics.Variables).Contains(name))
                    {
                        VisitUses(clause.Body);
                    }
                }

                void VisitUses(Expr expression)
                {
                    if (StartsScope(expression))
                    {
                        return;
                    }

                    if (expression is Expr.Apply { Function: Expr.Variable target } apply && target.Name == name)
                    {
                        if (arity == apply.Arguments.Count)
                        {
                            owner.provenCallbackSites.Add(apply);
                        }
                        else
                        {
                            owner.functionOnlyCallbackSites.Add(apply);
                        }
                    }

                    foreach (Expr child in LocalFunctionEntries.Children(expression))
                    {
                        VisitUses(child);
                    }
                }
            }
        }

        private void EmitGeneralClosure(
            Expr.Fun function,
            bool emitCapturedFailure = false,
            bool heapChecked = false,
            int destination = 0,
            IReadOnlyDictionary<string, Term>? captureConstants = null,
            string? x0Capture = null,
            int destinationTag = XRegisterTag,
            IReadOnlyDictionary<string, int>? captureRegisters = null
        )
        {
            var bindings = variables.ToDictionary(entry => entry.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            foreach (string binding in (captureConstants?.Keys ?? []).Concat(captureRegisters?.Keys ?? []))
            {
                bindings.TryAdd(binding, Nil.Value);
            }

            if (x0Capture is not null)
            {
                bindings.TryAdd(x0Capture, Nil.Value);
            }

            var captures = ClosureCaptures.Capture(function, bindings).Keys.OrderBy(name =>
                entryCaptureOrder?.TryGetValue(name, out int order) == true
                    ? (Local: false, Order: order)
                    : (Local: entryCaptureOrder is not null, Order: captureRegisters?.GetValueOrDefault(name) ?? variables[name])).ToArray();
            if (HasOrderedNestedCaptures(function, captures))
            {
                Array.Sort(captures, (a, b) => MapKeyOrder.Compare(Term.A(a), Term.A(b)));
            }
            else if (UsesCoreNamedCallCaptureOrder(function, captures))
            {
                Array.Sort(captures, StringComparer.Ordinal);
            }
            else
            {
                if (!TryOrderProjectedCaptures(function, captures))
                {
                    OrderInlineCallCaptures(function, captures);
                }
            }

            int declaredArity = function.Clauses[0].Patterns.Count;
            int arity = declaredArity + captures.Length;
            if (arity > BeamWire.MaximumArity)
            {
                throw new NotSupportedException(UnsupportedExpression(function));
            }

            var lexicalOwner = parentFunction!;
            RecordCapturedFunctionGuards(lexicalOwner, function, captures);
            int ordinal = function.CoreOrdinal ?? anonymousOrdinal++;
            string name = function.SelfName is { } self
                ? FormattableString.Invariant($"-{lexicalOwner.Name}/{lexicalOwner.Arity}-{self}/{declaredArity}-{ordinal}-")
                : owner.ReadSsaClosureName(lexicalOwner, function, ordinal) ?? AnonymousClosureName(lexicalOwner, ordinal);
            var clauses = function.Clauses.Select(clause =>
            {
                // A fun head binds its own names. Keep the capture slot for other clauses.
                var shadowed = captures.Length != 0
                    && !clause.Patterns.SelectMany(LocalFunctionEntries.PatternExpressions).Any()
                    ? clause.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal)
                    : null;

                return clause with
                {
                    Patterns = [.. clause.Patterns, .. captures.Select(capture =>
                        new Pattern.Variable(shadowed?.Contains(capture) == true ? VariableScopeNames.Wildcard : capture))]
                };
            }).ToArray();
            BeamSourceLocation source = function.DeclarationLine == 0 ? location : new(function.DeclarationFile, function.DeclarationLine);
            var lifted = new FunctionDefinition(name, arity, clauses);

            if (!heapChecked)
            {
                int live = captureRegisters is null ? 0
                    : captures.Select(name => captureRegisters[name]).DefaultIfEmpty(-1).Max() + 1;
                owner.EmitClosureAllocation(captures.Length, live, 1);
            }
            owner.Op(MakeFun, BeamWire.UnsignedTag, owner.closures.Count);
            owner.Operand(destinationTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, captures.Length);
            foreach (string capture in captures)
            {
                if (captureConstants?.TryGetValue(capture, out Term? constant) == true)
                {
                    owner.LiteralOperand(constant);
                }
                else if (captureRegisters?.TryGetValue(capture, out int register) == true)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else if (capture == x0Capture)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, variables[capture]);
                }
            }
            bool entryPatternFailure = captures.Length != 0 && function.SelfName is null
                && CanRejectClosureTupleAtEntry(function);
            string? failure = null;
            if (entryPatternFailure || captures.Length != 0 && (function.SelfName is null || emitCapturedFailure)
                && !function.Clauses.Any(clause => clause.Guard is null && HasUnconditionalParameters(clause)))
            {
                if (owner.recursiveClosureFailureOrdinals.TryGetValue(
                    (lexicalOwner.Name, lexicalOwner.Arity, ordinal), out int plannedFailure
                ))
                {
                    failure = FormattableString.Invariant(
                        $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{plannedFailure}-"
                    );
                }
                else if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && !owner.UsesSourceInlining
                    && ReadCallbackFailureOrdinal(lexicalOwner, function) is int reserved)
                {
                    failure = FormattableString.Invariant(
                        $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{reserved}-"
                    );
                }
                else if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && !owner.UsesSourceInlining
                    && HasEarlierClosureFailureReservation(lexicalOwner, function, ordinal))
                {
                    const int reservedAfterFirstFailure = 1;
                    failure = FormattableString.Invariant(
                        $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{reservedAfterFirstFailure}-"
                    );
                }
                else
                {
                    do
                    {
                        failure = FormattableString.Invariant(
                            $"-{lexicalOwner.Name}/{lexicalOwner.Arity}-inlined-{anonymousFailureOrdinal++}-"
                        );
                    }
                    while (owner.closures.Any(closure => closure.GuardFailure == failure));
                }
            }

            owner.closures.Add(new(
                name,
                null,
                source,
                captures.Length,
                null,
                GuardFailure: failure,
                General: lifted,
                LexicalOwner: lexicalOwner,
                SelfName: function.SelfName,
                EntryPatternFailure: entryPatternFailure,
                RequiresSelfValue: ClosureCaptures.RequiresSelfValue(function)
            )
            { SourceLambda = function });
        }

        private bool UsesCoreNamedCallCaptureOrder(Expr.Fun closure, IReadOnlyList<string> captures)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || captures.Count != 2
                || captures.Any(name => !name.All(char.IsAscii)) || parentFunction is not { } lexicalOwner
                || owner.SourceModule?.DeclaredFunctions.FirstOrDefault(function =>
                    function.Name == lexicalOwner.Name && function.Arity == lexicalOwner.Arity)?.Clauses is not
                    [{ Guard: null, Body: Expr.Sequence sequence } source])
            {
                return false;
            }

            var parameters = source.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            if (captures.Any(parameters.Contains))
            {
                return false;
            }

            var boundCalls = new HashSet<string>(StringComparer.Ordinal);
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            string? callback = null;
            for (int index = 0; index + 1 < sequence.Items.Count; index++)
            {
                if (sequence.Items[index] is Expr.Match
                    { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding } match)
                {
                    if (match.Value is Expr.Fun { SelfName: null } sourceClosure
                        && sourceClosure.DeclarationLine == closure.DeclarationLine)
                    {
                        if (callback is not null || !captures.All(boundCalls.Contains))
                        {
                            return false;
                        }

                        callback = binding.Name;
                    }
                    else if (match.Value is Expr.Call { DynamicRemote: false })
                    {
                        boundCalls.Add(binding.Name);
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(match.Value, out Term value, constants))
                    {
                        constants.TryAdd(binding.Name, value);
                    }
                }
                else if (callback is not null && sequence.Items[index] is Expr.ListComprehension
                {
                    Items: [Expr.Apply { Function: Expr.Variable callable, Arguments: [Expr.Variable item] }],
                    Qualifiers: [ComprehensionQualifier.Generator
                    { Strict: false, Pattern: Pattern.Variable generator, Source: var list }]
                } && callable.Name == callback && item.Name == generator.Name
                    && AttributeLiteral.TryNormalizeConstant(list, out Term literal, constants) && literal is Cons)
                {
                    // No Core alpha-renaming is needed for the two dominating
                    // call result names. beam_core_to_ssa uses an ordered set
                    // of free names when adding those arguments to the lifted fun.
                    return true;
                }
            }

            return false;
        }

        private bool TryEmitEntryClosureTail(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                        Value: Expr.Call prefix
                    },
                        Expr.Call tail
                    ]
                })
            {
                return false;
            }

            int argument = Enumerable.Range(0, tail.Arguments.Count)
                .FirstOrDefault(index => tail.Arguments[index] is Expr.Fun, -1);
            if (argument < 0 || tail.Arguments.Count >= FirstReservedXRegister
                || tail.Arguments[argument] is not Expr.Fun { SelfName: null } closure)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(result.Name, StringComparer.Ordinal)
                || ReadEntryCall(prefix, parameters) is not { } first
                || ReadEntryCall(
                    tail,
                    [result.Name],
                    parameters,
                    preparedOperand: argument
                ) is not { } continuation)
            {
                return false;
            }

            var bindings = parameters.Append(result.Name).Where(name => name != VariableScopeNames.Wildcard)
                .ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, bindings).Keys.ToHashSet(StringComparer.Ordinal);
            if (closure.Clauses[0].Patterns.Count + captures.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            var constants = parentFunction is { Clauses: [var original] } function && ReferenceEquals(original, clause)
                ? ReadPrivateBranchConstants(function, parameters, captures) : null;
            var loads = continuation.SavedInputs ?? [];
            int[] saved = Enumerable.Range(0, parameters.Length).Reverse()
                .Where(index => loads.Any(load => load.Source == index)
                    || captures.Contains(parameters[index]) && constants?.ContainsKey(parameters[index]) != true)
                .ToArray();
            var slots = new Dictionary<int, int>();
            int live = Math.Max(EntryCallLiveCount(first, parameters), saved.DefaultIfEmpty(-1).Max() + 1);
            EmitFrameAllocation(live, saved.Length);
            var previousVariables = variables;
            var previousOrder = entryCaptureOrder;
            variables = new(StringComparer.Ordinal);
            entryCaptureOrder = parameters.Append(result.Name).Select((name, index) => (name, index))
                .Where(parameter => captures.Contains(parameter.name))
                .ToDictionary(parameter => parameter.name, parameter => parameter.index, StringComparer.Ordinal);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                int input = saved[slot];
                slots.Add(input, slot);
                variables.Add(parameters[input], slot);
                owner.MoveRegister(
                    XRegisterTag,
                    input,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(first);
            bool capturesResult = captures.Contains(result.Name);
            bool keepsResult = capturesResult || tail.Arguments.OfType<Expr.Variable>().Any(variable => variable.Name == result.Name);
            int destination = argument == 0 && keepsResult ? 1 : argument;
            owner.EmitClosureAllocation(captures.Count, keepsResult ? 1 : 0, 1);
            EmitGeneralClosure(
                closure,
                heapChecked: true,
                destination: destination,
                captureConstants: constants,
                x0Capture: capturesResult ? result.Name : null
            );
            var moves = destination == argument ? continuation.Moves : [.. continuation.Moves, (argument, destination)];
            owner.EmitOrderedTailMoves(moves, continuation.Constants,
                loads.Select(load => (load.Destination, slots[load.Source])).ToList());
            EmitPreparedFrameTail(continuation, CallLocation(prefix, location), saved.Length);
            variables = previousVariables;
            entryCaptureOrder = previousOrder;

            return true;
        }

        private bool TryEmitCapturedDifference(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 2 }
                || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable items, Pattern.Variable state,
                        Pattern.Variable captureA, Pattern.Variable captureB],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable first,
                        Expr.Binary { Operator: ErlangOperators.SubtractList, Left: Expr.Variable source, Right: Expr.Variable excluded },
                        Expr.Variable retained, Expr.Variable last]
                        } tail
                    }]
                || !DistinctBindings(
                    key,
                    items,
                    state,
                    captureA,
                    captureB
                ) || !HasOrdinaryClosedTryTarget(tail)
                || first.Name != key.Name || source.Name != items.Name || last.Name != state.Name
                || !(excluded.Name == captureA.Name && retained.Name == captureB.Name
                    || excluded.Name == captureB.Name && retained.Name == captureA.Name))
            {
                return false;
            }

            // Lifted captures are appended to the formal arguments. Preserve
            // the surviving capture and the two operands of the continuation.
            int removed = excluded.Name == captureA.Name ? 3 : 4;
            int kept = retained.Name == captureA.Name ? 3 : 4;
            EmitFrameAllocation(function.Arity, 3);
            SaveOutgoingX(kept, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                removed,
                XRegisterTag,
                1
            );
            Call(ErlangModuleNames.Module, ErlangOperators.SubtractList, 2);
            ReloadOutgoingY(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(tail, 3, location);

            return true;
        }

        private bool HasOrderedNestedCaptures(Expr.Fun closure, string[] captures)
        {
            if (captures.Length != 2 || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || closure.SelfName is not null || parentFunction is not { } parent
                || owner.SourceModule?.DeclaredFunctions.FirstOrDefault(definition =>
                    definition.Name == parent.Name && definition.Arity == parent.Arity) is not { } original)
            {
                return false;
            }

            // Free call results in a single sequential scope keep their Core
            // names. Entry bindings and shadowed names use the ordinary plan.
            var rows = original.Clauses.Where(row => row.Guard is null && row.Body is Expr.Sequence
            { Items: [.., Expr.Call final] } && final.Arguments.OfType<Expr.Call>()
                    .SelectMany(call => call.Arguments).OfType<Expr.Fun>()
                    .Any(fun => fun.DeclarationLine == closure.DeclarationLine)).ToArray();
            if (rows is not [{ Body: Expr.Sequence sequence } selected])
            {
                return false;
            }

            var names = selected.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            var results = new HashSet<string>(StringComparer.Ordinal);
            foreach (var expression in sequence.Items.SkipLast(1))
            {
                if (expression is not Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call { DynamicRemote: false } }
                    || !names.Add(binding.Name))
                {
                    return false;
                }
                results.Add(binding.Name);
            }

            return captures.All(results.Contains);
        }

        private bool TryEmitCapturedClosureEntry(FunctionDefinition function)
        {
            if (recursiveClosure?.GuardFailure is null || recursiveClosure.SelfName is not null
                || function.Clauses.Any(clause => !CanReturnFromRegisters(clause)))
            {
                return false;
            }

            var clauses = function.Clauses;
            bool guardDispatch = clauses.All(clause => clause.Guard is not null
                && HasUnconditionalParameters(clause) && CanEmitSeparateEntryGuard(clause, clause.Guard));
            int atomRegister = -1;
            var atoms = new List<Atom>();
            if (!guardDispatch)
            {
                foreach (var clause in clauses)
                {
                    var literals = clause.Patterns
                        .Select((pattern, register) => (Pattern: pattern, Register: register))
                        .Where(entry => entry.Pattern is not Erlang.Pattern.Variable).ToArray();
                    if (clause.Guard is not null
                        || literals is not [{ Pattern: Pattern.Literal { Value: Atom atom }, Register: var register }]
                        || atomRegister >= 0 && atomRegister != register || atoms.Contains(atom))
                    {
                        return false;
                    }

                    atoms.Add(atom);
                    atomRegister = register;
                }
            }

            int branchLabels = guardDispatch ? clauses.Count - 1 : atoms.Count > 1 ? atoms.Count : 0;
            var labels = Enumerable.Range(0, branchLabels).Select(_ => Label()).ToArray();
            int failure = Label();
            if (guardDispatch)
            {
                for (int index = 0; index < clauses.Count; index++)
                {
                    var clause = clauses[index];
                    int next = index == labels.Length ? failure : labels[index];
                    EmitEntryGuardPrefix(clause, clause.Guard, next);
                    // On exact equality x0 can already hold the returned value.
                    bool returnsEquivalentFirstArgument = clause.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Variable left, Right: Expr.Variable right
                    } && clause.Body is Expr.Variable value
                        && (left.Name == value.Name && ArgumentRegister(clause, right.Name) == 0
                            || right.Name == value.Name && ArgumentRegister(clause, left.Name) == 0);
                    if (!returnsEquivalentFirstArgument)
                    {
                        owner.EmitBody(clause);
                    }

                    owner.instructions.WriteByte(Return);
                    if (next != failure)
                    {
                        Mark(next);
                    }
                }
            }
            else if (atoms.Count == 1)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, atomRegister);
                owner.LiteralOperand(atoms[0]);
                owner.EmitBody(clauses[0]);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitMembershipSelect(
                    atomRegister,
                    failure,
                    atoms.Select((atom, index) => (Key: (Term)atom, Label: labels[index]))
                        .OrderBy(entry => entry.Key, Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true)))
                );

                for (int index = 0; index < clauses.Count; index++)
                {
                    Mark(labels[index]);
                    owner.EmitBody(clauses[index]);
                    owner.instructions.WriteByte(Return);
                }
            }

            Mark(failure);
            EmitClosureFailureCall(function.Arity - recursiveClosure.CaptureCount);

            return true;

            static bool CanReturnFromRegisters(Clause clause)
            {
                var bindings = new HashSet<string>(StringComparer.Ordinal);
                foreach (var parameter in clause.Patterns.OfType<Pattern.Variable>())
                {
                    if (parameter.Name != VariableScopeNames.Wildcard && !bindings.Add(parameter.Name))
                    {
                        return false;
                    }
                }

                if (AttributeLiteral.TryNormalizeConstant(clause.Body, out _))
                {
                    return true;
                }

                return clause.Body switch
                {
                    Expr.Variable variable => bindings.Contains(variable.Name),
                    Expr.Tuple tuple => tuple.Items.All(IsRegisterOperand),
                    Expr.List { Items: [var head] } list => IsRegisterOperand(head)
                        && (list.Tail is null || IsRegisterOperand(list.Tail)),
                    _ => false
                };

                bool IsRegisterOperand(Expr item) => item is Expr.Variable variable
                    ? bindings.Contains(variable.Name)
                    : item is Expr.Literal { Value: Atom or Nil }
                        || item is Expr.Literal { Value: Integer integer } && integer.Value >= int.MinValue && integer.Value <= int.MaxValue;
            }
        }

        private void EmitClosureFailureCall(int arity, bool framed = false)
        {
            owner.Op(framed ? TailLocalCallWithFrame : TailLocalCall, BeamWire.UnsignedTag, arity);
            guardFailureOperands?.Add(recursiveClosure!.GuardFailure!, checked((int)owner.instructions.Position));
            owner.Operand(LabelTag, 0);
            if (framed)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
        }

        private static bool CanRejectClosureTupleAtEntry(Expr.Fun function)
        {
            if (function.Clauses is not [{ Guard: null } clause]
                || clause.Patterns.Count(pattern => pattern is Pattern.Tuple) != 1
                || !clause.Patterns.All(pattern => pattern is Pattern.Variable { }
                    || pattern is Pattern.Tuple tuple
                    && tuple.Items.Skip(HasTupleTag(tuple, out _) ? 1 : 0).All(item => item is Pattern.Variable)))
            {
                return false;
            }

            var bindings = clause.Patterns.SelectMany(Semantics.Variables).ToArray();

            return bindings.Distinct(StringComparer.Ordinal).Count() == bindings.Length;
        }

        private bool TryEmitEmptyListClosureCallChain(FunctionDefinition function, Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [], Tail: null }, Pattern.Variable parameter],
                    Body: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Fun closure, Expr.Variable input] } first] } tail
                }
                || parameter.Name == VariableScopeNames.Wildcard || input.Name != parameter.Name
                || !TryResolveOrdinaryCall(first, out string? firstModule, preparedArgument: 0)
                || !TryResolveOrdinaryCall(tail, out string? tailModule, preparedArgument: 0)
                || ClosureCaptures.Capture(closure,
                    new Dictionary<string, Term>(StringComparer.Ordinal) { [parameter.Name] = Nil.Value }).Count != 0)
            {
                return false;
            }

            if (!HasProperListEntry(function, 0))
            {
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
            }
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(0, 2, 1);
            variables = new(StringComparer.Ordinal);
            EmitGeneralClosure(closure, heapChecked: true);
            owner.EmitCallLine(first, location);
            Call(firstModule, first.Function, 2);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                tailModule,
                [],
                []
            ), CallLocation(first, location), 0);

            return true;
        }

        private int selfSlot = -1;
        private int selfEntry;
        private int[] selfCaptures = [];

        private void PrepareClosureSelf(int[] arguments, int entry)
        {
            if (recursiveClosure?.SelfName is null)
            {
                return;
            }

            selfEntry = entry;
            selfCaptures = arguments[^recursiveClosure.CaptureCount..];
            if (!recursiveClosure.RequiresSelfValue)
            {
                return;
            }

            owner.EmitClosureAllocation(selfCaptures.Length, 0, 1);
            owner.Op(MakeFun, BeamWire.UnsignedTag, recursiveClosureIndex);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, selfCaptures.Length);
            foreach (int capture in selfCaptures)
            {
                owner.Operand(YRegisterTag, capture);
            }

            selfSlot = Save();
        }

        private bool IsClosureSelfCall(Expr.Apply apply) =>
            recursiveClosure?.SelfName is { } self
            && apply.Function is Expr.Variable variable && variable.Name == self
            && apply.Arguments.Count == recursiveClosure.Arity - recursiveClosure.CaptureCount
            && (selfSlot >= 0
                ? variables.TryGetValue(self, out int slot) && slot == selfSlot
                : !variables.ContainsKey(self) && !deferredPairMembers.ContainsKey(self));

        private void EmitClosureSelfCall(Expr.Apply apply, bool tail)
        {
            int operandBase = nextSlot;
            LoadCallArguments(apply.Arguments, null);
            for (int index = 0; index < selfCaptures.Length; index++)
            {
                Load(selfCaptures[index], apply.Arguments.Count + index);
            }

            if (!tail)
            {
                var previous = location;
                owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            }
            owner.Op(tail ? TailLocalCallWithFrame : LocalCall, BeamWire.UnsignedTag, apply.Arguments.Count + selfCaptures.Length);
            owner.Operand(LabelTag, selfEntry);
            ReleaseOperandSlots(operandBase);
            if (tail)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
        }
    }
}
