using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Distinct tuple widths are disjoint. Until a whole head succeeds,
        // X0 is live as the argument of the catch-all clause. Defer the
        // frame until a branch actually makes a non-tail call.
        private bool TryEmitTaggedPayloadAlternatives(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity != 1 || function.Clauses.Count < 3
                || recursiveClosure is not (null or { SelfName: null, CaptureCount: 0, GuardFailure: null })
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable other] } fallback
                || ReadNestedTagResult(fallback.Body, other) is not { } invalid)
            {
                return false;
            }

            var rows = new SortedDictionary<int, (Atom Tag, Action<int> Emit)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple] }
                    || !HasTupleTag(tuple, out Atom tag) || rows.ContainsKey(tuple.Items.Count))
                {
                    return false;
                }

                int[] fields = Enumerable.Range(1, tuple.Items.Count - 1)
                    .Where(i => !IsWildcard(tuple.Items[i])).ToArray();
                if (fields is not [int field]
                    || ReadTaggedPayloadAlternative(tuple.Items[field], field, row.Body) is not { } emit)
                {
                    return false;
                }

                rows.Add(tuple.Items.Count, (tag, emit));
            }

            int reject = Label();
            var branches = rows.Reverse().Select(row => (row.Key, row.Value, Entry: Label())).ToArray();
            EmitProjectionTest(IsTuple, 0, reject);
            owner.EmitKnownTupleArities(reject, branches.Reverse().Select(row => (row.Key, row.Entry)).ToArray());
            foreach (var (_, branch, entry) in branches)
            {
                Mark(entry);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, branch.Tag.Name, reject);
                branch.Emit(reject);
            }

            Mark(reject);
            EmitNestedTagResult(invalid, 0);

            return true;
        }

        private Action<int>? ReadTaggedPayloadAlternative(Erlang.Pattern pattern, int field, Expr body)
        {
            if (pattern is not Erlang.Pattern.Variable value)
            {
                return ReadSingletonPayloadChoice(pattern, field, body);
            }

            if (ReadNestedTagResult(body, value) is { } pair)
            {
                return _ =>
                {
                    EmitOwnedRecordHeap(6, 1);
                    owner.EmitTuplePart(0, field, 0);
                    EmitWrappingPair(pair.Inner, 0);
                    EmitWrappingPair(pair.Outer, 0);
                    owner.instructions.WriteByte(Return);
                };
            }

            if (body is not Expr.Call { Arguments: [Expr.Variable input, ..] } call
                || input.Name != value.Name || call.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(call, out var module)
                || ReadConstantArguments(call.Arguments.Skip(1)) is not { } constants)
            {
                return null;
            }

            return _ =>
            {
                owner.EmitTuplePart(0, field, 0);
                owner.EmitIndependentCallMoves(constants.Select((term, i) => (i + 1, term)).ToList());
                EmitPreparedTail(call with
                {
                    Module = module
                }, location);
            };
        }

        // Project a singleton only after the tagged envelope and its
        // constant fields have matched. A later case failure must return
        // the projected element, not the original function argument.
        private Action<int>? ReadSingletonPayloadChoice(Erlang.Pattern pattern, int field, Expr body)
        {
            if (pattern is not Erlang.Pattern.Tuple
                {
                    Items: [_, .., Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable item] }]
                } payload
                || !HasTupleTag(payload, out Atom tag) || IsWildcard(item)
                || body is not Expr.Case { Value: Expr.Variable input, Clauses.Count: >= 3 } decision
                || input.Name != item.Name
                || decision.Clauses[^1] is not { Guard: null, Patterns: [var fallback] } otherwise
                || !IsWildcard(fallback) || ReadNestedTagResult(otherwise.Body, item) is not { } invalid)
            {
                return null;
            }

            var checks = new List<(int Field, Term Value)>();
            for (int i = 1; i < payload.Items.Count - 1; i++)
            {
                if (!IsWildcard(payload.Items[i]))
                {
                    if (payload.Items[i] is not Erlang.Pattern.Literal { Value: Atom or Integer or Nil } literal)
                    {
                        return null;
                    }

                    checks.Add((i, literal.Value));
                }
            }

            if (ReadSharedPayloadColumn(decision.Clauses.SkipLast(1)) is not { } emit)
            {
                return null;
            }

            return reject =>
            {
                owner.EmitTuplePart(0, field, 1);
                EmitDetailRecordTest(
                    1,
                    payload.Items.Count,
                    tag,
                    reject
                );
                foreach (var (index, constant) in checks)
                {
                    owner.EmitTuplePart(1, index, 2);
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.Operand(XRegisterTag, 2);
                    owner.LiteralOperand(constant);
                }

                owner.EmitTuplePart(1, payload.Items.Count - 1, 1);
                EmitProjectList(
                    1,
                    2,
                    1,
                    reject
                );
                EmitProjectionTest(IsNil, 1, reject);

                int mismatch = Label();
                emit(mismatch);
                Mark(mismatch);
                EmitNestedTagResult(invalid, 2);
            };
        }

        // A single varying atom column can use select_val if all other
        // columns impose identical tests and no keys overlap.
        private Action<int>? ReadSharedPayloadColumn(IEnumerable<Clause> clauses)
        {
            var cases = new List<(Erlang.Pattern.Tuple Pattern, Action Emit)>();
            foreach (var row in clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple] }
                    || ReadWrappedConstantPipeline(row.Body) is not { } emit)
                {
                    return null;
                }

                cases.Add((tuple, emit));
            }

            var first = cases[0].Pattern;
            if (!HasTupleTag(first, out var tag)
                || cases.Any(row => row.Pattern.Items.Count != first.Items.Count
                    || !HasTupleTag(row.Pattern, out var other) || !other.Equals(tag)))
            {
                return null;
            }

            var tests = new List<Action<int>>();
            int selector = -1;
            for (int i = 1; i < first.Items.Count; i++)
            {
                int index = i;
                var column = cases.Select(row => row.Pattern.Items[index]).ToArray();
                if (column.All(IsWildcard))
                {
                    continue;
                }

                if (column.All(value => value is Erlang.Pattern.Literal { Value: Atom })
                    && column.Cast<Erlang.Pattern.Literal>().Select(literal => literal.Value).Distinct().Count() == cases.Count)
                {
                    if (selector >= 0)
                    {
                        return null;
                    }

                    selector = index;
                }
                else if (ReadSharedPayloadTest(column, index) is { } emit)
                {
                    tests.Add(emit);
                }
                else
                {
                    return null;
                }
            }

            if (selector < 0)
            {
                return null;
            }

            return failure =>
            {
                EmitDetailRecordTest(
                    2,
                    first.Items.Count,
                    tag,
                    failure
                );
                foreach (var test in tests)
                {
                    test(failure);
                }

                owner.EmitTuplePart(2, selector, 0);
                var branches = cases.Select(row => (
                    Key: ((Erlang.Pattern.Literal)row.Pattern.Items[selector]).Value, row.Emit, Entry: Label()
                )).OrderByDescending(row => row.Key, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true))).ToArray();
                EmitLiteralBranches(0, failure, branches.Select(row => (row.Key, row.Entry)).ToArray());
                foreach (var branch in branches)
                {
                    Mark(branch.Entry);
                    branch.Emit();
                }
            };
        }

        private Action<int>? ReadSharedPayloadTest(Erlang.Pattern[] column, int field)
        {
            if (column[0] is Erlang.Pattern.Literal { Value: Atom or Integer or Nil } first
                && column.All(item => item is Erlang.Pattern.Literal { Value: Atom or Integer or Nil } literal
                    && literal.Value.Equals(first.Value)))
            {
                return failure =>
                {
                    owner.EmitTuplePart(2, field, 0);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(first.Value);
                };
            }

            if (column[0] is not Erlang.Pattern.List { Tail: null } prefix
                || prefix.Items.Any(item => item is not Erlang.Pattern.Literal { Value: Atom or Integer })
                || column.Any(item => item is not Erlang.Pattern.List { Tail: null } list
                    || list.Items.Count != prefix.Items.Count || list.Items.Where((element, index) =>
                        element is not Erlang.Pattern.Literal { Value: Atom or Integer } literal
                        || !literal.Value.Equals(((Erlang.Pattern.Literal)prefix.Items[index]).Value)).Any()))
            {
                return null;
            }

            return failure =>
            {
                owner.EmitTuplePart(2, field, 0);
                foreach (var literal in prefix.Items.Cast<Erlang.Pattern.Literal>())
                {
                    EmitProjectList(
                        0,
                        1,
                        0,
                        failure
                    );
                    EmitListHeadTest(ExactEqualTest, literal.Value, failure);
                }
                EmitProjectionTest(IsNil, 0, failure);
            };
        }

        private Action? ReadWrappedConstantPipeline(Expr body)
        {
            if (body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call producer] })
            {
                return null;
            }

            var calls = new Stack<Expr.Call>();
            while (producer.Arguments is [Expr.Call next])
            {
                if (!TryResolveOrdinaryCallTarget(producer, out var target))
                {
                    return null;
                }

                calls.Push(producer with
                {
                    Module = target
                });
                producer = next;
            }

            if (producer.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(producer, out var module)
                || ReadConstantArguments(producer.Arguments) is not { } arguments)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(0, 0);
                var at = EmitLiteralInvocation(producer with
                {
                    Module = module
                }, arguments, location);
                foreach (var call in calls)
                {
                    at = EmitBranchCall(call, at);
                }

                EmitTaggedRegisterResult(tag);
                owner.EmitFrameReturn(0);
            };
        }
    }
}
