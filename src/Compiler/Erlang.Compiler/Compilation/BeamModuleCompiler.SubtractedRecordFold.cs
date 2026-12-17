using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SubtractedBranch(
            Atom Key,
            int Field,
            byte Test,
            int Type,
            Atom[]? Atoms
        );
        private sealed record SubtractedFailure(Atom Tag, Atom Reason);
        private sealed record SubtractedRecordFold(
            string Record,
            int Width,
            Atom Success,
            Atom Failure,
            TupleTerm Seed,
            Expr.Call[] Entries,
            SubtractedBranch[] Branches,
            Expr.Binary Subtraction,
            SubtractedFailure Unknown,
            SubtractedFailure Remaining,
            SubtractedFailure Invalid
        );

        private static SubtractedFailure? ReadSubtractedFailure(Expr expression, Erlang.Pattern.Variable parameter) =>
            expression is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom tag },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, Expr.Variable input] }]
            } && !IsWildcard(parameter) && parameter.Name == input.Name ? new(tag, reason) : null;

        private static bool HasSubtractedListSeed(FunctionDefinition caller, Expr.Call entry)
        {
            var source = entry.Arguments[2];
            if (source is Expr.Variable variable
                && caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, entry)) is
                { Body: Expr.Sequence sequence }
                && sequence.Items is [.., Expr.Case { Value: Expr.Call selector }]
                && ReferenceEquals(selector, entry)
                && sequence.Items.SkipLast(1).OfType<Expr.Match>()
                    .FirstOrDefault(m => m.Pattern is Erlang.Pattern.Variable v && v.Name == variable.Name) is { } match)
            {
                source = match.Value;
            }

            return TryFoldSourceConstant(source, out var list) && ProvesProperListAppendSuffix(list);
        }

        private SubtractedRecordFold? ReadSubtractedRecordFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, Erlang.Pattern.Variable accumulator, Erlang.Pattern.Variable required],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable pending,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.SubtractList, Left: Expr.Variable initial,
                                Right: Expr.List { Items: [Expr.Variable consumed], Tail: null }
                            } subtraction
                        },
                                Expr.Case { Value: Expr.Variable tested } dispatch]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable completed, var done],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom success }, Expr.Variable result] }
                },
                { Guard: null, Patterns: [var nil, var dropped, Erlang.Pattern.Variable outstanding] } missing,
                { Guard: null, Patterns: [Erlang.Pattern.Variable badList, var skipped, var unused] } invalid]
                || !DistinctBindings(
                    key,
                    value,
                    rest,
                    accumulator,
                    required,
                    pending
                )
                || key.Name != consumed.Name || required.Name != initial.Name || tested.Name != key.Name
                || !IsEmptyListPattern(empty) || !IsEmptyListPattern(done) || !IsEmptyListPattern(nil)
                || completed.Name != result.Name || IsWildcard(completed)
                || !IndependentVariables([dropped], outstanding) || !IndependentVariables([skipped, unused], badList)
                || ReadSubtractedFailure(missing.Body, outstanding) is not { } remaining
                || ReadSubtractedFailure(invalid.Body, badList) is not { } malformed
                || dispatch.Clauses is not [_, _, .., { Guard: null, Patterns: [Erlang.Pattern.Variable bad] } fallback]
                || !DistinctBindings(
                    key,
                    value,
                    rest,
                    accumulator,
                    required,
                    pending,
                    bad
                )
                || ReadSubtractedFailure(fallback.Body, bad) is not { } unknown
                || !unknown.Tag.Equals(remaining.Tag) || !unknown.Tag.Equals(malformed.Tag) || unknown.Tag.Equals(success))
            {
                return null;
            }

            var branches = new List<SubtractedBranch>();
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var keys = new HashSet<Atom>();
            string? record = null;
            int width = 0;
            foreach (var row in dispatch.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom tag }],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable tail,
                                Expr.RecordUpdate
                            {
                                Value: Expr.Variable source,
                                Fields: [{ Value: Expr.Variable item } field]
                            } update,
                                Expr.Variable next]
                        } recur
                    } || recur.Function != function.Name || tail.Name != rest.Name || source.Name != accumulator.Name
                    || next.Name != pending.Name || item.Name != value.Name || !keys.Add(tag)
                    || field.Index <= 0 || field.Index >= update.Arity
                    || record is not null && (update.Name != record || update.Arity != width))
                {
                    return null;
                }

                byte test = 0;
                int type = 0;
                Atom[]? atoms = null;
                if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, value))
                {
                    test = IsList;
                    type = ProperListTypeBits;
                }
                else if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsAtom, value))
                {
                    test = IsAtom;
                    type = AtomTypeBits;
                }
                else if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsBoolean, value))
                {
                    test = IsBoolean;
                    type = AtomTypeBits;
                }
                else if (row.Guard is not null)
                {
                    if (ReadAllowedAtoms(row.Guard, value.Name) is not { Length: > 0 } allowed)
                    {
                        return null;
                    }
                    atoms = allowed;
                    type = AtomTypeBits;
                }

                record = update.Name;
                width = update.Arity;
                edges.Add(recur);
                branches.Add(new(
                    tag,
                    field.Index,
                    test,
                    type,
                    atoms
                ));
            }

            var callers = new List<Expr.Call>();
            TupleTerm? seed = null;
            if (record is null || !HasFreshFoldEntries(
                function,
                1,
                record,
                width,
                edges,
                null,
                CheckSeed
            )
                || seed is null)
            {
                return null;
            }

            return new(
                record,
                width,
                success,
                unknown.Tag,
                seed,
                callers.ToArray(),
                branches.OrderBy(row => row.Key, AtomDispatchOrder).ToArray(),
                subtraction,
                unknown,
                remaining,
                malformed
            );

            bool CheckSeed(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments[1] is not Expr.RecordConstruction construction
                    || !TryFoldSourceConstant(RecordExpressions.Create(construction), out var value)
                    || value is not TupleTerm tuple || seed is not null && !seed.Equals(tuple)
                    || !HasSubtractedListSeed(caller, call))
                {
                    return false;
                }
                seed = tuple;
                callers.Add(call);

                return true;
            }
        }

        private bool TryEmitListDifferenceDispatch(FunctionDefinition function)
        {
            int arity = function.Arity;
            if (arity < 3 || arity >= FirstReservedXRegister || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: var empty, Body: Expr.Variable returned },
                {
                    Guard: null, Body: Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            DynamicRemote: true, Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom member },
                            Expr.List { Items.Count: 0, Tail: null }]
                        } invoke, ..]
                    } tail
                } row]
                || empty[^1] is not Pattern.Variable result || IsWildcard(result) || returned.Name != result.Name
                || !HasUnconditionalParameters(row) || !HasOrdinaryClosedTryTarget(tail)
                || tail.Arguments.Count != arity || row.Patterns[0] is not Pattern.Variable subject || subject.Name != receiver.Name)
            {
                return false;
            }

            int index = -1;
            for (int i = 0; i < arity; i++)
            {
                if (i > 0 && (tail.Arguments[i] is not Expr.Variable arg
                    || row.Patterns[i] is not Pattern.Variable binding || binding.Name != arg.Name || IsWildcard(binding)))
                {
                    return false;
                }
                if (i == arity - 1 || IsEffectWildcard(empty[i]))
                {
                    continue;
                }
                if (index >= 0 || !IsEmptyListPattern(empty[i]))
                {
                    return false;
                }
                index = i;
            }

            // A successful list subtraction always returns a proper list.
            // An export, an escaped function reference or an unknown call
            // site invalidates this type, even if one producer is known.
            if (index <= 0 || !HasOnlyLocalCalls(function, arity, (_, call) =>
                call.Arguments[index] is Expr.Binary { Operator: ErlangOperators.SubtractList }))
            {
                return false;
            }

            int apply = Label();
            owner.Op(IsNil, LabelTag, apply);
            owner.EmitTypedRegister(index, ProperListTypeBits);
            owner.MoveToX0(XRegisterTag, arity - 1);
            owner.instructions.WriteByte(Return);

            Mark(apply);
            int slots = arity - 1;
            EmitFrameAllocation(arity, slots);
            for (int i = slots; i > 0; i--)
            {
                SaveOutgoingX(i, slots - i);
            }
            owner.EmitConstant(member, 1);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            for (int i = slots; i > 0; i--)
            {
                ReloadOutgoingY(slots - i, i);
            }
            int entry = entries[(tail.Function, arity)];
            EmitTailLocal(owner.LocalCallTarget(tail.Function, arity, entry), arity, slots);

            return true;
        }

        private bool TryEmitSubtractedRecordFold(FunctionDefinition function)
        {
            if (owner.receiveScratchRegisters is null && TryEmitListDifferenceDispatch(function))
            {
                return true;
            }

            if (owner.receiveScratchRegisters is not null || ReadSubtractedRecordFold(function) is not { } plan
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, site) =>
                    caller.Name == function.Name && caller.Arity == function.Arity || HasAllocatedFoldSeed(caller, site)
                ))
            {
                return false;
            }

            int empty = Label();
            int invalid = Label();
            int unsupported = Label();
            int missing = Label();
            int entry = entries[(function.Name, function.Arity)];
            EmitProjectList(
                0,
                3,
                4,
                empty
            );
            EmitTupleArityGuard(3, 2, invalid);
            EmitFrameAllocation(5, 4, 2);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(1, 3);
            EmitSavedTupleField(
                XRegisterTag,
                3,
                0,
                0
            );
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = location;
            owner.EmitArithmeticLine(plan.Subtraction.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.SubtractList, 2);
            EmitSavedRecordField(1, 1, 1);
            var arms = plan.Branches.Select(branch => (Branch: branch, Target: Label())).ToArray();
            owner.Op(SelectValue, YRegisterTag, 0);
            owner.EmitMembershipSelectTable(unsupported, arms.Select(arm => ((Term)arm.Branch.Key, arm.Target)).ToArray());
            foreach (var (branch, target) in arms.Reverse())
            {
                Mark(target);
                if (branch.Atoms is { } allowed)
                {
                    EmitAllowedAtoms(
                        1,
                        allowed,
                        Label(),
                        unsupported
                    );
                }
                else if (branch.Test != 0)
                {
                    EmitProjectionTest(branch.Test, 1, unsupported);
                }

                EmitOwnedRecordHeap(plan.Width + 1, 2);
                EmitOwnedRecordUpdate(
                    plan.Width,
                    YRegisterTag,
                    3,
                    1,
                    [(branch.Field, XRegisterTag, 1, null)],
                    unique: true,
                    operandType: branch.Type
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(2, 0);
                EmitTailLocal(entry, 3, 4);
            }

            Mark(unsupported);
            Failure(
                plan.Unknown,
                YRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(4);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.Op(IsNil, LabelTag, missing);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Success);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(missing);
            Failure(
                plan.Remaining,
                XRegisterTag,
                2,
                3
            );
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            Failure(
                plan.Invalid,
                XRegisterTag,
                0,
                1
            );
            owner.instructions.WriteByte(Return);

            return true;

            void Failure(
                SubtractedFailure error,
                int tag,
                int index,
                int live
            )
            {
                EmitOwnedRecordHeap(6, live);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error.Reason);
                owner.Operand(tag, index);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error.Tag);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
