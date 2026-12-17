using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedVectorResult(
            Expr.Call List,
            Term Seed,
            Expr.Call Other,
            Atom Class,
            Atom Reason,
            Term Wrap,
            Atom Rejected,
            Expr.RecordAccess Access,
            Expr.Call Tail
        );

        private ProtectedVectorResult? ReadProtectedVector(
            Expr guard,
            Expr result,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable bound,
            HashSet<string> occupied
        )
        {
            if (guard is not Expr.Try
                {
                    After: null, Clauses: [], Body: Expr.Case
                    {
                        Value: Expr.Variable selected,
                        Clauses: [
                        {
                            Guard: Expr.Call { Function: AutoImportNames.IsList } test,
                            Patterns: [Erlang.Pattern.Variable list], Body: Expr.Call { Arguments: [Expr.Variable value, var seed] } render
                        },
                        { Guard: null, Patterns: [var fallback], Body: Expr.Call other }]
                    },
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom kind }, AliasPattern capture, var stack]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal wrap, Expr.Variable caught] }
                        }]
                }
                || result is not Expr.Case
                {
                    Value: Expr.Variable output, Clauses: [
                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable same },
                    {
                        Guard: null, Patterns: [var success], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable field, Value: Expr.RecordAccess read },
                        Expr.Call { Arguments: [_, _, _, _, Expr.Variable projected, Expr.Variable rendered, _] } consume]
                        }
                    }]
                }
                || selected.Name != input.Name || !MatchesVariables(test.Arguments, list) || !owner.ResolvesErlangBif(test)
                || value.Name != list.Name || !TryFoldSourceConstant(seed, out var initial) || !MatchesVariables(other.Arguments, input)
                || !IsWildcard(fallback) || !IsWildcard(stack) || !IsWildcard(success) || read.SourceLine <= 0
                || ReadEventRecord(capture) is not { Alias: { } exception, Count: 2, Fields.Count: 0 } failure
                || ReadEventRecord(alias) is not { Alias: { } error, Count: 2, Fields.Count: 0 } reject
                || caught.Name != exception.Name || same.Name != error.Name || output.Name != bound.Name
                || projected.Name != field.Name || rendered.Name != bound.Name
                || new[] { list, exception, error, field }.Any(v => IsWildcard(v) || occupied.Contains(v.Name))
                || !TryResolveOrdinaryCallTarget(render, out _) || !TryResolveOrdinaryCallTarget(other, out _)
                || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return null;
            }

            return new(
                render,
                initial,
                other,
                kind,
                failure.Tag,
                wrap.Value,
                reject.Tag,
                read,
                consume
            );
        }

        private bool TryEmitObservedPairJoin(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable origin, Erlang.Pattern.Variable channel, Erlang.Pattern.Variable mode, var shape],
                    Body: Expr.Sequence
                    {
                        Items: [
                            var eventCall,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable user, Expr.Variable source]
                            } normalize
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable pair, Erlang.Pattern.Variable data] },
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable key, Expr.Variable modified,
                                    Expr.Variable content, Expr.Variable options]
                            } compute
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable selected, Erlang.Pattern.Variable route] },
                            Value: Expr.Case
                            {
                                Value: Expr.Variable address, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable destination], Body: Expr.Tuple
                                    {
                                        Items: [
                                        Expr.Variable head, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Variable path,
                                            Right: Expr.Variable query
                                        } first]
                                    }
                                },
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom special }
                                    },
                                    Patterns: [Erlang.Pattern.Variable unused], Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call
                                            {
                                                Arguments: [Expr.Variable settings, Expr.Variable old]
                                            } adjust
                                        },
                                            Expr.Tuple { Items: [Expr.Variable replacement, Expr.Variable absolute] }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [var any], Body: Expr.Tuple
                                    {
                                        Items: [
                                        Expr.Variable original, Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append, Left: Expr.Variable start,
                                            Right: Expr.Variable end
                                        } last]
                                    }
                                }]
                            }
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var protect }, var finish]
                    }
                }]
                || ReadEventRecord(shape) is not { Alias: null } record || ReadAnnotatedVector(eventCall) is not { } vector
                || !IsWildcard(any) || destination.Name != origin.Name || modified.Name != prepared.Name
                || head.Name != pair.Name || original.Name != pair.Name || old.Name != pair.Name || tested.Name != mode.Name
                || replacement.Name != changed.Name || path.Name != start.Name || query.Name != end.Name
                || !TryResolveOrdinaryCallTarget(normalize, out _) || !TryResolveOrdinaryCallTarget(adjust, out _)
                || !TryResolveOrdinaryCallTarget(compute, out _) || !HasFixedCallResult(compute, expression => expression is Expr.Tuple { Items.Count: 2 }))
            {
                return false;
            }

            var inputs = new[] { origin, channel, mode };
            var locals = new[] { prepared, pair, data, selected, route, bound, changed };
            var occupied = record.Fields.Keys.ToHashSet(StringComparer.Ordinal);
            if (inputs.Concat(locals).Any(variable => IsWildcard(variable) || !occupied.Add(variable.Name))
                || !IsWildcard(unused) && occupied.Contains(unused.Name)
                || ReadProtectedVector(
                    protect,
                    finish,
                    selected,
                    bound,
                    occupied
                ) is not { } plan
                || plan.Access.Value is not Expr.Variable container || container.Name != settings.Name
                || plan.Tail.Arguments is not [Expr.Variable link, Expr.Variable sender, Expr.Variable method,
                    Expr.Variable target, _, _, Expr.Variable payload]
                || link.Name != mode.Name || sender.Name != channel.Name || method.Name != key.Name
                || target.Name != route.Name || payload.Name != data.Name)
            {
                return false;
            }

            var live = new[] { address, path, query, key, source, content, settings, absolute, user, options };
            if (live.Select(v => v.Name).Distinct(StringComparer.Ordinal).Count() != live.Length
                || live.Any(v => !record.Fields.ContainsKey(v.Name)))
            {
                return false;
            }
            int size = inputs.Length + live.Length;

            int Slot(int n) => size - n - 1;
            var slots = inputs.Select((arg, i) => (arg.Name, Slot: Slot(i))).ToDictionary(p => p.Name, p => p.Slot, StringComparer.Ordinal);
            var projections = live.OrderBy(v => record.Fields[v.Name]).ToArray();
            for (int i = 0; i < projections.Length; ++i)
            {
                slots.Add(projections[i].Name, Slot(i + inputs.Length));
            }
            string transient = vector.Fields[^1].Variable;
            if (!record.Fields.TryGetValue(transient, out int field) || slots.ContainsKey(transient)
                || vector.Fields.SkipLast(1).Any(item => !slots.ContainsKey(item.Variable)))
            {
                return false;
            }

            int testMode = Label();
            int normal = Label();
            int join = Label();
            int alternate = Label();
            int complete = Label();
            int caught = Label();
            int inspect = Label();
            int proceed = Label();
            int rethrow = Label();
            int bad = Label();

            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                3,
                record.Tag,
                record.Count
            );
            EmitFrameAllocation(4, size, vector.Words);
            for (int i = inputs.Length - 1; i >= 0; --i)
            {
                SaveOutgoingX(i, Slot(i));
            }
            foreach (var projection in projections)
            {
                EmitSavedTupleField(
                    XRegisterTag,
                    3,
                    record.Fields[projection.Name],
                    slots[projection.Name]
                );
            }
            owner.EmitTuplePart(3, field, 0);
            var at = EmitAnnotatedVector(vector, name => name == transient ? (XRegisterTag, 0) : (YRegisterTag, slots[name]), location);
            LoadSlot(source.Name, 1);
            LoadSlot(user.Name, 0);
            Kill(user.Name, source.Name);
            at = EmitBranchCall(normalize, at);
            LoadSlot(content.Name, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            LoadSlot(options.Name, 3);
            Kill(options.Name, content.Name);
            LoadSlot(key.Name, 0);
            at = EmitBranchCall(compute, at);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                slots[source.Name]
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                slots[content.Name]
            );
            owner.Op(ExactEqualTest, LabelTag, testMode);
            owner.Operand(YRegisterTag, slots[address.Name]);
            owner.Operand(YRegisterTag, slots[origin.Name]);
            Local(first, at);
            JumpTo(join);
            Mark(testMode);
            owner.Op(ExactEqualTest, LabelTag, normal);
            owner.Operand(YRegisterTag, slots[mode.Name]);
            owner.LiteralOperand(special);
            LoadSlot(source.Name, 1);
            Kill(
                source.Name,
                path.Name,
                query.Name,
                address.Name,
                origin.Name
            );
            LoadSlot(settings.Name, 0);
            EmitBranchCall(adjust, at);
            owner.MoveRegister(
                YRegisterTag,
                slots[absolute.Name],
                YRegisterTag,
                slots[address.Name]
            );
            JumpTo(join);
            Mark(normal);
            Local(last, at);
            Mark(join);
            int handler = slots[origin.Name];
            owner.Op(TryEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, caught);
            owner.Op(IsList, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(plan.Seed, 1);
            EmitBranchCall(plan.List, location);
            JumpTo(complete);
            Mark(alternate);
            EmitBranchCall(plan.Other, location);
            Mark(complete);
            owner.Op(TryEnd, YRegisterTag, handler);
            JumpTo(inspect);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, handler);
            owner.EmitAtomTest(
                0,
                plan.Class.Name,
                rethrow,
                AtomTypeBits
            );
            owner.EmitRecordTest(
                rethrow,
                XRegisterTag,
                1,
                plan.Reason,
                2
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Wrap);
            owner.Operand(XRegisterTag, 1);
            Mark(inspect);
            owner.EmitRecordTest(
                proceed,
                XRegisterTag,
                0,
                plan.Rejected,
                2
            );
            owner.EmitFrameReturn(size);
            Mark(proceed);
            int slot = slots[settings.Name];
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                slot,
                Term.A(plan.Access.Name),
                plan.Access.Arity
            );
            owner.EmitTuplePart(
                slot,
                plan.Access.Index,
                4,
                YRegisterTag
            );
            LoadSlot(key.Name, 2);
            LoadSlot(address.Name, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                5
            );
            LoadSlot(content.Name, 6);
            LoadSlot(channel.Name, 1);
            LoadSlot(mode.Name, 0);
            EmitRetiredBranch(plan.Tail, size, location);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(bad);
            owner.EmitLine(new(plan.Access.PreprocessorFile ?? location.File, plan.Access.SourceLine));
            owner.Op(BadRecord, YRegisterTag, slot);

            return true;

            void LoadSlot(string name, int destination) => ReloadOutgoingY(slots[name], destination);

            void Kill(params string[] names) => owner.EmitSlotKills(names.Select(name => slots[name]).Order().ToArray());

            void Local(Expr.Binary append, BeamSourceLocation previous)
            {
                LoadSlot(query.Name, 1);
                LoadSlot(path.Name, 0);
                Kill(
                    absolute.Name,
                    query.Name,
                    path.Name,
                    address.Name,
                    origin.Name
                );
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                Call(ErlangModuleNames.Module, append.Operator, 2);
                SaveOutgoingX(0, slots[address.Name]);
                LoadSlot(source.Name, 0);
            }
        }
    }
}
