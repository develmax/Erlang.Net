using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record LiteralRaise(Expr.Call Invoke, Term Reason);

        private LiteralRaise? ReadLiteralRaise(Expr expression) =>
            expression is Expr.Call { Arguments: [var reason] } call && TryFoldSourceConstant(reason, out var value)
                && ReadStackFreeThrow(call) is { } invoke ? new(invoke, value) : null;

        private void EmitLiteralRaise(LiteralRaise failure, int? frame)
        {
            owner.EmitConstant(failure.Reason, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            if (frame is int size)
            {
                EmitRetiredBranch(failure.Invoke, size, location);
            }
            else
            {
                EmitPreparedTail(failure.Invoke, location);
            }
        }

        private sealed record BranchRecord(
            Erlang.Pattern.Variable Alias,
            Atom Tag,
            int Arity,
            int Position,
            Erlang.Pattern Field
        );

        private static BranchRecord? ReadBranchRecord(Erlang.Pattern pattern)
        {
            if (pattern is not AliasPattern alias || !TryReadPatternAlias(alias, out var name, out var source) || IsWildcard(name)
                || source is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple)
            {
                return null;
            }

            int index = -1;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                if (IsWildcard(tuple.Items[i]))
                {
                    continue;
                }
                if (index >= 0)
                {
                    return null;
                }
                index = i;
            }

            return index > 0 ? new(
                name,
                tag,
                tuple.Items.Count,
                index,
                tuple.Items[index]
            ) : null;
        }

        private sealed record CheckedLast(
            Atom Outer,
            int Width,
            int Nested,
            Atom Inner,
            int Count,
            int Flag,
            int List,
            Erlang.Pattern.Variable[] Scope,
            BranchRecord State,
            Expr Check,
            LiteralRaise Reject,
            Expr.Call Last,
            IReadOnlyList<Clause> Branches
        );

        private CheckedLast? ReadCheckedLast(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable packet, AliasPattern alias, var shape],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.OrElse, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tested, Right: var check
                            }, Right: var reject
                        },
                        Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso, Left: var condition, Right: Expr.Call
                                {
                                    Arguments: [Expr.Variable list]
                                } last
                            }, Clauses: var branches
                        }]
                    }
                }
                || !TryReadPatternAlias(alias, out var response, out var pattern) || ReadBranchRecord(shape) is not { } state
                || state.Arity >= RecordUpdateArityLimit || ReadLiteralRaise(reject) is not { } fail
                || pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || !TryResolveOrdinaryCallTarget(last, out _) || ReadConstantComparison(condition, list.Name, false) is not Nil)
            {
                return null;
            }

            int outer = -1;
            int index = -1;
            int flag = -1;
            EventRecord? header = null;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                var item = tuple.Items[i];
                if (IsWildcard(item))
                {
                    continue;
                }
                if (index < 0 && item is Erlang.Pattern.Variable variable && variable.Name == list.Name)
                {
                    index = i;
                }
                else if (header is null && ReadEventRecord(item) is { Alias: null, Fields.Count: 1 } nested
                    && nested.Fields.TryGetValue(tested.Name, out flag))
                {
                    header = nested;
                    outer = i;
                }
                else
                {
                    return null;
                }
            }

            Erlang.Pattern.Variable[] scope = [packet, response, state.Alias, new(tested.Name), new(list.Name)];
            if (state.Field is Erlang.Pattern.Variable value)
            {
                scope = [.. scope, value];
            }

            return index > 0 && header is not null && DistinctBindings(scope)
                ? new(
                    tag,
                    tuple.Items.Count,
                    outer,
                    header.Tag,
                    header.Count,
                    flag,
                    index,
                    scope,
                    state,
                    check,
                    fail,
                    last,
                    branches
                )
                : null;
        }

        private sealed record GuardedLookup(
            Expr.Call Load,
            Integer Bound,
            RequiredMembership Test,
            LiteralRaise Reject,
            Expr.Binary Shift,
            Integer Bits,
            RequiredMembership Alternate,
            LiteralRaise Unsupported,
            Expr.Call Query,
            Atom Key,
            Integer Minimum,
            LiteralRaise Missing,
            Atom Class,
            Atom Reason,
            LiteralRaise Error,
            LiteralRaise Default
        );

        private GuardedLookup? ReadGuardedLookup(Expr.Case decision, string input, Erlang.Pattern.Variable[] scope)
        {
            if (decision is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable source] } load, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable size] }],
                        Guard: { } check, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Binary { Operator: ErlangOperators.OrElse, Left: var member, Right: var wrong },
                            Expr.Tuple
                            {
                                Items: [Expr.Variable name, Expr.Binary
                                {
                                    Operator: ErlangOperators.ShiftRight,
                                    Left: Expr.Variable first, Right: Expr.Literal { Value: Integer bits }
                                } shift]
                            }]
                        }
                    },
                    {
                        Patterns: [Erlang.Pattern.Variable other], Guard: var gate, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Binary { Operator: ErlangOperators.OrElse, Left: var alternate, Right: var rejected },
                        Expr.Try
                            {
                                Body: Expr.Call query, After: null, Clauses: [
                                {
                                    Patterns: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Variable amount }] }],
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.AndAlso, Left: var integer, Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable selected, Right: Expr.Literal { Value: Integer min }
                                        }
                                    },
                                    Body: Expr.Tuple pair
                                },
                                { Guard: null, Patterns: [MapPattern { Fields: [] }], Body: var missing }],
                                Catches: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                Erlang.Pattern.Literal { Value: Atom reason }, var unused]
                                        }], Body: var error
                                    }]
                            }]
                        }
                    },
                    { Guard: null, Patterns: [var any], Body: var fail }]
                }
                || CountConjuncts(check).ToArray() is not [var atom, var number, Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual,
                    Left: Expr.Variable width, Right: Expr.Literal { Value: Integer threshold }
                }]
                || !DistinctBindings([.. scope, key, size]) || !DistinctBindings([.. scope, other, amount])
                || !IsWildcard(unused) || !IsWildcard(any) || source.Name != input || !TryResolveOrdinaryCallTarget(load, out _)
                || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, key) || !IsUnaryEntryTest(number, AutoImportNames.IsInteger, size)
                || width.Name != size.Name || name.Name != key.Name || first.Name != size.Name || TermOrderLowerBound(threshold) is null
                || ReadRequiredMembership(member, key) is not { } allowed || ReadLiteralRaise(wrong) is not { } bad
                || !IsUnaryEntryTest(gate, AutoImportNames.IsAtom, other) || ReadRequiredMembership(alternate, other) is not { } second
                || ReadLiteralRaise(rejected) is not { } invalid || !MatchesVariables(query.Arguments, other) || !TryResolveOrdinaryCallTarget(query, out _)
                || !IsUnaryEntryTest(integer, AutoImportNames.IsInteger, amount) || selected.Name != amount.Name || !MatchesVariables(pair.Items, other, amount)
                || ReadLiteralRaise(missing) is not { } absent || ReadLiteralRaise(error) is not { } caught || ReadLiteralRaise(fail) is not { } fallback)
            {
                return null;
            }

            return new(
                load,
                threshold,
                allowed,
                bad,
                shift,
                bits,
                second,
                invalid,
                query,
                field,
                min,
                absent,
                kind,
                reason,
                caught,
                fallback
            );
        }

        private sealed record TupleCommit(
            int Arity,
            Atom Tag,
            int Width,
            int Check,
            Term Expected,
            int Input,
            GuardedLookup Decode,
            Expr.Call Lookup,
            int Key,
            Integer Position,
            int Collection,
            LiteralRaise Reject,
            int Version,
            int Pair,
            int Id,
            Expr.Call Tail,
            Term Empty,
            Term Error
        );

        private TupleCommit? ReadTupleCommit(CheckedLast row)
        {
            if (row.Branches is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var empty },
                {
                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable size] },
                            Value: Expr.Case decision
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item, Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.KeyFind,
                                Arguments: [Expr.Variable lookupKey, Expr.Literal { Value: Integer position },
                                Expr.RecordAccess { Value: Expr.Variable source } read]
                            } lookup
                        },
                        Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericEqual,
                                Left: Expr.Variable found, Right: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                            }, Right: var missing
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable changed, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable original, Fields: [
                                { Index: var pairIndex, Value: Expr.Tuple pair }, { Index: var collection, Value: Expr.Variable stored },
                                { Index: var id, Value: Expr.Variable version }]
                            } update
                        }, Expr.Call finish]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var bad }]
                || !TryReadPatternAlias(alias, out var binding, out var pattern) || pattern is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                } tuple
                || !TryFoldSourceConstant(empty, out var fallback) || !TryFoldSourceConstant(bad, out var error)
                || !IndependentVariables([ignored], row.Scope) || ReadLiteralRaise(missing) is not { } reject
                || row.State.Tag.Name != read.Name || read.Arity != row.State.Arity || source.Name != row.State.Alias.Name
                || found.Name != item.Name || original.Name != source.Name || update.Name != read.Name || update.Arity != read.Arity
                || collection != read.Index || id != row.State.Position || collection >= pairIndex || pairIndex >= id
                || !MatchesVariables(pair.Items, key, size) || stored.Name != item.Name
                || !MatchesVariables(
                    finish.Arguments,
                    row.Scope[0],
                    row.Scope[1],
                    changed,
                    binding
                ) || !TryResolveOrdinaryCallTarget(finish, out _)
                || decision.Value is not Expr.Call { Arguments: [Expr.Variable input] })
            {
                return null;
            }

            var fields = new Dictionary<string, int>();
            int test = -1;
            Term? expected = null;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                if (IsWildcard(tuple.Items[i]))
                {
                    continue;
                }
                if (tuple.Items[i] is Erlang.Pattern.Literal literal && expected is null)
                {
                    test = i;
                    expected = literal.Value;
                }
                else if (tuple.Items[i] is not Erlang.Pattern.Variable field || !fields.TryAdd(field.Name, i))
                {
                    return null;
                }
            }
            Erlang.Pattern.Variable[] scope = [.. row.Scope, binding, key, size, item, changed,
                .. fields.Keys.Select(name => new Erlang.Pattern.Variable(name))];
            if (expected is null || !DistinctBindings(scope) || !fields.TryGetValue(input.Name, out int decoded)
                || !fields.TryGetValue(lookupKey.Name, out int slot) || !fields.TryGetValue(version.Name, out int stamp)
                || ReadGuardedLookup(decision, input.Name, scope) is not { } plan)
            {
                return null;
            }

            return new(
                row.State.Arity,
                tag,
                tuple.Items.Count,
                test,
                expected,
                decoded,
                plan,
                lookup,
                slot,
                position,
                collection,
                reject,
                stamp,
                pairIndex,
                id,
                finish,
                fallback,
                error
            );
        }

        private void EmitLastTuple(
            CheckedLast row,
            int scalar,
            int empty,
            int bad,
            Atom tag,
            int width,
            bool save
        )
        {
            owner.Op(ExactNotEqualTest, LabelTag, empty);
            owner.Operand(XRegisterTag, 5);
            owner.LiteralOperand(Nil.Value);
            owner.MoveToX0(XRegisterTag, 5);
            EmitBranchCall(row.Last, location);
            if (save)
            {
                SaveOutgoingX(0, 2);
            }
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, bad);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.LiteralOperand(tag);
        }

        private void EmitLookupCommit(
            TupleCommit commit,
            int advance,
            int miss,
            BeamSourceLocation at,
            int[] labels
        )
        {
            var plan = commit.Decode;
            int failed = labels[0];
            int simple = labels[1];
            int common = labels[2];
            int write = labels[3];
            int missing = labels[4];
            int handler = labels[5];
            int propagate = labels[6];
            int unsupported = labels[7];
            int invalid = labels[8];
            owner.EmitTuplePart(0, commit.Check, 0);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(commit.Expected);
            owner.EmitTuplePart(
                2,
                commit.Input,
                0,
                YRegisterTag
            );
            at = EmitBranchCall(plan.Load, at);
            SaveOutgoingX(0, 1);
            owner.EmitTupleCheck(0, 2, simple);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                6
            );
            owner.Op(IsAtom, LabelTag, simple);
            owner.Operand(YRegisterTag, 6);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(IsInteger, LabelTag, simple);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, simple);
            owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(plan.Bound);
            owner.EmitConstant(plan.Test.Options, 1);
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(6, 0);
            var selected = EmitBranchCall(plan.Test.Call, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, failed);
            owner.EmitArithmeticLine(plan.Shift.SourceLine, ref selected);
            EmitCheckedArithmetic(plan.Shift.Operator, 0);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: (long)plan.Bound.Value,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(plan.Bits);
            owner.Operand(XRegisterTag, 0);
            Pair(6);
            JumpTo(common);
            Mark(failed);
            EmitLiteralRaise(plan.Reject, 7);
            Mark(simple);
            owner.Op(IsAtom, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            var alternate = EmitRequiredMembership(plan.Alternate, null, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, unsupported);
            owner.Op(TryEnter, YRegisterTag, 6);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(plan.Query, alternate);
            owner.Op(TryEnd, YRegisterTag, 6);
            owner.Op(IsMap, LabelTag, advance);
            owner.Operand(XRegisterTag, 0);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (plan.Key, XRegisterTag, 0)
            );
            owner.Op(IsInteger, LabelTag, missing);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, missing);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(plan.Minimum);
            Pair(1);
            Mark(common);
            owner.EmitTuplePart(
                3,
                commit.Collection,
                2,
                YRegisterTag
            );
            owner.EmitTuplePart(
                2,
                commit.Key,
                0,
                YRegisterTag
            );
            owner.EmitConstant(commit.Position, 1);
            at = EmitBranchCall(commit.Lookup, location);
            owner.Op(ExactEqualTest, LabelTag, write);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
            EmitLiteralRaise(commit.Reject, 7);
            Mark(write);
            EmitOwnedRecordHeap(commit.Arity + 1, 1);
            owner.EmitTuplePart(
                2,
                commit.Version,
                1,
                YRegisterTag
            );
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, commit.Arity);
            owner.EmitTypedRegister(3, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 6);
            owner.Operand(BeamWire.UnsignedTag, commit.Collection + 1);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, commit.Pair + 1);
            owner.EmitTypedRegister(6, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(BeamWire.UnsignedTag, commit.Id + 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 0);
            EmitRetiredBranch(commit.Tail, 7, at);
            Mark(missing);
            EmitLiteralRaise(plan.Missing, 7);
            Mark(handler);
            EmitCaughtClass(6, plan.Class, propagate);
            owner.EmitAtomTest(1, plan.Reason.Name, propagate);
            EmitLiteralRaise(plan.Error, 7);
            EmitPropagatedCatch(propagate);
            Mark(unsupported);
            EmitLiteralRaise(plan.Unsupported, 7);
            Mark(invalid);
            EmitLiteralRaise(plan.Default, 7);

            void Pair(int slot)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);
                SaveOutgoingX(0, 6);
            }
        }
    }
}
