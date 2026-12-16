using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitNodePredicate(function) || TryEmitSharedRecordEffects(function) || TryEmitTupleReferenceEffect(function, failure),
                2 => TryEmitPairedOptionStart(function, failure) || TryEmitOptionMapConsumer(function),
                _ => false
            };
        }

        private bool TryEmitNodePredicate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple tuple], Guard: var guard, Body: Expr.Literal { Value: Atom yes }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Literal { Value: Atom no }
                }]
                || yes.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False)
                || no.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False) || yes.Equals(no)
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Cast<Erlang.Pattern.Variable>().Where(field => !IsWildcard(field)).ToArray()))
            {
                return false;
            }

            int index = tuple.Items.ToList().FindIndex(item => !IsWildcard(item) && IsNodeDifference(guard, (Erlang.Pattern.Variable)item));
            if (index < 0)
            {
                return false;
            }

            int ordinary = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, ordinary);
            owner.EmitTuplePart(0, index, 0);
            EmitUnaryGuardInstruction(AutoImportNames.Node, ordinary);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
            owner.Operand(XRegisterTag, 1);
            owner.Op(BifTwo, LabelTag, 0);
            string comparison = yes.Name == ErlangBooleanAtoms.True ? ErlangOperators.ExactNotEqual : ErlangOperators.ExactEqual;
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, comparison, 2));
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.EmitTypedRegister(1, AtomTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(ordinary);
            owner.EmitLiteralReturn(no);

            return true;
        }

        private bool TryEmitSharedRecordEffects(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence { Items.Count: >= 2 } block
                }] || IsWildcard(input))
            {
                return false;
            }

            var effects = new List<(Expr.RecordAccess Field, Expr.Call Action)>();
            foreach (var expression in block.Items)
            {
                if (expression is not Expr.Call
                    {
                        Arguments: [Expr.RecordAccess { Value: Expr.Variable source } access]
                    } action || source.Name != input.Name || !TryResolveOrdinaryCallTarget(action, out _)
                    || effects.Count > 0 && (effects[0].Field.Name != access.Name || effects[0].Field.Arity != access.Arity))
                {
                    return false;
                }

                effects.Add((access, action));
            }

            // All reads refer to the same immutable entry value. Only the
            // first projection can fail the record shape check.
            int bad = Label();
            var record = effects[0].Field;
            EmitDetailRecordTest(
                0,
                record.Arity,
                Term.A(record.Name),
                bad
            );
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = location;
            for (int index = 0; index < effects.Count; index++)
            {
                var (field, action) = effects[index];
                owner.EmitTuplePart(
                    0,
                    field.Index,
                    0,
                    index == 0 ? XRegisterTag : YRegisterTag
                );
                if (index + 1 == effects.Count)
                {
                    EmitBranchTail(action, 1, at);
                }
                else
                {
                    at = EmitBranchCall(action, at);
                }
            }

            Mark(bad);
            owner.EmitArithmeticLine(record.SourceLine, ref at);
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitTupleReferenceEffect(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Literal absent
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [] } prepare, Expr.Call
                        {
                            Arguments: [Expr.Literal tag, Expr.Call { Arguments: [.., Expr.FunctionReference reference] } construct]
                        } action]
                    }
                }]
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || !DistinctBindings(tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(construct.Arguments.SkipLast(1).ToArray(), tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !entries.TryGetValue((reference.Name, reference.Arity), out int target)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(construct, out _)
                || !TryResolveOrdinaryCallTarget(action, out _))
            {
                return false;
            }

            int scalar = Label();
            EmitProjectionTest(IsTuple, 0, scalar);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(prepare, location);
            owner.EmitClosureAllocation(0, 0, 1);
            owner.EmitDeclaredFunctionReference(reference, target, tuple.Items.Count);
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                owner.EmitTuplePart(
                    0,
                    index,
                    index,
                    YRegisterTag
                );
            }

            EmitRangeTrim(1, 0);
            at = EmitBranchCall(construct, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(tag.Value, 0);
            EmitBranchTail(action, 0, at);
            Mark(scalar);
            owner.EmitAtomTest(0, marker.Name, failure);
            owner.EmitLiteralReturn(absent.Value);

            return true;
        }

        private bool HasOptionPair(Expr.Call call)
        {
            if (call is not { Module: null, DynamicRemote: false, Arguments: [] }
                || !localFunctions.TryGetValue((call.Function, 0), out var producer)
                || producer.IsInlineFailure || owner.IsDeclaredNative((producer.Name, 0))
                || producer.Clauses is not [{ Body: Expr.Case choice }])
            {
                return false;
            }

            foreach (var row in choice.Clauses)
            {
                if (row.Body is Expr.Tuple { Items: [var first, var second] })
                {
                    if (!HasDomain(first, AtomTypeBits | TupleTypeBits) || !HasDomain(second, AtomTypeBits))
                    {
                        return false;
                    }
                }
                else if (row.Body is not Expr.Literal { Value: TupleTerm { Items: [Atom, Atom] } })
                {
                    return false;
                }
            }

            return true;

            bool HasDomain(Expr expression, int accepted) => expression is Expr.Literal { Value: Atom }
                || expression is Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } read
                && localFunctions.TryGetValue((read.Function, 0), out var source)
                && ReadCheckedOptions(source) is { } plan && (plan.Domain.Bits & ~accepted) == 0;
        }

        private bool TryEmitPairedOptionStart(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable unused, var nil],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                            Value: Expr.Call read
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable third, Value: Expr.Call { Arguments: [] } more },
                        Expr.Call configure, Expr.Call install,
                        Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var construct },
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var a, var b, var c] } start,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable original, Expr.Variable saved] }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged }]
                        }]
                    }
                }]
                || ReadClosedListPattern(nil) is not Nil || !DistinctBindings(
                    first,
                    second,
                    third,
                    state,
                    payload
                )
                || !DistinctBindings(
                    first,
                    second,
                    third,
                    state,
                    other
                )
                || new[] { first, second, third, state, payload, other }.Any(variable => variable.Name == unused.Name)
                || !HasOptionPair(read) || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(more, out _)
                || !MatchesVariables(configure.Arguments, first, second) || !TryResolveOrdinaryCallTarget(configure, out _)
                || !MatchesVariables(install.Arguments, third) || !TryResolveOrdinaryCallTarget(install, out _)
                || ReadFoldTuple(construct) is not { Items: [Expr.Literal record, Expr.Variable x, Expr.Variable y] }
                || x.Name != first.Name || y.Name != third.Name || !TryResolveOrdinaryCallTarget(start, out _)
                || !TryFoldSourceConstant(a, out var arg0) || !TryFoldSourceConstant(b, out var arg1) || !TryFoldSourceConstant(c, out var arg2)
                || original.Name != payload.Name || saved.Name != state.Name || other.Name != unchanged.Name)
            {
                return false;
            }

            int reject = Label();
            EmitProjectionTest(IsNil, 1, failure);
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(more, at);
            SaveEventField(1, 0, 0);
            owner.EmitTuplePart(
                1,
                1,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(configure, at);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(install, at);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(YRegisterTag, 3, 1);
            owner.LiteralOperand(record.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(arg1, 1);
            owner.EmitConstant(arg2, 2);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(arg0, 0);
            EmitBranchCall(start, at);
            EmitDetailRecordTest(
                0,
                2,
                key,
                reject
            );
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(reject);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool HasPairedOptionInputs(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                2,
                (caller, site) =>
            {
                var contexts = caller.Clauses.Where(row => LocalFunctionEntries.Walk(row.Body).Any(node =>
                    ReferenceEquals(node, site))).ToArray();

                return contexts is [
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                                Value: Expr.Call producer
                            },
                            _, Expr.Call target, ..]
                        }
                    }]
                    && ReferenceEquals(target, site) && DistinctBindings(first, second)
                    && MatchesVariables(site.Arguments, first, second) && HasOptionPair(producer);
            }
            );

        private static Expr FoldExternalReferences(Expr value)
        {
            if (ReadExternalFunctionLiteral(value) is { } reference)
            {
                return new Expr.Literal(reference);
            }

            return value switch
            {
                Expr.Tuple tuple => tuple with { Items = tuple.Items.Select(FoldExternalReferences).ToArray() },
                Expr.List list => list with
                {
                    Items = list.Items.Select(FoldExternalReferences).ToArray(),
                    Tail = list.Tail is null ? null : FoldExternalReferences(list.Tail)
                },
                _ => value
            };
        }

        private bool TryEmitOptionMapConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }, Erlang.Pattern.Variable],
                    Body: Expr.Literal absent
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Literal { Value: Atom unavailable }],
                    Body: Expr.Literal empty
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var literal },
                            Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom enable }],
                                Body: Expr.Call { Arguments: [] } prepare
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Literal }]
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal expected,
                            Value: Expr.Call { Arguments: [Expr.Literal parameter, Expr.Literal name, Expr.Map { Base: null } map] } invoke
                        } match]
                    }
                }]
                || !DistinctBindings(first, second, binding) || tested.Name != second.Name || !IsWildcard(ignored)
                || !absent.Value.Equals(empty.Value) || skip.Equals(key) || enable.Equals(unavailable)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(invoke, out _)
                || !TryFoldSourceConstant(literal, out var constant) || !HasPairedOptionInputs(function))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term> { [binding.Name] = constant };
            var fields = new SortedDictionary<Atom, (int Tag, Term? Literal)>(MapKeyOrder);
            Atom? nested = null;
            foreach (var item in map.Fields)
            {
                if (item is not { Exact: false, Key: Expr.Literal { Value: Atom member } } || fields.ContainsKey(member))
                {
                    return false;
                }

                if (item.Value is Expr.Map
                    {
                        Base: null, Fields: [{ Exact: false, Key: Expr.Literal { Value: Atom label }, Value: Expr.Variable input }]
                    } && nested is null && input.Name == first.Name)
                {
                    nested = label;
                    fields.Add(member, (XRegisterTag, null));
                }
                else if (item.Value is Expr.Variable source && source.Name == second.Name)
                {
                    fields.Add(member, (YRegisterTag, null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(FoldExternalReferences(item.Value), out var value, bindings))
                {
                    fields.Add(member, (0, value));
                }
                else
                {
                    return false;
                }
            }

            if (nested is null)
            {
                return false;
            }

            int check = Label();
            int disabled = Label();
            int ordinary = Label();
            int begin = Label();
            int dispatch = Label();
            int bad = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            SelectOption(
                0,
                AtomTypeBits | TupleTypeBits,
                ordinary,
                (key, check),
                (skip, disabled)
            );
            Mark(check);
            SelectOption(
                1,
                AtomTypeBits,
                dispatch,
                (enable, begin),
                (unavailable, disabled)
            );
            Mark(disabled);
            owner.EmitConstant(absent.Value, 0);
            owner.EmitFrameReturn(2);
            Mark(ordinary);
            owner.EmitAtomTest(
                1,
                enable.Name,
                dispatch,
                AtomTypeBits
            );
            Mark(begin);
            var at = EmitBranchCall(prepare, location);
            Mark(dispatch);
            EmitMapInstruction(
                false,
                0,
                null,
                0,
                1
            );
            owner.LiteralOperand(nested);
            owner.Operand(YRegisterTag, 1);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                fields.Count,
                destination: 2
            );
            foreach (var (member, operand) in fields)
            {
                owner.LiteralOperand(member);
                if (operand.Literal is { } value)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(operand.Tag, 0);
                }
            }

            owner.EmitConstant(name.Value, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(parameter.Value, 0);
            at = EmitBranchCall(invoke, at);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.EmitFrameReturn(0);
            Mark(bad);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            void SelectOption(
                int register,
                int type,
                int fallback,
                params (Atom Key, int Label)[] options
            )
            {
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(register, type);
                owner.EmitMembershipSelectTable(fallback, options.OrderBy(item => item.Key, MapKeyOrder)
                    .Select(item => ((Term)item.Key, item.Label)).ToArray());
            }
        }
    }
}
