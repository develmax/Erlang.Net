using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixDispatch(int Labels, Action<int> Emit)
        {
            public Term? Result { get; init; }
            public Term? Suffix { get; init; }
        }

        private bool TryEmitMixedPrefixDispatch(FunctionDefinition function, int failure)
        {
            if (function.Arity == 3)
            {
                return TryEmitPrefixRecordDispatch(function);
            }

            if (function.Arity != 1 || recursiveClosure is not null || owner.ModuleOptimizationDisabled
                || function.IsInlineFailure || function.Clauses.Count < 4)
            {
                return false;
            }

            var lists = new Dictionary<Term, PrefixDispatch>();
            var scalars = new List<Clause>();
            var seen = new HashSet<Term>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal pattern], Body: Expr.Literal value }
                    || !seen.Add(pattern.Value))
                {
                    return false;
                }

                if (pattern.Value is Cons)
                {
                    lists.Add(pattern.Value, new(0, _ => owner.EmitLiteralReturn(value.Value)));
                }
                else if (pattern.Value is Integer)
                {
                    scalars.Add(clause);
                }
                else
                {
                    return false;
                }
            }

            if (lists.Count < 2 || scalars.Count < 2 || PlanPrefixDispatch(
                lists,
                1,
                () => failure,
                true
            ) is not { } split)
            {
                return false;
            }

            int scalar = owner.nextLabel + split.Labels;
            owner.EmitNonemptyList(0, scalar);
            split.Emit(0);
            Mark(Label());
            owner.EmitLiteralDispatch(scalars, location, functionInfo: failure);

            return true;
        }

        private PrefixDispatch? PlanPrefixDispatch(
            Dictionary<Term, PrefixDispatch> values,
            int head,
            Func<int> fallback,
            bool root,
            int? tail = null,
            bool typedList = false
        )
        {
            void Test(int input, Term key, int miss)
            {
                owner.Op(key is Nil ? IsNil : ExactEqualTest, LabelTag, miss);
                if (typedList)
                {
                    owner.EmitTypedRegister(input, ProperListTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, input);
                }
                if (key is not Nil)
                {
                    owner.LiteralOperand(key);
                }
            }

            if (!root && values.Count > 2 && values.TryGetValue(Nil.Value, out var onNil))
            {
                var present = new Dictionary<Term, PrefixDispatch>(values);
                present.Remove(Nil.Value);
                if (PlanPrefixDispatch(
                    present,
                    head,
                    fallback,
                    true,
                    tail,
                    typedList
                ) is not { } onCons)
                {
                    return null;
                }

                return new(
                    onCons.Labels + onNil.Labels + 1,
                    register =>
                {
                    owner.EmitNonemptyList(register, owner.nextLabel + onCons.Labels);
                    onCons.Emit(register);
                    Mark(Label());
                    Test(register, Nil.Value, fallback());
                    onNil.Emit(register);
                }
                );
            }

            if (!root && values.Count == 2 && values.TryGetValue(Nil.Value, out var empty))
            {
                var longer = values.Single(pair => pair.Key is not Nil);

                // An empty suffix and one literal suffix can fall through
                // to the same return. The first comparison jumps on success.
                if (!typedList && empty.Result is { } result && result.Equals(longer.Value.Result))
                {
                    return new(
                        1,
                        register =>
                    {
                        int success = Label();
                        owner.Op(ExactNotEqualTest, LabelTag, success);
                        owner.Operand(XRegisterTag, register);
                        owner.LiteralOperand(longer.Key);
                        Test(register, Nil.Value, fallback());
                        Mark(success);
                        empty.Emit(register);
                    }
                    );
                }

                return new(
                    longer.Value.Labels + empty.Labels + 1,
                    register =>
                {
                    int check = owner.nextLabel + longer.Value.Labels;
                    Test(register, longer.Key, check);
                    longer.Value.Emit(register);
                    Mark(Label());
                    Test(register, Nil.Value, fallback());
                    empty.Emit(register);
                }
                );
            }
            if (values.Count == 1)
            {
                var leaf = values.Single();

                return new(leaf.Value.Labels, register =>
                {
                    Test(register, leaf.Key, fallback());
                    leaf.Value.Emit(register);
                })
                {
                    Result = leaf.Value.Result,
                    Suffix = leaf.Key
                };
            }
            if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack() || values.Keys.Any(item => item is not Cons { Head: Integer }))
            {
                return null;
            }

            var branches = new List<(Integer Key, PrefixDispatch Child)>();
            foreach (var group in values.GroupBy(pair => (Integer)((Cons)pair.Key).Head).OrderByDescending(group => group.Key.Value))
            {
                var tails = group.ToDictionary(pair => ((Cons)pair.Key).Tail, pair => pair.Value);
                if (PlanPrefixDispatch(
                    tails,
                    head,
                    fallback,
                    false,
                    tail,
                    typedList
                ) is not { } child)
                {
                    return null;
                }

                // Adjacent final tests with equal literal results use
                // one return block. Count its label in the second child.
                if (branches.Count != 0 && child is { Result: { } literal, Suffix: { } suffix }
                    && branches[^1].Child is { Result: { } other, Suffix: { } previous }
                    && literal.Equals(other))
                {
                    branches[^1] = (branches[^1].Key, new(0, input =>
                    {
                        Test(input, previous, fallback());
                        int success = owner.nextLabel + 1;
                        owner.Op(Jump, LabelTag, success);
                    }));
                    branches.Add((group.Key, new(1, input =>
                    {
                        Test(input, suffix, fallback());
                        Mark(Label());
                        owner.EmitLiteralReturn(literal);
                    })));

                    continue;
                }

                branches.Add((group.Key, child));
            }

            int labels = branches.Sum(branch => branch.Child.Labels) + (branches.Count == 1 ? 0 : branches.Count);

            return new(
                labels,
                register =>
            {
                if (!root)
                {
                    owner.EmitNonemptyList(register, fallback());
                }
                owner.EmitListParts(
                    register,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    tail ?? head + 1
                );
                if (branches.Count == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, fallback());
                    owner.Operand(XRegisterTag, head);
                    owner.LiteralOperand(branches[0].Key);
                    branches[0].Child.Emit(tail ?? head + 1);

                    return;
                }

                int cursor = owner.nextLabel;
                var targets = new List<(Term, int)>();
                foreach (var (key, child) in branches)
                {
                    targets.Add((key, cursor));
                    cursor += 1 + child.Labels;
                }
                targets.Reverse();
                owner.EmitMembershipSelect(head, fallback(), targets);
                foreach (var branch in branches)
                {
                    Mark(Label());
                    branch.Child.Emit(tail ?? head + 1);
                }
            }
            );
        }

        private bool TryEmitPrefixRecordDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key,
                    Erlang.Pattern.Variable value, Erlang.Pattern.Variable state],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable current, Fields: [
                            {
                                Index: var index,
                                Value: Expr.List { Items: [Expr.Tuple pair], Tail: Expr.RecordAccess { Value: Expr.Variable old } field }
                            }]
                    } fallback
                }
                || !DistinctBindings(key, value, state) || !MatchesVariables(pair.Items, key, value)
                || old.Name != state.Name || current.Name != state.Name || field.Name != fallback.Name
                || field.Index != index || field.Arity != fallback.Arity || field.SourceLine <= 0 || fallback.Arity >= RecordUpdateArityLimit)
            {
                return false;
            }

            var leaves = new Dictionary<Term, PrefixDispatch>();
            var errors = new List<(BeamSourceLocation At, int Tag, int Slot)>();
            int miss = 0;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons name },
                        Erlang.Pattern.Variable item, Erlang.Pattern.Variable input]
                    }
                    || !DistinctBindings(item, input) || leaves.ContainsKey(name))
                {
                    return false;
                }

                if (clause.Body is Expr.RecordUpdate direct && CanUpdate(direct, item, input))
                {
                    leaves.Add(name, new(0, _ => Update(direct, false)));
                }
                else if (clause.Body is Expr.Case { Value: Expr.Call validate } choice
                    && ReadBooleanBranches(choice, out var success, out var failed)
                    && success is Expr.RecordUpdate checkedResult && CanUpdate(checkedResult, item, input)
                    && failed is Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal outer, Expr.Tuple
                            {
                                Items: [Expr.Literal inner, Expr.Variable rejected]
                            }]
                        }]
                    } raise
                    && rejected.Name == item.Name && MatchesVariables(validate.Arguments, item)
                    && TryResolveOrdinaryCallTarget(validate, out _) && HasBooleanExit(validate, [])
                    && TryResolveOrdinaryCallTarget(raise, out _, allowControlTransfer: true))
                {
                    leaves.Add(
                        name,
                        new(
                            1,
                            _ =>
                    {
                        int reject = Label();
                        EmitFrameAllocation(3, 2);
                        SaveOutgoingX(2, 0);
                        SaveOutgoingX(1, 1);
                        owner.MoveToX0(XRegisterTag, 1);
                        var at = EmitBranchCall(validate, location);
                        owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
                        Update(checkedResult, true);
                        Mark(reject);
                        EmitOwnedRecordHeap(6, 0);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(inner.Value);
                        owner.Operand(YRegisterTag, 1);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(outer.Value);
                        owner.Operand(XRegisterTag, 0);
                        EmitBranchTail(raise, 2, at);
                    }
                        )
                    );
                }
                else
                {
                    return false;
                }
            }

            if (PlanPrefixDispatch(
                leaves,
                3,
                () => miss,
                true
            ) is not { } plan)
            {
                return false;
            }

            miss = owner.nextLabel + plan.Labels;
            owner.EmitNonemptyList(0, miss);
            plan.Emit(0);
            Mark(Label());
            Check(new(field.PreprocessorFile ?? location.File, field.SourceLine), XRegisterTag, 2);
            EmitOwnedRecordHeap(fallback.Arity + 1 + 3 + ConsHeapWords, 3);
            owner.EmitTuplePart(2, index, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRecordCons(XRegisterTag, 3);
            owner.Op(UpdateRecord, AtomTag, owner.Intern("copy"));
            owner.Operand(BeamWire.UnsignedTag, fallback.Arity);
            owner.EmitTypedRegister(2, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, index + 1);
            owner.EmitTypedRegister(0, ConsTypeBits);
            owner.instructions.WriteByte(Return);
            foreach (var error in errors)
            {
                Mark(Label());
                owner.EmitLine(error.At);
                owner.Op(BadRecord, error.Tag, error.Slot);
            }

            return true;

            bool CanUpdate(Expr.RecordUpdate update, Erlang.Pattern.Variable item, Erlang.Pattern.Variable input) =>
                update.Value is Expr.Variable record && record.Name == input.Name && update.FailureSourceLine > 0
                && update.Arity == fallback.Arity && update.Name == fallback.Name
                && update.Fields is [{ Value: Expr.Variable replacement }] && replacement.Name == item.Name;

            void Check(BeamSourceLocation at, int tag, int slot)
            {
                errors.Add((at, tag, slot));
                owner.EmitRecordTest(
                    miss + errors.Count,
                    tag,
                    slot,
                    Term.A(fallback.Name),
                    fallback.Arity
                );
            }

            void Update(Expr.RecordUpdate update, bool framed)
            {
                int register = framed ? 0 : 2;
                int tag = framed ? YRegisterTag : XRegisterTag;
                Check(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine), tag, register);
                EmitOwnedRecordHeap(update.Arity + 1, framed ? 0 : 3);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    tag,
                    register,
                    0,
                    [(update.Fields[0].Index, tag, 1, null)]
                );
                if (framed)
                {
                    owner.EmitFrameReturn(2);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }
    }
}
