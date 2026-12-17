using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Group only disjoint atom heads. Within a bucket, keep source order:
        // a failed guard must still see the original (unprojected) operand.
        private bool TryEmitTaggedCallColumns(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Arity >= FirstReservedXRegister - 1)
            {
                return false;
            }

            // No call-site proof or callee result assumption is needed, including
            // in modules with on_load. A native target is an opaque ordinary call.
            return TryEmitMixedTagColumn(function, failure)
                || TryEmitTupleKeyCalls(function)
                || TryEmitMapOptionCalls(function, failure)
                || TryEmitProtectedProjectionCall(function);
        }

        private static List<Atom> ReadTupleEnvelopes(Expr expression, out Expr leaf)
        {
            var tags = new List<Atom>();
            while (expression is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var inner] })
            {
                tags.Add(tag);
                expression = inner;
            }

            leaf = expression;

            return tags;
        }

        private void EmitTupleEnvelopes(List<Atom> tags, int? reasonField = null)
        {
            EmitOwnedRecordHeap(3 * tags.Count, reasonField.HasValue ? 2 : 1);
            if (reasonField is int field)
            {
                owner.EmitTuplePart(1, field, 0);
            }

            for (int i = tags.Count - 1; i >= 0; i--)
            {
                EmitWrappingPair(tags[i], 0);
            }
        }

        private void EmitAtomContinuations(int selector, int miss, Dictionary<Atom, Action> arms)
        {
            if (arms.Count == 1)
            {
                var arm = arms.Single();
                EmitColumnComparison(selector, arm.Key, miss);
                arm.Value();

                return;
            }

            var order = arms.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, Emit: pair.Value, Target: Label())).ToArray();
            EmitAtomMatrixSelection(selector, miss, order.Reverse().Select(pair => (pair.Key, pair.Target)));
            foreach (var item in order)
            {
                Mark(item.Target);
                item.Emit();
            }
        }

        private bool TryEmitTupleKeyCalls(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, ..] parameters,
                    Body: Expr.Call { Function: AutoImportNames.Error, Arguments: [var reason] } rejected
                }
                || !IndependentVariables(parameters) || IsWildcard(original)
                || !TryResolveOrdinaryCallTarget(rejected, out var module, allowControlTransfer: true)
                || module != ErlangModuleNames.Module
                || ReadTupleEnvelopes(reason, out var leaf) is not { Count: > 0 } tags
                || leaf is not Expr.Variable subject || subject.Name != original.Name)
            {
                return false;
            }

            var groups = new Dictionary<Atom, List<Clause>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Patterns[0] is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable]
                    })
                {
                    return false;
                }

                if (!groups.TryGetValue(key, out var rows))
                {
                    groups[key] = rows = [];
                }
                rows.Add(clause);
            }

            int selector = function.Arity;
            int value = selector + 1;
            var actions = new Dictionary<Atom, Action>();
            foreach (var (key, clauses) in groups)
            {
                if (ReadTaggedCallGroup(clauses, value) is not { } action)
                {
                    return false;
                }

                actions.Add(key, action);
            }

            if (actions.Count < 2)
            {
                return false;
            }

            int reject = Label();
            EmitTupleArityGuard(0, 2, reject);
            owner.EmitTuplePart(0, 0, selector);
            owner.EmitTuplePart(0, 1, value);
            EmitAtomContinuations(selector, reject, actions);
            Mark(reject);
            EmitTupleEnvelopes(tags);
            EmitPreparedTail(rejected, location);

            return true;
        }

        private Action? ReadTaggedCallGroup(List<Clause> clauses, int value)
        {
            if (clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable first] }, ..] parameters,
                    Body: Expr.Call fallback
                }
                || !IndependentVariables(parameters.Skip(1), first)
                || !MatchesVariables(fallback.Arguments, [first, .. parameters.Skip(1).Cast<Erlang.Pattern.Variable>()])
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return null;
            }

            var keyed = new Dictionary<Atom, List<Clause>>();
            foreach (var row in clauses.SkipLast(1))
            {
                if (row.Patterns[1] is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return null;
                }

                if (!keyed.TryGetValue(key, out var rows))
                {
                    keyed[key] = rows = [];
                }
                rows.Add(row);
            }

            var branches = new Dictionary<Atom, Action>();
            foreach (var (key, rows) in keyed)
            {
                if (PlanGuardedPayload(rows, value) is not { } branch)
                {
                    return null;
                }

                branches.Add(key, branch);
            }

            return () =>
            {
                if (branches.Count != 0)
                {
                    int other = Label();
                    EmitAtomContinuations(1, other, branches);
                    Mark(other);
                }

                owner.MoveToX0(XRegisterTag, value);
                EmitPreparedTail(fallback, location);
            };
        }

        private Action? PlanGuardedPayload(List<Clause> rows, int value)
        {
            if (rows.Count > 2 || rows[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable first] },
                        _, Erlang.Pattern.Variable second],
                    Body: Expr.Call plain
                }
                || !DistinctBindings(first, second) || !MatchesVariables(plain.Arguments, first, second)
                || !TryResolveOrdinaryCallTarget(plain, out _))
            {
                return null;
            }

            Action? guarded = null;
            if (rows.Count == 2)
            {
                if (rows[0] is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable basis] },
                            _, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                        Guard: Expr.Call test, Body: Expr.Call accepted
                    }
                    || !DistinctBindings(basis, field) || !MatchesVariables(test.Arguments, field)
                    || !owner.ResolvesErlangBif(test) || TypeGuardOpcode(test) is not (> 0 and var opcode)
                    || !MatchesVariables(accepted.Arguments, basis, field) || !TryResolveOrdinaryCallTarget(accepted, out _))
                {
                    return null;
                }

                guarded = () =>
                {
                    int useWhole = Label();
                    owner.EmitCatchTagTest(2, tag.Name, useWhole);
                    owner.EmitTuplePart(2, 1, 0);
                    EmitProjectionTest(opcode, 0, useWhole);
                    Forward(0, accepted);
                    Mark(useWhole);
                };
            }

            return () =>
            {
                guarded?.Invoke();
                Forward(2, plain);
            };

            void Forward(int source, Expr.Call call)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, value);
                EmitPreparedTail(call, location);
            }
        }

        private bool TryEmitMapOptionCalls(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || function.Clauses.Count < 3)
            {
                return false;
            }

            var grouped = new Dictionary<Atom, List<Clause>>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, _, _] })
                {
                    return false;
                }

                if (!grouped.TryGetValue(key, out var rows))
                {
                    grouped[key] = rows = [];
                }
                rows.Add(row);
            }

            if (grouped.Count < 2 || !grouped.Values.Any(rows => rows.Count > 1))
            {
                return false;
            }

            var actions = new Dictionary<Atom, Action>();
            foreach (var (key, rows) in grouped)
            {
                if (ReadDefaultedMapRow(rows, key, failure) is not { } action)
                {
                    return false;
                }

                actions.Add(key, action);
            }

            EmitAtomContinuations(0, failure, actions);

            return true;
        }

        private Action? ReadDefaultedMapRow(List<Clause> rows, Atom key, int failure)
        {
            if (rows.Count > 2 || rows[0] is not { Patterns: [_, Erlang.Pattern.Variable data, MapPattern map] }
                || IsWildcard(data) || ReadAtomMapFields(map) is not { } fields || fields.Length != rows.Count - 1
                || ReadTupleEnvelopes(rows[0].Body, out var leaf) is not { Count: > 0 } wrappers
                || leaf is not Expr.Call create || !TryResolveOrdinaryCallTarget(create, out _)
                || !MatchesVariables(create.Arguments, [data, .. fields.Select(field => field.Variable)]))
            {
                return null;
            }

            Action<int>? missing = null;
            if (fields is [var readField])
            {
                if (!DistinctBindings(data, readField.Variable)
                    || rows[1] is not
                    {
                        Patterns: [_, Erlang.Pattern.Variable argument, AliasPattern alias],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Literal mode, Expr.Variable original, Expr.Map
                            {
                                Base: Expr.Variable basis,
                                Fields: [{ Exact: false, Key: Expr.Literal written, Value: var initial }]
                            }]
                        } retry
                    }
                    || !TryReadPatternAlias(alias, out var bound, out var shape) || shape is not MapPattern { Fields: [] }
                    || !DistinctBindings(argument, bound) || basis.Name != bound.Name || original.Name != argument.Name
                    || !key.Equals(mode.Value) || !readField.Key.Equals(written.Value)
                    || !TryFoldSourceConstant(initial, out var initialValue) || !TryResolveOrdinaryCallTarget(retry, out _))
                {
                    return null;
                }

                missing = label =>
                {
                    Mark(label);
                    EmitMapInstruction(
                        false,
                        0,
                        2,
                        retry.Arguments.Count,
                        1,
                        destination: 2
                    );
                    owner.LiteralOperand(readField.Key);
                    owner.LiteralOperand(initialValue);
                    owner.EmitConstant(key, 0);
                    EmitPreparedTail(retry, location);
                };
            }

            return () =>
            {
                // A missing option is reached only after is_map. No outgoing
                // frame exists there. Non-maps still fail at function entry.
                EmitMapTypeTest(2, failure);
                int absent = 0;
                if (fields is [var read])
                {
                    absent = Label();
                    EmitKnownMapFields(
                        XRegisterTag,
                        2,
                        absent,
                        (read.Key, XRegisterTag, 0)
                    );
                }

                EmitFrameAllocation(2, 0);
                if (fields.Length == 0)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                }
                else
                {
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }
                EmitBranchCall(create, owner.lastEmittedLine);
                EmitTupleEnvelopes(wrappers);
                owner.EmitFrameReturn(0);
                missing?.Invoke(absent);
            };
        }

        private bool TryEmitProtectedProjectionCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: var inputs,
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Call producer,
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] },
                                    var stack]
                                }], Body: var caught
                            }]
                    }
                }]
                || !IsWildcard(stack) || IsWildcard(field) || !IndependentVariables(inputs, field)
                || !MatchesVariables(producer.Arguments, inputs.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(producer, out _)
                || ReadTupleEnvelopes(caught, out var leaf) is not { Count: > 0 } tags
                || leaf is not Expr.Variable projected || projected.Name != field.Name)
            {
                return false;
            }

            // No ordinary input survives the protected call. The single stack
            // slot is the try tag. Keep class, reason and raw stack in X0..X2
            // until both exception tests succeed, then project on the hot arm.
            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(function.Arity, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitBranchCall(producer, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitMatchedExceptionClass(
                handler,
                0,
                kind,
                propagate
            );
            owner.EmitCatchTagTest(1, tag.Name, propagate);
            EmitTupleEnvelopes(tags, reasonField: 1);
            owner.EmitFrameReturn(1);
            EmitUncaughtException(propagate);

            return true;
        }
    }
}
