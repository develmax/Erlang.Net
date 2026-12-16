using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    internal static bool ProveInlineRecordShape(
        ModuleDefinition module,
        IReadOnlySet<(string Name, int Arity)> exports,
        FunctionDefinition function,
        Expr.RecordAccess access
    )
    {
        if (module.OnLoadFunction is not null)
        {
            return false;
        }

        return GeneralEmitter.ProveRecordShape(
            function,
            0,
            access.Name,
            access.Arity,
            exports,
            module.DeclaredFunctions.ToDictionary(item => (item.Name, item.Arity)),
            key => module.DeclaredNifs?.Contains(key) == true,
            _ => false
        );
    }

    private sealed partial class GeneralEmitter
    {
        private sealed record EchoedCatchResult(
            Expr.Call Operation,
            Expr.Call Consumer,
            int Entry,
            Term Prefix,
            Term[] Remaining,
            Expr.Call? Bif,
            int? Saved,
            Term? Constant
        );

        private EchoedCatchResult? ReadEchoedCatchResult(
            Expr expression,
            string key,
            (string Name, int Slot)? saved,
            (string Name, Term Value)? constant
        )
        {
            if (expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable input, var source, ..] } action },
                        Expr.List { Tail: null, Items: [var head, Expr.Variable copy, var echo, ..] } list, ..]
                } consumer
                || list.Items.Count != action.Arguments.Count + 1 || action.Arguments.Count != (constant.HasValue ? 3 : 2)
                || input.Name != key || copy.Name != key || !entries.TryGetValue((consumer.Function, consumer.Arguments.Count), out int entry)
                || !TryResolveOrdinaryCallTarget(action, out _) || !AttributeLiteral.TryNormalizeConstant(head, out Term prefix))
            {
                return null;
            }

            Expr.Call? bif = null;
            if (saved is { } projected)
            {
                if (source is not Expr.Variable local || echo is not Expr.Variable repeated
                    || local.Name != projected.Name || repeated.Name != projected.Name || constant.HasValue)
                {
                    return null;
                }
            }
            else if (source is Expr.Call call && echo is Expr.Call again && call.Function == again.Function
                && IsZeroGuardBif(call) && IsZeroGuardBif(again) && owner.ResolvesErlangBif(call) && owner.ResolvesErlangBif(again))
            {
                bif = call;
            }
            else
            {
                return null;
            }

            if (constant is { } extra && (!Matches(action.Arguments[2], extra) || !Matches(list.Items[3], extra)))
            {
                return null;
            }

            var remaining = new List<Term>();
            foreach (var argument in consumer.Arguments.Skip(2))
            {
                if (!AttributeLiteral.TryNormalizeConstant(argument, out Term value))
                {
                    return null;
                }

                remaining.Add(value);
            }

            return new(
                action,
                consumer,
                entry,
                prefix,
                remaining.ToArray(),
                bif,
                saved?.Slot,
                constant?.Value
            );

            static bool Matches(Expr value, (string Name, Term Value) expected) =>
                value is Expr.Variable v ? v.Name == expected.Name
                    : AttributeLiteral.TryNormalizeConstant(value, out Term term) && term.Equals(expected.Value);
        }

        private void EmitEchoedCatchResult(
            EchoedCatchResult plan,
            int key,
            int handler,
            int token,
            int? tailFrame,
            int? kill,
            BeamSourceLocation previous
        )
        {
            // A total zero-argument guard BIF can be scheduled before the
            // handler. Its second occurrence is evaluated again after catch_end.
            if (plan.Bif is { } prepare)
            {
                EmitZeroGuardBif(prepare.Function, 1);
            }

            EnterCatch(token, handler);
            if (plan.Constant is { } extra)
            {
                owner.EmitConstant(extra, 2);
            }

            if (kill.HasValue)
            {
                owner.EmitSlotKills([kill.Value]);
            }

            if (plan.Saved is int field)
            {
                ReloadOutgoingY(field, 1);
            }

            ReloadOutgoingY(key, 0);
            EmitBranchCall(plan.Operation, previous);
            EndCatch(token, handler);
            EmitOwnedRecordHeap(6, 1);
            if (plan.Bif is { } repeat)
            {
                EmitZeroGuardBif(repeat.Function, 1);
            }

            owner.instructions.WriteByte(PutList);
            if (plan.Saved is int saved)
            {
                owner.Operand(YRegisterTag, saved);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            owner.LiteralOperand(plan.Constant is { } suffix ? Term.List(suffix) : Nil.Value);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, key), 1, 1);
            EmitBranchCons(() => owner.LiteralOperand(plan.Prefix), 1, 1);
            for (int i = plan.Remaining.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(plan.Remaining[i], i + 2);
            }

            if (tailFrame is int slots)
            {
                int arity = plan.Consumer.Arguments.Count;
                EmitTailLocal(owner.LocalCallTarget(plan.Consumer.Function, arity, plan.Entry), arity, slots);
            }
            else
            {
                EmitBranchCall(plan.Consumer, location);
            }
        }

        private bool TryEmitProtectedMembership(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, ..],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Member,
                            DynamicRemote: false, Arguments: [Expr.Variable target, Expr.Call { Arguments: [var argument] } read]
                        } member
                    } choice
                } clause]
                || !HasUnconditionalParameters(clause) || IsWildcard(key) || key.Name != target.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !AttributeLiteral.TryNormalizeConstant(argument, out Term parameter)
                || !ReadBooleanBranches(choice, out var yes, out var no))
            {
                return false;
            }

            if (function.Arity == 1)
            {
                return EmitProtectedMembershipExit(
                    key.Name,
                    yes,
                    no,
                    EmitMembership
                );
            }

            if (function.Arity != 4 || !CanUseEntryTypeFacts()
                || clause.Patterns is not [_, Pattern.Variable options, Pattern.Variable variant, Pattern.Variable condition]
                || !DistinctBindings(
                    key,
                    options,
                    variant,
                    condition
                )
                || yes is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable a, var mode] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }], Body: var adjust },
                    {
                        Patterns: [var expected], Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable flag, Right: Expr.Literal { Value: Atom enabled }
                        },
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable b] } reset
                    },
                    { Guard: null, Patterns: [var ignore], Body: var result }]
                }
                || a.Name != key.Name || b.Name != key.Name || !IsWildcard(ignore) || flag.Name != condition.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !entries.TryGetValue((reset.Function, 1), out int resetEntry)
                || !AttributeLiteral.TryNormalizeConstant(mode, out Term kind) || !AttributeLiteral.TryNormalizeConstant(result, out Term skipped)
                || ReadPrivateBranchConstants(function, [key.Name, options.Name, variant.Name, condition.Name],
                    new HashSet<string>(StringComparer.Ordinal) { variant.Name }) is not { } proofs
                || !proofs.TryGetValue(variant.Name, out Term? proof) || proof is not Atom specialized || specialized.Equals(tag)
                || !(expected is Pattern.Variable match && match.Name == variant.Name
                    || expected is Pattern.Literal { Value: Atom fixedValue } && fixedValue.Equals(specialized))
                || ReadEchoedCatchResult(
                    adjust,
                    key.Name,
                    null,
                    (variant.Name, specialized)
                ) is not { } change
                || no is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable values, Value: Expr.List
                        { Tail: null, Items: [Expr.Call { Arguments: [] } make] }
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable combined, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.List { Tail: null, Items: [var head, Expr.Tuple { Items: [var type, Expr.Variable list] }] },
                            Right: Expr.Variable tail
                        }
                    }, var add]
                }
                || !DistinctBindings(
                    key,
                    options,
                    variant,
                    condition,
                    values,
                    combined
                ) || list.Name != values.Name || tail.Name != options.Name
                || !IsZeroGuardBif(make) || !owner.ResolvesErlangBif(make) || !AttributeLiteral.TryNormalizeConstant(head, out Term prefix)
                || !(type is Expr.Variable input && input.Name == variant.Name
                    || type is Expr.Literal { Value: Atom literal } && literal.Equals(specialized))
                || ReadEchoedCatchResult(
                    add,
                    key.Name,
                    (combined.Name, 0),
                    null
                ) is not { } create)
            {
                return false;
            }

            int high = Label();
            int changed = Label();
            int low = Label();
            int other = Label();
            int missing = Label();
            int created = Label();
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            var previous = EmitMembership(1, missing);
            owner.EmitConstant(kind, 1);
            owner.EmitSlotKills([2]);
            ReloadOutgoingY(1, 0);
            previous = EmitBranchCall(lookup, previous);
            bool adjustHigh = CompareAtoms(tag, specialized) > 0;
            owner.EmitAtomSelection(
                0,
                other,
                adjustHigh ? specialized.Name : tag.Name,
                low,
                adjustHigh ? tag.Name : specialized.Name,
                high
            );
            Mark(high);
            if (adjustHigh)
            {
                Adjust();
            }
            else
            {
                Reset();
            }

            Mark(low);
            if (adjustHigh)
            {
                Reset();
            }
            else
            {
                Adjust();
            }

            Mark(other);
            owner.EmitConstant(skipped, 0);
            owner.EmitFrameReturn(3);
            Mark(missing);
            EmitOwnedRecordHeap(9, 0);
            EmitZeroGuardBif(make.Function, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(specialized);
            owner.Operand(XRegisterTag, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitEchoedCatchResult(
                create,
                1,
                created,
                2,
                3,
                null,
                location
            );

            return true;

            void Adjust() => EmitEchoedCatchResult(
                change,
                1,
                changed,
                2,
                3,
                0,
                previous
            );

            void Reset()
            {
                owner.Op(ExactEqualTest, LabelTag, other);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(enabled);
                ReloadOutgoingY(1, 0);
                EmitTailLocal(owner.LocalCallTarget(reset.Function, 1, resetEntry), 1, 3);
            }

            BeamSourceLocation EmitMembership(int keySlot, int absent)
            {
                owner.EmitConstant(parameter, 0);
                var at = EmitBranchCall(read, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(keySlot, 0);
                at = EmitBranchCall(member, at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, absent);

                return at;
            }
        }

        private bool EmitProtectedMembershipExit(
            string key,
            Expr yes,
            Expr no,
            Func<int, int, BeamSourceLocation> membership
        )
        {
            if (yes is not Expr.Case
                {
                    Value: var query, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [Pattern.Literal { Value: Atom done },
                        Pattern.Literal { Value: Atom test }]
                        }], Body: var good
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom retry }, Pattern.Variable reason] }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable input] } cleanup },
                            var recovered]
                        }
                    }]
                } decision
                || done.Equals(retry) || reason.Name == key || input.Name != key
                || !TryResolveOrdinaryCallTarget(cleanup, out _) || ReadEchoedCatchResult(
                    query,
                    key,
                    null,
                    null
                ) is not { } protectedCall
                || !AttributeLiteral.TryNormalizeConstant(no, out Term result)
                || !AttributeLiteral.TryNormalizeConstant(good, out Term onSuccess) || !onSuccess.Equals(result)
                || !AttributeLiteral.TryNormalizeConstant(recovered, out Term onError) || !onError.Equals(result))
            {
                return false;
            }

            int handler = Label();
            int high = Label();
            int low = Label();
            int resume = Label();
            int join = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(1, 3);
            SaveOutgoingX(0, 0);
            var previous = membership(0, join);
            EmitEchoedCatchResult(
                protectedCall,
                0,
                handler,
                2,
                null,
                null,
                previous
            );
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            bool successHigh = CompareAtoms(done, retry) > 0;
            owner.EmitAtomSelection(
                1,
                invalid,
                successHigh ? retry.Name : done.Name,
                low,
                successHigh ? done.Name : retry.Name,
                high
            );
            Mark(high);
            if (successHigh)
            {
                Success();
            }
            else
            {
                Recover();
                JumpTo(join);
            }

            Mark(low);
            if (successHigh)
            {
                Recover();
            }
            else
            {
                Success();
            }

            Mark(join);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void Success()
            {
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitAtomTest(1, test.Name, invalid);
                JumpTo(join);
            }

            void Recover()
            {
                // Both outcomes discard the value. There is no observable
                // EXIT tuple, so only the exception edge needs to survive.
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, resume);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
                EmitBranchCall(cleanup, location);
                owner.Op(TryEnd, YRegisterTag, 1);
                JumpTo(join);
                Mark(resume);
                owner.Op(TryCase, YRegisterTag, 1);
            }
        }

        private sealed record SingletonProjection(
            Atom Tag,
            int Arity,
            int Index,
            Pattern Test
        );

        private static SingletonProjection? ReadSingletonProjection(Clause clause)
        {
            return clause.Patterns is [Pattern.List { Items: [Pattern.Tuple tuple], Tail: null }]
                && ReadSingleTupleField(tuple) is { } field
                ? new(
                    field.Tag,
                    tuple.Items.Count,
                    field.Index,
                    field.Field
                ) : null;
        }

        private void EmitSingletonProjection(
            SingletonProjection shape,
            int other,
            int bad,
            bool retain,
            bool split
        )
        {
            // Keep the original list in X0 on every path that can still
            // raise case_clause. A catch-all instead permits reuse by the tail.
            int tail = retain ? 2 : 0;
            owner.Op(IsNonemptyList, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, tail);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                1,
                shape.Tag,
                shape.Arity
            );
            if (!split)
            {
                owner.Op(IsNil, LabelTag, bad);
                owner.Operand(XRegisterTag, tail);
            }

            owner.EmitTuplePart(1, shape.Index, split ? 1 : 0);
        }

        private void EmitProjectionArithmetic(
            Expr.Binary binary,
            int live,
            Action left,
            Action right
        )
        {
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, binary.Operator, 2));
            left();
            right();
            owner.Operand(XRegisterTag, 0);
        }

        private void EmitProjectionWrite(
            Expr.Call write,
            Term tag,
            Action key,
            Atom result,
            int fail,
            int slots,
            BeamSourceLocation previous,
            bool trim = false,
            bool deferred = false
        )
        {
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            key();
            owner.Operand(XRegisterTag, 0);
            if (trim)
            {
                EmitRangeTrim(slots, 0);
                slots = 0;
            }

            EmitBranchCall(write, previous);
            owner.EmitAtomTest(0, result.Name, fail);
            owner.EmitFrameReturn(slots);
            if (!deferred)
            {
                Mark(fail);
                owner.Op(BadMatch, XRegisterTag, 0);
            }
        }

        private bool TryEmitSingletonUpdates(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row])
            {
                return false;
            }

            if (function.Arity == 3)
            {
                return TryEmitGuardedProjectionUpdate(row);
            }

            if (function.Arity != 0)
            {
                return false;
            }

            return TryEmitJoinedProjectionUpdate(sequence) || TryEmitCaughtProjectionUpdate(row, sequence);
        }

        private static IReadOnlyList<Expr>? ReadProjectionFields(Expr expression) => expression switch
        {
            Expr.Tuple tuple => tuple.Items,
            Expr.RecordConstruction { Wildcard: null } record => RecordExpressions.Create(record).Items,
            _ => null
        };

        private bool TryEmitJoinedProjectionUpdate(Expr.Sequence sequence)
        {
            if (sequence.Items is not [.., Expr.Match
                {
                    Pattern: Pattern.Variable joined, Value: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        { Guard: null, Patterns: [var nil], Body: var seed },
                        {
                            Guard: null, Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable value,
                                Right: Expr.Literal { Value: Integer amount }
                            } arithmetic
                        } one]
                    } decision
                },
                Expr.Match
                {
                    Pattern: Pattern.Literal { Value: Atom ok }, Value: Expr.Call
                    { Arguments: [var construction] } write
                } match]
                || ReadProjectionFields(construction) is not [var tag, var key, Expr.Variable payload]
                || !IsEmptyListPattern(nil) || ReadSingletonProjection(one) is not { Test: Pattern.Variable field } shape
                || !DistinctBindings(joined, field) || field.Name != value.Name || payload.Name != joined.Name
                || !TryResolveOrdinaryCallTarget(write, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || match.SourceLine > 0 && match.SourceLine != write.SourceLine)
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal);
            var calls = new List<ConstantCall>();
            foreach (var step in sequence.Items.Take(sequence.Items.Count - 2).Append(read))
            {
                if (step is Expr.Match { Pattern: Pattern.Variable v, Value: var literal }
                    && !IsWildcard(v) && ReadSequenceConstant(literal, bindings) is { } term && bindings.TryAdd(v.Name, term))
                {
                    continue;
                }

                if (step is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return false;
                }

                var arguments = new List<(int Destination, Term Value)>();
                foreach (var expression in call.Arguments)
                {
                    if (ReadSequenceConstant(expression, bindings) is not { } constant)
                    {
                        return false;
                    }

                    arguments.Add((arguments.Count, constant));
                }

                calls.Add(new(call, arguments));
            }

            if (bindings.ContainsKey(field.Name) || bindings.ContainsKey(joined.Name)
                || ReadSequenceConstant(tag, bindings) is not { } output
                || ReadSequenceConstant(key, bindings) is not { } identifier
                || ReadSequenceConstant(seed, bindings) is not { } initial)
            {
                return false;
            }

            int empty = Label();
            int join = Label();
            int bad = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 0);
            var previous = location;
            foreach (var call in calls)
            {
                owner.EmitIndependentCallMoves(call.Arguments);
                previous = EmitBranchCall(call.Source, previous);
            }

            EmitSingletonProjection(
                shape,
                empty,
                invalid,
                retain: true,
                split: false
            );
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref previous);
            EmitProjectionArithmetic(
                arithmetic,
                1,
                () => owner.Operand(XRegisterTag, 0),
                () => owner.LiteralOperand(amount)
            );
            JumpTo(join);
            Mark(empty);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(initial, 0);
            Mark(join);
            EmitProjectionWrite(
                write,
                output,
                () => owner.LiteralOperand(identifier),
                ok,
                bad,
                0,
                location
            );
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitCaughtProjectionUpdate(Clause row, Expr.Sequence sequence)
        {
            if (sequence.Items is not [.., Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call { Arguments: [var input] } read },
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom caught }, Pattern.Variable reason] }],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var arg] } first
                    },
                    { Guard: null, Patterns: [var nil], Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var b] } second },
                    { Guard: null, Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [var c] } third } selected,
                    {
                        Guard: null, Body: Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom ok }, Value: Expr.Call
                            { Arguments: [var construction] } write
                        } match
                    } one]
                } decision]
                || ReadProjectionFields(construction) is not [var tag, var key,
                    Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable v,
                    Right: Expr.Literal { Value: Integer amount }
                } arithmetic]
                || ReadConstantBindings(row, sequence) is not { } bindings
                || !IsEmptyListPattern(nil) || bindings.ContainsKey(reason.Name)
                || ReadSingletonProjection(one) is not { Test: Pattern.Variable field } shape || IsWildcard(field)
                || ReadSingletonProjection(selected) is not { Test: Pattern.Literal { Value: Integer threshold } } test
                || !test.Tag.Equals(shape.Tag) || test.Arity != shape.Arity || test.Index != shape.Index
                || v.Name != field.Name || bindings.ContainsKey(field.Name)
                || !TryResolveOrdinaryCallTarget(write, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || match.SourceLine > 0 && match.SourceLine != write.SourceLine
                || first.Function != second.Function || first.Function != third.Function
                || !entries.TryGetValue((first.Function, 1), out int entry)
                || ReadSequenceConstant(arg, bindings) is not { } argument
                || !argument.Equals(ReadSequenceConstant(b, bindings)) || !argument.Equals(ReadSequenceConstant(c, bindings))
                || ReadSequenceConstant(tag, bindings) is not { } output
                || ReadSequenceConstant(key, bindings) is not { } identifier
                || ReadSequenceConstant(input, bindings) is not { } lookup)
            {
                return false;
            }

            int handler = Label();
            int modify = Label();
            int other = Label();
            int empty = Label();
            int common = Label();
            int bad = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 1);
            EnterCatch(0, handler);
            owner.EmitConstant(lookup, 0);
            EmitBranchCall(read, location);
            EndCatch(0, handler);
            EmitSingletonProjection(
                shape,
                other,
                invalid,
                retain: true,
                split: true
            );
            owner.Op(ExactEqualTest, LabelTag, modify);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(threshold);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            JumpTo(common);
            Mark(modify);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            var previous = location;
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref previous);
            EmitProjectionArithmetic(
                arithmetic,
                2,
                () => owner.Operand(XRegisterTag, 1),
                () => owner.LiteralOperand(amount)
            );
            EmitProjectionWrite(
                write,
                output,
                () => owner.LiteralOperand(identifier),
                ok,
                bad,
                1,
                location,
                deferred: true
            );
            Mark(other);
            EmitCheckedPairSelector(caught, empty, invalid);
            Tail();
            Mark(empty);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            Mark(common);
            Tail();
            Mark(bad);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void Tail()
            {
                owner.EmitConstant(argument, 0);
                EmitTailLocal(owner.LocalCallTarget(first.Function, 1, entry), 1, 1);
            }
        }

        private bool TryEmitGuardedProjectionUpdate(Clause row)
        {
            if (row is not
                {
                    Patterns: [Pattern.Variable key, Pattern.Variable callback, Pattern.Variable increment],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable now, Value: Expr.Call { Arguments: [var arg] } clock },
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Tuple { Items: [var input, Expr.Variable id] }] } read,
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.LessOrEqual,
                                    Left: Expr.Variable left, Right: Expr.Variable right
                                }, Body: var success
                            } one,
                            {
                                Guard: null, Patterns: [var fallback], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Apply { Function: Expr.Variable invoked, Arguments: [] } apply,
                                Expr.Match
                                    {
                                        Pattern: Pattern.Literal { Value: Atom ok },
                                        Value: Expr.Call { Arguments: [var construction] } write
                                    } match]
                                }
                            }]
                        }]
                    }
                }
                || ReadProjectionFields(construction) is not [var output, Expr.Variable identifier,
                    Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                    Left: Expr.Variable start, Right: Expr.Variable delta
                } binary]
                || ReadSingletonProjection(one) is not { Test: Pattern.Variable limit } shape
                || !DistinctBindings(
                    key,
                    callback,
                    increment,
                    now,
                    limit
                ) || !IsWildcard(fallback)
                || key.Name != id.Name || key.Name != identifier.Name || left.Name != now.Name || right.Name != limit.Name
                || invoked.Name != callback.Name || start.Name != now.Name || delta.Name != increment.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(clock, out _)
                || !TryResolveOrdinaryCallTarget(write, out _) || match.SourceLine > 0 && match.SourceLine != write.SourceLine
                || !AttributeLiteral.TryNormalizeConstant(output, out Term tag)
                || !AttributeLiteral.TryNormalizeConstant(input, out Term query)
                || !AttributeLiteral.TryNormalizeConstant(arg, out Term unit)
                || !AttributeLiteral.TryNormalizeConstant(success, out Term answer))
            {
                return false;
            }

            int update = Label();
            int failed = Label();
            EmitBranchFrame(3, 1);
            owner.EmitConstant(unit, 0);
            var previous = EmitBranchCall(clock, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(query);
            owner.Operand(YRegisterTag, 3);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            previous = EmitBranchCall(read, previous);
            EmitSingletonProjection(
                shape,
                update,
                update,
                retain: false,
                split: false
            );
            owner.Op(IsGreaterOrEqual, LabelTag, update);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(4);
            Mark(update);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            owner.EmitArithmeticLine(apply.SourceLine, ref previous);
            owner.Op(CallFun, BeamWire.UnsignedTag, 0);
            owner.EmitArithmeticLine(binary.SourceLine, ref previous);
            EmitProjectionArithmetic(
                binary,
                0,
                () => owner.Operand(YRegisterTag, 1),
                () => owner.Operand(YRegisterTag, 0)
            );
            EmitProjectionWrite(
                write,
                tag,
                () => owner.Operand(YRegisterTag, 2),
                ok,
                failed,
                3,
                previous,
                trim: true
            );

            return true;
        }


        private sealed record ProjectedCallSequence(
            Expr.Call Producer,
            Term Key,
            Expr Argument,
            Expr.Call Effect,
            Term Second,
            Term Fourth,
            Expr.Call Next
        );

        private ProjectedCallSequence? ReadProjectedCalls(Expr expression, Expr.Call next, Pattern.Variable data)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                    Expr.Call { Arguments: [var key, var argument] } producer,
                    var second,
                    Expr.List { Items: [Expr.Variable item], Tail: null },
                    var fourth
                ]
                } effect
                || item.Name != data.Name || !MatchesVariables(next.Arguments, data)
                || !TryResolveOrdinaryCallTarget(producer, out var firstModule)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || !TryResolveOrdinaryCallTarget(next, out var nextModule)
                || !TryFoldSourceConstant(key, out var leading)
                || !TryFoldSourceConstant(second, out var a)
                || !TryFoldSourceConstant(fourth, out var b))
            {
                return null;
            }

            return new ProjectedCallSequence(
                producer with { Module = firstModule },
                leading,
                argument,
                effect with { Module = effectModule },
                a,
                b,
                next with { Module = nextModule }
            );
        }

        // The payload is needed both inside a cons and in the following call.
        // When it comes from a match, preserve the checked tuple across the
        // producer and recycle its argument slot only after the producer returns.
        private BeamSourceLocation EmitProjectedCalls(ProjectedCallSequence steps, BeamSourceLocation at, bool delayed)
        {
            int slot = delayed ? 1 : 0;
            owner.EmitConstant(steps.Key, 0);
            at = EmitBranchCall(steps.Producer, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            if (delayed)
            {
                owner.EmitTuplePart(
                    0,
                    1,
                    slot,
                    YRegisterTag,
                    YRegisterTag
                );
            }

            owner.instructions.WriteByte(PutList);
            owner.Operand(YRegisterTag, slot);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(steps.Fourth, 3);
            owner.EmitConstant(steps.Second, 1);
            if (delayed)
            {
                owner.EmitSlotKills([0]);
            }

            at = EmitBranchCall(steps.Effect, at);
            ReloadOutgoingY(slot, 0);

            return at;
        }

        private bool TryEmitSelectedRecordCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable data, Pattern.Variable record],
                    Body: Expr.Case { Value: Expr.RecordAccess { Value: Expr.Variable subject } field, Clauses: { Count: >= 2 } arms } decision
                }] || !DistinctBindings(data, record) || subject.Name != record.Name)
            {
                return false;
            }

            var branches = new SortedDictionary<Atom, ProjectedCallSequence>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var arm in arms)
            {
                if (arm is not
                    {
                        Patterns: [Pattern.Literal { Value: Atom key }], Guard: null,
                        Body: Expr.Sequence { Items: [var effect, Expr.Call tail] }
                    }
                    || ReadProjectedCalls(effect, tail, data) is not { Argument: Expr.RecordAccess { Value: Expr.Variable source } read } steps
                    || source.Name != record.Name || read.Arity != field.Arity || read.Name != field.Name
                    || read.Index == field.Index || !branches.TryAdd(key, steps))
                {
                    return false;
                }
            }

            var labels = branches.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            int missing = Label();
            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                1,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(1, field.Index, 2);
            owner.EmitMembershipSelect(2, missing, branches.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var (key, steps) in branches.Reverse())
            {
                Mark(labels[key]);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(0, 0);
                owner.EmitTuplePart(1, ((Expr.RecordAccess)steps.Argument).Index, 1);
                var at = EmitProjectedCalls(steps, location, false);
                EmitBranchTail(steps.Next, 1, at);
            }

            Mark(missing);
            owner.EmitLine(decision.SourceLine == 0 ? location : new BeamSourceLocation(decision.PreprocessorFile, decision.SourceLine));
            owner.Op(CaseEnd, XRegisterTag, 2);
            Mark(bad);
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private bool TryEmitCheckedResultCalls(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, Pattern.Variable data] }],
                            Body: Expr.Sequence
                            {
                                Items: [var effect, Expr.Case
                                {
                                    Value: Expr.Call check, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom outer },
                                Pattern.Tuple
                                            {
                                                Items: [Pattern.Literal { Value: Atom inner }, Pattern.Variable bound,
                                    Pattern.Literal { Value: Atom reason }]
                                            }]
                                        }], Body: var result
                                    },
                                    { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable unchanged }
                        ]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable failed], Body: Expr.Variable propagate }
                ]
                    }
                }]
                || !DistinctBindings(input, data, other) || !DistinctBindings(input, failed)
                || bound.Name != data.Name || unchanged.Name != other.Name || propagate.Name != failed.Name
                || !MatchesVariables(lookup.Arguments, input) || !TryResolveOrdinaryCallTarget(lookup, out var module)
                || ReadProjectedCalls(effect, check, data) is not { Argument: Expr.Variable key } steps || key.Name != input.Name
                || !TryFoldSourceConstant(result, out var answer))
            {
                return false;
            }

            int unchangedResult = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(lookup with { Module = module }, location);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                unchangedResult,
                XRegisterTag,
                0,
                success,
                2
            );
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            at = EmitProjectedCalls(steps, at, true);
            EmitBranchCall(steps.Next, at);

            // The literal column precedes the equality with the outer binding.
            // Leave X0 untouched until every check succeeds.
            owner.EmitRecordTest(
                unchangedResult,
                XRegisterTag,
                0,
                outer,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                unchangedResult,
                XRegisterTag,
                1,
                inner,
                3
            );
            owner.EmitTuplePart(1, 2, 2);
            owner.EmitAtomTest(2, reason.Name, unchangedResult);
            owner.EmitTuplePart(1, 1, 1);
            owner.Op(ExactEqualTest, LabelTag, unchangedResult);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(2);
            Mark(unchangedResult);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitProjectedEffects(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitSelectedRecordCalls(function)
                || TryEmitCheckedResultCalls(function)
                || TryEmitEffectCursor(function)
                || TryEmitReturningDiagnostic(function)
                || TryEmitForwardedTupleEffect(function, failure)
                || TryEmitProjectedEffectDispatch(function, failure);
        }

        private bool TryEmitEffectCursor(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable], Body: var done },
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Literal { Value: Atom ok },
                            Value: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b] }] } effect
                        } check,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Call { Arguments: [Expr.Variable c, Expr.Variable d] } advance, Expr.Variable e]
                        } repeat]
                    }
                }]
                || !DistinctBindings(key, state) || state.Name != a.Name || state.Name != c.Name || state.Name != e.Name
                || key.Name != b.Name || key.Name != d.Name || repeat.Function != function.Name
                || !AttributeLiteral.TryNormalizeConstant(done, out Term value)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(advance, out _)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            int next = Label();
            int fail = Label();
            owner.EmitAtomTest(0, stop.Name, next);
            owner.EmitLiteralReturn(value);
            Mark(next);
            EmitFrameAllocation(2, 2, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            var previous = EmitBranchCall(effect, location);
            owner.EmitAtomTest(0, ok.Name, fail);

            // The cursor dies at the second call. Move its last read before
            // relocating the surviving state into the suffix of the frame.
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(advance, previous);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, 1);
            Mark(fail);
            EmitAccumulatorMatchFailure(
                check,
                effect,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitReturningDiagnostic(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Variable subject,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var ignored] }],
                            Body: Expr.Variable first
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }], Body: Expr.Variable second },
                        { Guard: null, Patterns: [var rest], Body: Expr.Sequence { Items: [var report, Expr.Variable last] } }]
                    }
                } clause]
                || !IsWildcard(ignored) || !IsWildcard(rest) || !HasUnconditionalParameters(clause)
                || !DistinctBindings(clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || ((Pattern.Variable)clause.Patterns[0]).Name != subject.Name
                || first.Name != subject.Name || second.Name != subject.Name || last.Name != subject.Name
                || ReadListConsumer(report) is not
                {
                    Values: [_, .., Expr.Call
                    { Arguments: [Expr.Call { Arguments: [], DynamicRemote: false, Function: AutoImportNames.Self or AutoImportNames.Node } bif] } read]
                } consumer
                || !owner.ResolvesErlangBif(bif)
                || !(TryResolveOrdinaryCallTarget(read, out _)
                    || read is { Function: AutoImportNames.ProcessInfo, DynamicRemote: false } && owner.ResolvesErlangBif(read)))
            {
                return false;
            }

            var names = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            var saved = new List<int>();
            foreach (Expr field in consumer.Values.SkipLast(1))
            {
                if (field is not Expr.Variable v || Array.IndexOf(names, v.Name) < 0)
                {
                    return false;
                }

                saved.Add(function.Arity - 1 - Array.IndexOf(names, v.Name));
            }

            int alternative = Label();
            int fallback = Label();
            EmitCheckedPairSelector(tag, alternative, fallback);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(alternative);
            owner.EmitAtomTest(0, atom.Name, fallback);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(fallback);
            EmitBranchFrame(function.Arity, 0);
            EmitZeroGuardBif(bif.Function, 0);
            var previous = EmitBranchCall(read, location);
            EmitOwnedRecordHeap(consumer.Values.Count * 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = saved.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, saved[i]), 0, i == 0 ? 1 : 0);
            }

            EmitRangeTrim(function.Arity - 1, 1);
            EmitListConsumer(consumer, previous);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private static Dictionary<string, int>? ReadIndependentFields(Pattern.Tuple tuple, IEnumerable<string> prefix)
        {
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            var bound = prefix.ToHashSet(StringComparer.Ordinal);
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Pattern.Variable v || !IsWildcard(v) && (!bound.Add(v.Name) || !fields.TryAdd(v.Name, i)))
                {
                    return null;
                }
            }

            return fields;
        }

        private bool TryEmitForwardedTupleEffect(FunctionDefinition function, int failure)
        {
            if (function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., Pattern.Tuple tuple], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [Expr.Variable retained, ..] } effect,
                    Expr.Call { Arguments: [.., Expr.Tuple { Items: [Expr.Variable again, var constant] }] } forward]
                    }
                } clause]
                || retained.Name != again.Name || forward.Arguments.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(forward, out var external)
                || external is null || !AttributeLiteral.TryNormalizeConstant(constant, out Term suffix))
            {
                return false;
            }

            int input = function.Arity - 1;
            var prefix = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < input; i++)
            {
                if (clause.Patterns[i] is not Pattern.Variable v || IsWildcard(v) || !prefix.Add(v.Name)
                    || forward.Arguments[i] is not Expr.Variable x || x.Name != v.Name)
                {
                    return false;
                }
            }

            if (ReadIndependentFields(tuple, prefix) is not { } fields || !fields.TryGetValue(retained.Name, out int field))
            {
                return false;
            }

            var projections = new SortedDictionary<int, int>();
            for (int i = 1; i < effect.Arguments.Count; i++)
            {
                if (effect.Arguments[i] is not Expr.Variable v || !fields.TryGetValue(v.Name, out int index)
                    || index <= field || !projections.TryAdd(index, i))
                {
                    return false;
                }
            }

            EmitTupleArityGuard(input, tuple.Items.Count, failure);
            EmitFrameAllocation(function.Arity, function.Arity);
            for (int i = input - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, input - i);
            }

            SaveRequestField(input, field, 0);
            foreach (var (index, output) in projections.OrderBy(p => p.Value == input))
            {
                owner.EmitTuplePart(input, index, output);
            }

            ReloadOutgoingY(0, 0);
            var previous = EmitBranchCall(effect, location);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, input);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(suffix);
            for (int i = input - 1; i >= 0; i--)
            {
                ReloadOutgoingY(input - i, i);
            }

            EmitBranchTail(forward, function.Arity, previous);

            return true;
        }

        private bool TryEmitProjectedEffectDispatch(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [var first, var second]
                || first is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom a }, Pattern.Tuple x] }
                || second is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom b }, Pattern.Tuple y] }
                || a.Equals(b) || ReadProjectedEffectArm(first, x, failure) is not { } left
                || ReadProjectedEffectArm(second, y, failure) is not { } right)
            {
                return false;
            }

            int high = Label();
            int low = Label();
            bool ascending = CompareAtoms(a, b) < 0;
            owner.EmitAtomSelection(
                0,
                failure,
                ascending ? a.Name : b.Name,
                low,
                ascending ? b.Name : a.Name,
                high
            );
            Mark(high);
            (ascending ? right : left)();
            Mark(low);
            (ascending ? left : right)();

            return true;
        }

        private Action? ReadProjectedEffectArm(Clause clause, Pattern.Tuple tuple, int failure)
        {
            if (ReadIndependentFields(tuple, []) is not { } fields
                || clause.Body is not Expr.Sequence
                {
                    Items: [Expr.Call { Arguments: [] } effect, ..,
                    Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable key, ..] } tail]
                } body
                || !fields.TryGetValue(key.Name, out int index) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
            {
                return null;
            }

            Action? build = null;
            var constants = new List<Term>();
            if (body.Items.Count != 2 || tail.Arguments.Count != 1)
            {
                if (body.Items is not [_, Expr.Match
                    {
                        Pattern: Pattern.Variable options, Value: Expr.List
                        {
                            Tail: null, Items: [
                        var prefix, Expr.Tuple
                            {
                                Items: [var group, Expr.List
                                {
                                    Tail: null, Items: [
                            Expr.Tuple { Items: [var innerKey, Expr.Variable inner] }]
                                }]
                            },
                        Expr.Tuple { Items: [var directKey, Expr.Variable direct] }]
                        }
                    }, _]
                    || tail.Arguments is not [_, Expr.Variable passed, ..] || passed.Name != options.Name
                    || IsWildcard(options) || fields.ContainsKey(options.Name)
                    || !fields.TryGetValue(inner.Name, out int nested) || !fields.TryGetValue(direct.Name, out int root)
                    || nested >= root || !AttributeLiteral.TryNormalizeConstant(prefix, out Term first)
                    || !AttributeLiteral.TryNormalizeConstant(group, out Term outer)
                    || !AttributeLiteral.TryNormalizeConstant(innerKey, out Term innerTag)
                    || !AttributeLiteral.TryNormalizeConstant(directKey, out Term directTag))
                {
                    return null;
                }

                foreach (var argument in tail.Arguments.Skip(2))
                {
                    if (!AttributeLiteral.TryNormalizeConstant(argument, out Term value))
                    {
                        return null;
                    }

                    constants.Add(value);
                }

                build = () =>
                {
                    const int pairWords = 3;
                    const int consWords = 2;
                    EmitOwnedRecordHeap(3 * pairWords + 4 * consWords, 0);
                    EmitSavedTuplePart(
                        0,
                        nested,
                        XRegisterTag,
                        0
                    );
                    EmitSavedTuplePart(
                        0,
                        root,
                        XRegisterTag,
                        1
                    );
                    Pair(innerTag, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    Pair(directTag, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    Pair(outer, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
                    EmitBranchCons(() => owner.LiteralOperand(first), 0, 1);
                };
            }

            return () =>
            {
                EmitTupleArityGuard(1, tuple.Items.Count, failure);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitBranchCall(effect, location);
                build?.Invoke();
                EmitSavedTuplePart(
                    0,
                    index,
                    XRegisterTag,
                    0
                );
                for (int i = constants.Count - 1; i >= 0; i--)
                {
                    owner.EmitConstant(constants[i], i + 2);
                }

                EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, 1);
            };

            void Pair(Term keyTerm, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(keyTerm);
                owner.Operand(XRegisterTag, register);
            }
        }

        private bool TryEmitRecordListNotifications(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                return recursiveClosure is { CaptureCount: 0, SelfName: null, GuardFailure: null }
                    && TryEmitConstantMemberSend(function, failure);
            }

            return TryEmitTupleSelfNotification(function)
                || TryEmitConditionalCallBeforeTail(function)
                || TryEmitPairResultEffect(function)
                || TryEmitPairFieldsAndArithmetic(function, failure)
                || TryEmitRetainedHeadFold(function, failure)
                || TryEmitBoundMessageCallbacks(function)
                || TryEmitLookupRecordReply(function, failure)
                || TryEmitRecordListGuardUpdate(function, failure)
                || TryEmitKeyedCollectionUpdates(function, failure);
        }

        private bool TryEmitTupleSelfNotification(FunctionDefinition function)
        {
            if (function.Arity == 0 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call { Arguments: [var receiver, Expr.Tuple { Items: [var tag, Expr.Call self, ..] } tuple] } call
                } row]
                || !HasUnconditionalParameters(row) || !TryResolveOrdinaryCallTarget(call, out _) || !IsReceiverSelf(self)
                || !TryFoldSourceConstant(receiver, out _) || !TryFoldSourceConstant(tag, out _))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters) || !MatchesVariables(tuple.Items.Skip(2).ToArray(), parameters)
                || ReadCallArgumentConstructions(
                    call.Arguments,
                    -1,
                    variables,
                    inputs: parameters.Select((parameter, index) => (parameter.Name, index)).ToDictionary(p => p.Name, p => p.index),
                    isSelf: IsReceiverSelf
                ) is not { SelfRegister: not null, Moves.Count: 0, Loads.Count: 0 } plan)
            {
                return false;
            }

            EmitCallArgumentConstructions(plan, -1);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitConditionalCallBeforeTail(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [Expr.Case { Value: Expr.Call test } choice, Expr.Call tail]
                    }
                }] || IsWildcard(input) || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Call { Arguments: [Expr.Variable source, var extra] } effect
                || source.Name != input.Name || !TryFoldSourceConstant(extra, out var literal) || !TryFoldSourceConstant(no, out _)
                || !MatchesVariables(test.Arguments, input) || !MatchesVariables(tail.Arguments, input)
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            int execute = Label();
            int resume = Label();
            int invalid = Label();
            EmitBranchFrame(1, 0);
            var at = EmitBranchCall(test, location);
            EmitBooleanSelector(execute, resume, invalid);
            owner.EmitConstant(literal, 1);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(effect, at);
            Mark(resume);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(tail, 1, at);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitPairResultEffect(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [_, Expr.Tuple, _] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }],
                            Body: Expr.Sequence { Items: [Expr.Call effect, var terminal] }
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }], Body: Expr.Literal same }]
                    } choice
                }]
                || !DistinctBindings(input, value) || !TryResolveOrdinaryCallTarget(read, out _)
                || !MatchesVariables(effect.Arguments, value) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(terminal, out var result) || !atom.Equals(same.Value)
                || ReadCallArgumentConstructions(
                    read.Arguments,
                    -1,
                    variables,
                    inputs: new Dictionary<string, int> { [input.Name] = 0 }
                ) is not { Live: 1, Constructions.Count: > 0, Moves.Count: 0, Loads.Count: 0 } plan)
            {
                return false;
            }

            int alternative = Label();
            int bad = Label();
            EmitFrameAllocation(1, 0, plan.Constructions.Sum(item => item.HeapWords));
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            var at = EmitBranchCall(read, location);
            EmitCheckedPairSelector(tag, alternative, bad);
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(effect, at);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(0);
            Mark(alternative);
            EmitConfigurationAtomTest(atom, bad);
            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }

        private static Expr UnwrapIgnoredEffect(Expr expr) =>
            expr is Expr.Match { Pattern: Pattern.Variable target, Value: var effect } && IsWildcard(target) ? effect : expr;

        private bool TryEmitPairFieldsAndArithmetic(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second,
                        Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] }, Pattern.Variable number],
                    Body: Expr.Sequence
                    {
                        Items: [var initial, Expr.Call { Arguments: [Expr.Variable input, var key, Expr.List] } effect,
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable source,
                            Right: Expr.Literal { Value: Integer amount }
                        } binary]
                    }
                }]
                || !DistinctBindings([first, second, a, b, number]) || input.Name != first.Name || number.Name != source.Name
                || UnwrapIgnoredEffect(initial) is not Expr.Call call || !MatchesVariables(
                    call.Arguments,
                    second,
                    number,
                    a
                )
                || !TryResolveOrdinaryCallTarget(call, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryFoldSourceConstant(key, out _)
                || ReadCallArgumentConstructions(
                    effect.Arguments,
                    -1,
                    new Dictionary<string, int> { [b.Name] = 0, [number.Name] = 1, [first.Name] = 2 },
                    inputs: new Dictionary<string, int>()
                ) is not { Live: 0, Moves.Count: 0, Loads.Count: 1, Constants.Count: 1 } plan)
            {
                return false;
            }

            owner.EmitTupleCheck(2, 2, failure);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, 0, 0);
            SaveRequestField(2, 1, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(call, location);
            EmitCallArgumentConstructions(plan, -1);
            int slots = CompactCallSlots(new Dictionary<string, int> { [number.Name] = 1 }, 3);
            at = EmitBranchCall(effect, at);
            owner.EmitArithmeticLine(binary.SourceLine, ref at);
            EmitCheckedArithmetic(binary.Operator, 0);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }

        private bool TryEmitConstantMemberSend(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple],
                    Body: Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable pid, Right: Expr.Literal message } send
                }] || ReadTaggedProjection(tuple, pid.Name) is not [var projection])
            {
                return false;
            }

            EmitDetailRecordTest(
                0,
                projection.Arity,
                projection.Tag,
                failure
            );
            EmitFrameAllocation(1, 0);
            owner.EmitTuplePart(0, projection.Index, 0);
            owner.EmitConstant(message.Value, 1);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitBoundMessageCallbacks(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match { Pattern: Pattern.Variable message, Value: var expression }, Expr.Call
                        {
                            Arguments: [Expr.Fun
                            {
                                SelfName: null, Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable receiver, Right: Expr.Variable payload
                                    } send
                                } row]
                            } callback, Expr.Variable items]
                        } tail]
                    } body
                }]
                || !DistinctBindings(input, message) || items.Name != input.Name || payload.Name != message.Name
                || ReadTaggedProjection(tuple, receiver.Name) is not [_] || receiver.Name == message.Name
                || !TryResolveOrdinaryCallTarget(tail, out _) || !CanRejectClosureTupleAtEntry(callback))
            {
                return false;
            }

            if (body.Items.Count == 2 && TryFoldSourceConstant(expression, out var literal))
            {
                // Fold only the free message read. The callback head cannot
                // shadow it, and the send keeps its own source location.
                var closed = callback with { Clauses = [row with { Body = send with { Right = new Expr.Literal(literal) } }] };
                owner.EmitClosureAllocation(0, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitGeneralClosure(closed, heapChecked: true);
                EmitPreparedTail(tail, location);

                return true;
            }

            if (body.Items is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable mapped, Value: Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } mapper, Expr.Variable data]
                    } map
                }, _, _]
                || !DistinctBindings(input, message, mapped) || data.Name != input.Name
                || !CanRejectClosureTupleAtEntry(mapper) || !TryResolveOrdinaryCallTarget(map, out _)
                || ClosureCaptures.Capture(mapper, new Dictionary<string, Term> { [input.Name] = Nil.Value }).Count != 0
                || expression is not Expr.Tuple
                || ReadCallArgumentConstructions(
                    [expression],
                    -1,
                    variables,
                    inputs: new Dictionary<string, int> { [mapped.Name] = 0 }
                ) is not { Live: 1, Constructions.Count: > 0, Loads.Count: 0, Moves.Count: 0, Constants.Count: 0 } plan)
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 1, 1);
            SaveOutgoingX(0, 0);
            EmitGeneralClosure(mapper, heapChecked: true);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(map, location);
            owner.EmitClosureAllocation(plan.Constructions.Sum(item => item.HeapWords) + 1, 1, 1);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            // Core has already visited the first partial head. Its own closed
            // entry reports the failure directly, so no helper was materialized.
            anonymousFailureOrdinal = Math.Max(anonymousFailureOrdinal, 1);
            EmitGeneralClosure(callback, heapChecked: true, captureRegisters: new Dictionary<string, int> { [message.Name] = 0 });
            ReloadOutgoingY(0, 1);
            EmitBranchTail(tail, 1, at);

            return true;
        }

        private bool TryEmitRetainedHeadFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable state, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable saved, Value: Expr.Call
                            {
                                Function: AutoImportNames.Get,
                                DynamicRemote: false, Arguments: [var key]
                            } get
                        },
                        Expr.Match { Pattern: Pattern.Variable list, Value: Expr.Call read },
                        Expr.Call each,
                        Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, var first] } start,
                        var separator,
                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, var second, Expr.Variable tail] } fold]
                    }
                }]
                || !DistinctBindings([state, head, rest, saved, list]) || !owner.ResolvesErlangBif(get) || !TryFoldSourceConstant(key, out var name)
                || !MatchesVariables(read.Arguments, saved) || !MatchesVariables(each.Arguments, list, saved)
                || state.Name != a.Name || saved.Name != b.Name || head.Name != c.Name || rest.Name != tail.Name
                || !TryFoldSourceConstant(first, out var initial) || !TryFoldSourceConstant(second, out var seed)
                || UnwrapIgnoredEffect(separator) is not Expr.Call step || !MatchesVariables(step.Arguments, saved)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(each, out _)
                || !TryResolveOrdinaryCallTarget(start, out _) || !TryResolveOrdinaryCallTarget(step, out _)
                || !TryResolveOrdinaryCallTarget(fold, out _))
            {
                return false;
            }

            var bound = new[] { state, head, rest, saved, list }.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(callback, bound);
            if (captures.Count != 2 || !captures.ContainsKey(state.Name) || !captures.ContainsKey(saved.Name)
                || callback.Clauses[0].Patterns.Count + 2 > BeamWire.MaximumArity)
            {
                return false;
            }

            owner.EmitNonemptyList(1, failure);
            EmitFrameAllocation(2, 4);
            SaveOutgoingX(0, 3);
            owner.EmitListParts(
                1,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(name);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(read, location);
            ReloadOutgoingY(0, 1);
            at = EmitBranchCall(each, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 2);
            owner.EmitConstant(initial, 3);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(start, at);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(step, at);
            var previous = variables;
            var order = entryCaptureOrder;
            variables = new(StringComparer.Ordinal) { [state.Name] = 2, [saved.Name] = 1 };
            entryCaptureOrder = new Dictionary<string, int> { [state.Name] = 0, [saved.Name] = 1 };
            EmitGeneralClosure(callback);
            variables = previous;
            entryCaptureOrder = order;
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(seed, 1);
            EmitBranchTail(fold, 3, at);

            return true;
        }

        private void EmitAccessFailure(
            int label,
            Expr.RecordAccess access,
            int tag,
            int register,
            ref BeamSourceLocation at
        )
        {
            Mark(label);
            var line = new BeamSourceLocation(access.PreprocessorFile ?? location.File, access.SourceLine);
            if (line.Line > 0 && line != at)
            {
                owner.EmitLine(line);
                at = line;
            }

            owner.Op(BadRecord, tag, register);
        }

        private bool TryEmitLookupRecordReply(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom request }, Pattern.Variable key] },
                        Pattern.Variable from, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable reply, Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                    Arguments: [Expr.Variable source, Expr.Literal { Value: Integer index }, Expr.RecordAccess { Value: Expr.Variable input } field]
                                } read,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } absent }],
                                    Body: Expr.Literal missing
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable item], Body: Expr.Tuple
                                    {
                                        Items: [var status, Expr.RecordAccess { Value: Expr.Variable found } projection]
                                    }
                                }]
                            }
                        },
                        Expr.Tuple { Items: [var tag, Expr.Variable result, Expr.Variable retained] }]
                    }
                }]
                || !DistinctBindings([key, from, state, reply, item]) || key.Name != source.Name || input.Name != state.Name
                || !absent.Equals(missing.Value) || item.Name != found.Name || result.Name != reply.Name || retained.Name != state.Name
                || !TryFoldSourceConstant(status, out var ok) || !TryFoldSourceConstant(tag, out var marker))
            {
                return false;
            }

            int nonempty = Label();
            int wrongItem = Label();
            int wrongState = Label();
            EmitDetailRecordTest(
                0,
                2,
                request,
                failure
            );
            EmitDetailRecordTest(
                2,
                field.Arity,
                Term.A(field.Name),
                wrongState
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(2, field.Index, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(index, 1);
            var at = EmitBranchCall(read, location);
            owner.EmitAtomTest(
                0,
                absent.Name,
                nonempty,
                AtomTypeBits | TupleTypeBits
            );
            ReturnReply(false);
            Mark(nonempty);
            EmitDetailRecordTest(
                0,
                projection.Arity,
                Term.A(projection.Name),
                wrongItem,
                TupleTypeBits
            );
            ReturnReply(true);
            EmitAccessFailure(
                wrongItem,
                projection,
                XRegisterTag,
                0,
                ref at
            );
            EmitAccessFailure(
                wrongState,
                field,
                XRegisterTag,
                2,
                ref at
            );

            return true;

            void ReturnReply(bool hit)
            {
                EmitOwnedRecordHeap(hit ? 7 : 4, hit ? 1 : 0);
                if (hit)
                {
                    owner.EmitTuplePart(0, projection.Index, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2, 0);
                    owner.LiteralOperand(ok);
                    owner.Operand(XRegisterTag, 0);
                }

                owner.EmitTupleHeader(XRegisterTag, 3, 0);
                owner.LiteralOperand(marker);
                if (hit)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(absent);
                }

                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private static bool IsSingleFieldReply(
            Expr expr,
            Expr.RecordAccess field,
            Pattern.Variable result,
            out Term atom
        )
        {
            atom = null!;

            return field.Value is Expr.Variable old && expr is Expr.Tuple
            {
                Items: [var tag, Expr.RecordUpdate { Value: Expr.Variable input, Fields: [{ Index: var position, Value: Expr.Variable assigned }] } update]
            }
                && update.Name == field.Name && update.Arity == field.Arity && old.Name == input.Name
                && field.Index == position && assigned.Name == result.Name && TryFoldSourceConstant(tag, out atom);
        }

        private void EmitSingleFieldReply(
            Expr.RecordAccess field,
            Term tag,
            int state,
            int? saved,
            int frame,
            bool fresh = false
        )
        {
            EmitOwnedRecordHeap(field.Arity + 1 + 3, saved.HasValue ? 0 : 1);
            if (fresh && saved is int slot)
            {
                owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
                owner.Operand(BeamWire.UnsignedTag, field.Arity);
                owner.EmitTypedRegister(state, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, field.Index + 1);
                owner.EmitTypedRegister(slot, ProperListTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                EmitOwnedRecordUpdate(
                    field.Arity,
                    YRegisterTag,
                    state,
                    0,
                    [(field.Index, saved.HasValue ? YRegisterTag : XRegisterTag, saved ?? 0, null)]
                );
            }

            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitRecordListGuardUpdate(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable key,
                        Pattern.Variable ignored]
                    }, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest },
                            Value: Expr.RecordAccess { Value: Expr.Variable input } field
                        } match,
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable left,
                                    Right: Expr.RecordAccess { Value: Expr.Variable item } test
                                },
                                Body: Expr.Tuple { Items: [var x, var y, Expr.Variable original] }
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Pattern.Variable result, Value: Expr.Call
                                        {
                                            Arguments: [Expr.Variable k, var position, Expr.RecordAccess same]
                                        } remove
                                    }, Expr.Call publish, var reply]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings([key, ignored, state, head, rest, result]) || state.Name != input.Name || key.Name != left.Name
                || head.Name != item.Name || original.Name != state.Name || k.Name != key.Name || !SameField(same, field)
                || !TryFoldSourceConstant(x, out var stop) || !TryFoldSourceConstant(y, out var reason)
                || !TryFoldSourceConstant(position, out var index) || !IsSingleFieldReply(
                    reply,
                    field,
                    result,
                    out var marker
                )
                || !TryResolveOrdinaryCallTarget(remove, out _) || !MatchesVariables(publish.Arguments, result)
                || !TryResolveOrdinaryCallTarget(publish, out _))
            {
                return false;
            }

            int invalid = Label();
            int bad = Label();
            int replace = Label();
            EmitDetailRecordTest(
                0,
                3,
                tag,
                failure
            );
            EmitDetailRecordTest(
                1,
                field.Arity,
                Term.A(field.Name),
                invalid
            );
            owner.EmitTuplePart(1, field.Index, 2);
            owner.EmitNonemptyList(2, bad);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            EmitDetailRecordTest(
                3,
                test.Arity,
                Term.A(test.Name),
                replace
            );
            owner.EmitTuplePart(3, test.Index, 3);
            owner.Op(ExactEqualTest, LabelTag, replace);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 3);
            EmitOwnedRecordHeap(4, 2);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(stop);
            owner.LiteralOperand(reason);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(replace);
            EmitFrameAllocation(3, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(index, 1);
            var at = EmitBranchCall(remove, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(publish, at);
            EmitSingleFieldReply(
                field,
                marker,
                1,
                0,
                2
            );
            Mark(bad);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 2);
            EmitAccessFailure(
                invalid,
                field,
                XRegisterTag,
                1,
                ref at
            );

            return true;
        }

        private bool TryEmitKeyedCollectionUpdates(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom add },
                        Pattern.Variable target, Pattern.Variable x, Pattern.Variable y]
                    }, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call effect, Expr.Match
                        {
                            Pattern: Pattern.Variable next, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.RecordAccess { Value: Expr.Variable input } field,
                                Right: Expr.List { Tail: null, Items: [var added] }
                            } append
                        }, Expr.Call publish, var reply]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom remove }, Pattern.Variable key] }, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable list, Value: Expr.RecordAccess { Value: Expr.Variable source } old },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                    Arguments: [Expr.Variable lookup, var index, Expr.Variable rows]
                                } find,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple selected],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match { Pattern: Pattern.Variable message, Value: var literal },
                                    Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable receiver, Right: Expr.Variable value } send,
                                    Expr.Call { Arguments: [Expr.Variable argument, var position, Expr.Variable original] } delete]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                    Body: Expr.Variable empty
                                }]
                            } decision
                        }, var response]
                    }
                }]
                || !DistinctBindings([target, x, y, state, next]) || !MatchesVariables(effect.Arguments, target)
                || !TryResolveOrdinaryCallTarget(effect, out _) && (effect.DynamicRemote || effect.Function != AutoImportNames.Link || !owner.ResolvesErlangBif(effect))
                || state.Name != input.Name || !MatchesVariables(publish.Arguments, next) || !TryResolveOrdinaryCallTarget(publish, out _)
                || (added is Expr.RecordConstruction construction ? RecordExpressions.Create(construction) : added) is not Expr.Tuple
                { Items: [var name, Expr.Variable pid, Expr.Variable a, Expr.Variable b] }
                || pid.Name != target.Name || a.Name != x.Name || b.Name != y.Name || !TryFoldSourceConstant(name, out var record)
                || !IsSingleFieldReply(
                    reply,
                    field,
                    next,
                    out var firstTag
                )
                || !DistinctBindings([key, second, list, result, message, new Pattern.Variable(receiver.Name)])
                || !IsSingleFieldReply(
                    response,
                    old,
                    result,
                    out var secondTag
                ) || source.Name != second.Name
                || key.Name != lookup.Name || rows.Name != list.Name || empty.Name != list.Name || value.Name != message.Name
                || key.Name != argument.Name || original.Name != list.Name || !TryResolveOrdinaryCallTarget(delete, out _)
                || !TryFoldSourceConstant(literal, out var payload) || !TryFoldSourceConstant(index, out var column)
                || !TryFoldSourceConstant(position, out var deletion) || ReadTaggedProjection(selected, receiver.Name) is not [var member])
            {
                return false;
            }

            int insert = Label();
            int clear = Label();
            int missing = Label();
            int join = Label();
            int badState = Label();
            int badCase = Label();
            int badOther = Label();
            owner.EmitTupleArityDispatch(failure, [(2, clear), (4, insert)]);
            Arm(insert, add);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitRecordTest(
                badState,
                YRegisterTag,
                1,
                Term.A(field.Name),
                field.Arity
            );
            EmitOwnedRecordHeap(5 + ConsHeapWords, 0);
            owner.EmitTuplePart(
                2,
                2,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                2,
                3,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 4, 0);
            owner.LiteralOperand(record);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
            owner.EmitTuplePart(
                1,
                field.Index,
                0,
                YRegisterTag
            );
            EmitFrameInitialization(2, 3);
            EmitRangeTrim(1, 2);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            SaveOutgoingX(0, 1);
            EmitBranchCall(publish, at);
            EmitSingleFieldReply(
                field,
                firstTag,
                0,
                1,
                2,
                fresh: true
            );

            Arm(clear, remove);
            EmitDetailRecordTest(
                1,
                old.Arity,
                Term.A(old.Name),
                badOther
            );
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            SaveRequestField(1, old.Index, 1);
            SaveRequestField(0, 1, 0);
            at = Lookup(
                find,
                column,
                location,
                false
            );
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            EmitDetailRecordTest(
                0,
                member.Arity,
                member.Tag,
                badCase,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, member.Index, 0);
            owner.EmitConstant(payload, 1);
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            at = Lookup(
                delete,
                deletion,
                at,
                true
            );
            JumpTo(join);
            Mark(missing);
            ReloadOutgoingY(1, 0);
            Mark(join);
            EmitSingleFieldReply(
                old,
                secondTag,
                2,
                null,
                3
            );
            EmitAccessFailure(
                badState,
                field,
                YRegisterTag,
                1,
                ref at
            );
            Mark(badCase);
            at = CaseSourceLocation(decision) ?? CallLocation(find, location);
            EmitCaseEnd(at);
            EmitAccessFailure(
                badOther,
                old,
                XRegisterTag,
                1,
                ref at
            );

            return true;

            void Arm(int label, Atom tag)
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, tag.Name, failure);
            }

            BeamSourceLocation Lookup(
                Expr.Call call,
                Term fieldIndex,
                BeamSourceLocation previous,
                bool release
            )
            {
                owner.EmitConstant(fieldIndex, 1);
                ReloadOutgoingY(1, 2);
                ReloadOutgoingY(0, 0);
                if (release)
                {
                    EmitFrameInitialization(0, 2);
                }

                return EmitBranchCall(call, previous);
            }
        }

        private enum FieldFact
        {
            Boolean,
            Process,
            BoundedNumber,
            Integer,
            Reference,
            ReferenceList,
            ProperList
        }

        // A call cycle preserves the incoming fact only if every incoming
        // edge supplies it, including initial constructors and catch exits.
        // Track one projection at a time, without trusting a record tag to
        // constrain the values stored in the other fields.
        private bool HasProjectedInput(
            FunctionDefinition function,
            int position,
            int? field,
            FieldFact fact,
            Action<long>? readBound = null
        )
        {
            var visited = new HashSet<(string, int, int, int?, FieldFact)>();
            bool seeded = false;

            return Input(
                function,
                position,
                field,
                fact
            ) && seeded;

            bool Input(
                FunctionDefinition target,
                int argument,
                int? index,
                FieldFact needed
            )
            {
                if (owner.IsDeclaredNative((target.Name, target.Arity)))
                {
                    return false;
                }

                return !visited.Add((target.Name, target.Arity, argument, index, needed))
                    || HasOnlyLocalCalls(
                        target,
                        target.Arity,
                        (caller, call) =>
                    {
                        var clause = caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call));
                        if (clause is null)
                        {
                            return false;
                        }

                        var prefix = new List<Expr>();
                        foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
                        {
                            int at = Array.FindIndex(sequence.Items.ToArray(),
                                step => LocalFunctionEntries.Walk(step).Any(nested => ReferenceEquals(nested, call)));
                            if (at > 0)
                            {
                                prefix.AddRange(sequence.Items.Take(at));
                            }
                        }

                        return Value(
                            call.Arguments[argument],
                            new(caller, clause, prefix),
                            index,
                            needed
                        );
                    }
                    );
            }

            bool Value(
                Expr node,
                RecordProofScope scope,
                int? index,
                FieldFact needed
            )
            {
                switch (node)
                {
                    case Expr.Variable variable:
                        return Binding(
                            variable.Name,
                            scope,
                            index,
                            needed
                        );
                    case Expr.Sequence { Items: [.., var last] } sequence:
                        return Value(
                            last,
                            scope with { Prefix = [.. scope.Prefix, .. sequence.Items.SkipLast(1)] },
                            index,
                            needed
                        );
                    case Expr.Block block:
                        return Value(
                            block.Body,
                            scope,
                            index,
                            needed
                        );
                    case Expr.Case decision:
                        return decision.Clauses.All(row => Value(
                            row.Body,
                            scope,
                            index,
                            needed
                        ));
                    case Expr.Try { Clauses.Count: 0 } region:
                        return Value(
                            region.Body,
                            scope,
                            index,
                            needed
                        )
                            && region.Catches.All(row => Value(
                                row.Body,
                                scope,
                                index,
                                needed
                            ));
                    case Expr.RecordConstruction record when index.HasValue && record.Wildcard is null:
                        return Value(
                            RecordExpressions.Create(record),
                            scope,
                            index,
                            needed
                        );
                    case Expr.Tuple tuple when index is int slot && slot < tuple.Items.Count:
                        return Value(
                            tuple.Items[slot],
                            scope,
                            null,
                            needed
                        );
                    case Expr.RecordUpdate update when index is int offset && offset < update.Arity:
                        var replacement = update.Fields.FirstOrDefault(part => part.Index == offset);

                        return replacement is null ? Value(
                            update.Value,
                            scope,
                            offset,
                            needed
                        )
                            : Value(
                                replacement.Value,
                                scope,
                                null,
                                needed
                            );
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target):
                        if (owner.IsDeclaredNative((target.Name, target.Arity)))
                        {
                            return false;
                        }

                        if (index is null && needed is FieldFact.ProperList or FieldFact.ReferenceList && ReadRemoval(target) is not null)
                        {
                            return Value(
                                call.Arguments[1],
                                scope,
                                null,
                                needed
                            );
                        }

                        return !visited.Add((target.Name, target.Arity, -1, index, needed))
                            || target.Clauses.All(row => Value(
                                row.Body,
                                new(target, row, []),
                                index,
                                needed
                            ));
                    case Expr.If clamped when index is null && needed == FieldFact.BoundedNumber:
                        if (!ReadClampedValue(clamped, out var maximum, out _) || maximum.Value < long.MinValue || maximum.Value > long.MaxValue)
                        {
                            return false;
                        }

                        readBound?.Invoke((long)maximum.Value);
                        seeded = true;

                        return true;
                    case Expr.Call call when index is null && needed == FieldFact.Reference && owner.ResolvesErlangBif(call)
                        && (call.Function, call.Arguments.Count) is (AutoImportNames.Monitor, 2) or (AutoImportNames.MakeRef, 0):
                    case Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } } when index is null && needed == FieldFact.Boolean:
                    case Expr.Literal { Value: Integer } when index is null && needed == FieldFact.Integer:
                        seeded = true;

                        return true;
                    case Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } binary
                        when index is null && needed == FieldFact.Integer:
                        return Value(
                            binary.Left,
                            scope,
                            null,
                            needed
                        ) && Value(
                            binary.Right,
                            scope,
                            null,
                            needed
                        );
                    case Expr.List list when index is null && needed is FieldFact.ProperList or FieldFact.ReferenceList:
                        if (needed == FieldFact.ReferenceList && !list.Items.All(item => Value(
                            item,
                            scope,
                            null,
                            FieldFact.Reference
                        )))
                        {
                            return false;
                        }

                        if (list.Tail is not null)
                        {
                            return Value(
                                list.Tail,
                                scope,
                                null,
                                needed
                            );
                        }

                        seeded = true;

                        return true;
                    case Expr.Literal { Value: Nil } when index is null && needed is FieldFact.ProperList or FieldFact.ReferenceList:
                        seeded = true;

                        return true;
                    default:
                        return false;
                }
            }

            bool Binding(
                string name,
                RecordProofScope scope,
                int? index,
                FieldFact needed
            )
            {
                if (index is null && needed == FieldFact.Process && ClauseBindsName(scope.Clause.Patterns, name)
                    && ProvesUnaryGuard(scope.Clause.Guard, name, AutoImportNames.IsPid))
                {
                    seeded = true;

                    return true;
                }

                for (int cursor = scope.Prefix.Count - 1; cursor >= 0; cursor--)
                {
                    if (scope.Prefix[cursor] is Expr.Match { Pattern: Pattern.Variable bound } match && name == bound.Name)
                    {
                        return Value(
                            match.Value,
                            scope with { Prefix = scope.Prefix.Take(cursor).ToArray() },
                            index,
                            needed
                        );
                    }
                }

                for (int argument = 0; argument < scope.Clause.Patterns.Count; argument++)
                {
                    var pattern = scope.Clause.Patterns[argument];
                    if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var whole, out var shape))
                    {
                        if (whole.Name == name)
                        {
                            return Input(
                                scope.Function,
                                argument,
                                index,
                                needed
                            );
                        }

                        pattern = shape;
                    }

                    if (pattern is Pattern.Variable input && input.Name == name)
                    {
                        return Input(
                            scope.Function,
                            argument,
                            index,
                            needed
                        );
                    }

                    if (index is null && pattern is Pattern.Tuple tuple)
                    {
                        if (needed is FieldFact.ProperList or FieldFact.ReferenceList)
                        {
                            int projected = Array.FindIndex(tuple.Items.ToArray(),
                                item => item is Pattern.List { Tail: Pattern.Variable suffix } && suffix.Name == name);
                            if (projected >= 0)
                            {
                                return Input(
                                    scope.Function,
                                    argument,
                                    projected,
                                    needed
                                );
                            }
                        }

                        int slot = Array.FindIndex(tuple.Items.ToArray(), item => item is Pattern.Variable variable && variable.Name == name);
                        if (slot >= 0)
                        {
                            return Input(
                                scope.Function,
                                argument,
                                slot,
                                needed
                            );
                        }
                    }

                    if (index is null && needed is FieldFact.ProperList or FieldFact.ReferenceList
                        && pattern is Pattern.List { Tail: Pattern.Variable tail } && tail.Name == name)
                    {
                        return Input(
                            scope.Function,
                            argument,
                            null,
                            needed
                        );
                    }
                }

                return false;
            }
        }

        private (Expr.Call Missing, Expr.Call Recur)? ReadRemoval(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable _, var nil], Body: Expr.Call { Function: AutoImportNames.Throw, Arguments.Count: 1 } missing },
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.List { Items: [Pattern.Variable same], Tail: Pattern.Variable tail }],
                    Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Pattern.Variable target, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                    Body: Expr.List { Items: [Expr.Variable saved], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }]
                || !IsEmptyListPattern(nil) || !owner.ResolvesErlangBif(missing)
                || key.Name != same.Name || tail.Name != result.Name || !DistinctBindings(key, tail)
                || !DistinctBindings(target, head, rest) || head.Name != saved.Name
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, target, rest))
            {
                return null;
            }

            return (missing, recur);
        }

        private bool TryEmitReferenceRemoval(FunctionDefinition function)
        {
            if (function.IsInlineFailure || ReadRemoval(function) is not { } plan
                || ReadLiteralRaise(plan.Missing) is not { } failure
                || !HasProjectedInput(
                    function,
                    1,
                    null,
                    FieldFact.ReferenceList
                ))
            {
                return false;
            }

            int empty = Label();
            int next = Label();
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.EmitTypedRegister(2, ReferenceTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(next);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            EmitBranchCall(plan.Recur, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(empty);
            EmitLiteralRaise(failure, null);

            return true;
        }

        private bool TryEmitProtectedListChange(FunctionDefinition function)
        {
            if (function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, AliasPattern alias], Body: Expr.Try
                    {
                        Clauses.Count: 0, After: null,
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call { Module: null, DynamicRemote: false } change },
                            Expr.Match
                            {
                                Pattern: Pattern.Variable changed, Value: Expr.RecordUpdate
                                {
                                    Value: Expr.Variable baseValue, Fields: [
                                    { Value: Expr.Variable updated },
                                    {
                                        Value: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                            Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer delta }
                                        } arithmetic
                                    }]
                                } update
                            },
                            Expr.Call finish]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                            Pattern.Literal { Value: Atom exception }, Pattern.Literal reason, var stack]
                                }], Body: Expr.Variable original
                            }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var state, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] fields }
                || update.Name != tag.Name || fields.Count != update.Arity || update.Arity >= RecordUpdateArityLimit
                || state.Name != original.Name || state.Name != baseValue.Name || updated.Name != result.Name
                || !IsWildcard(stack) || !MatchesVariables(finish.Arguments, changed) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !localFunctions.TryGetValue((change.Function, 2), out var worker)
                || owner.IsDeclaredNative((worker.Name, worker.Arity)) || ReadRemoval(worker) is null)
            {
                return false;
            }

            int list = update.Fields[0].Index;
            int count = update.Fields[1].Index;
            if (list >= count || fields[list] is not Pattern.Variable items || fields[count] is not Pattern.Variable number
                || !fields.Skip(1).Select((p, index) => index + 1 == list || index + 1 == count || IsWildcard(p)).All(valid => valid)
                || !DistinctBindings(
                    state,
                    key,
                    items,
                    number,
                    result,
                    changed
                )
                || !MatchesVariables(change.Arguments, key, items) || previous.Name != number.Name
                || !HasProvenRecordInput(
                    function,
                    1,
                    tag.Name,
                    fields.Count
                )
                || !HasProjectedInput(
                    function,
                    1,
                    list,
                    FieldFact.ProperList
                )
                || !HasProjectedInput(
                    function,
                    1,
                    count,
                    FieldFact.Integer
                ))
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            owner.EmitTuplePart(1, list, 2);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(change, location);
            EmitSavedTuplePart(
                0,
                count,
                XRegisterTag,
                1
            );
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
            EmitCheckedArithmetic(arithmetic.Operator, 2);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(list, XRegisterTag, 0, null), (count, XRegisterTag, 1, null)],
                fieldTypes: new Dictionary<int, (int Type, long? Lower)>
                {
                    [list] = (ProperListTypeBits, null),
                    [count] = (IntegerTypeBits, null)
                }
            );
            EmitBranchCall(finish, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(exception);
            EmitColumnComparison(1, reason.Value, propagate);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        // The successful guard selects the bound itself. Its other edge
        // includes non-numeric terms only if they sort below a number, which
        // is impossible in Erlang term order.
        private static bool ReadClampedValue(Expr expression, out Integer limit, out string source)
        {
            limit = null!;
            source = string.Empty;
            if (expression is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Literal { Value: Integer size }, Right: Expr.Variable value },
                        Body: Expr.Literal selected
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable other }]
                }
                || !size.Equals(selected.Value) || other.Name != value.Name)
            {
                return false;
            }

            source = value.Name;
            limit = size;

            return true;
        }

        private bool TryEmitCountedInitialization(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable key, Pattern.Variable mode, Pattern.Variable ownerValue],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable token, Value: Expr.Call { Arguments.Count: 0 } make },
                    Expr.Match { Pattern: Pattern.Variable setting, Value: Expr.Call { Arguments: [var option] } read },
                    Expr.Match { Pattern: Pattern.Variable header, Value: Expr.RecordConstruction { Wildcard: null } config },
                    Expr.Match { Pattern: Pattern.Variable bound, Value: var condition },
                    Expr.Match { Pattern: Pattern.Variable state, Value: Expr.RecordConstruction { Wildcard: null } defaults },
                    Expr.Call
                        {
                            Arguments: [Expr.Variable first, Expr.Call
                            {
                                Arguments: [
                        Expr.Variable configArg, Expr.Variable saved, var seed, Expr.Variable original]
                            } prepare,
                        Expr.Variable preserved, var extra]
                        } finish]
                    }
                }]
                || !DistinctBindings(
                    input,
                    key,
                    mode,
                    ownerValue,
                    token,
                    setting,
                    header,
                    bound,
                    state
                )
                || !ReadClampedValue(condition, out var maximum, out var source) || source != setting.Name
                || make.DynamicRemote || make.Module is null && !TryResolveOrdinaryCallTarget(make, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryFoldSourceConstant(option, out var subject)
                || !TryFoldSourceConstant(seed, out var start) || !TryFoldSourceConstant(extra, out var tail)
                || first.Name != header.Name || configArg.Name != header.Name || saved.Name != state.Name
                || original.Name != input.Name || preserved.Name != state.Name
                || RecordExpressions.Create(config) is not Expr.Tuple head || RecordExpressions.Create(defaults) is not Expr.Tuple initial)
            {
                return false;
            }

            var sources = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [key.Name] = 3,
                [mode.Name] = 2,
                [ownerValue.Name] = 1,
                [token.Name] = 0
            };
            if (head.Items.Any(item => !TryFoldSourceConstant(item, out _)
                    && !(item is Expr.Variable v && (v.Name == setting.Name || sources.ContainsKey(v.Name))))
                || initial.Items.Any(item => !TryFoldSourceConstant(item, out _)
                    && !(item is Expr.Variable v && v.Name == bound.Name)))
            {
                return false;
            }

            int merge = Label();
            EmitBranchFrame(4, 1);
            var at = EmitBranchCall(make, location);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(subject, 0);
            at = EmitBranchCall(read, at);
            Construct(head, 3, setting.Name);
            owner.Op(IsLess, LabelTag, merge);
            owner.LiteralOperand(maximum);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(maximum, 0);
            Mark(merge);
            Construct(initial, 2, bound.Name);
            owner.EmitConstant(start, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(4, 3);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 2);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(prepare, at);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(tail, 3);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(finish, 2, at);

            return true;

            void Construct(Expr.Tuple tuple, int slot, string live)
            {
                EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
                owner.EmitTupleHeader(YRegisterTag, tuple.Items.Count, slot);
                foreach (var field in tuple.Items)
                {
                    if (field is Expr.Variable v)
                    {
                        if (v.Name == live)
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        else
                        {
                            owner.Operand(YRegisterTag, sources[v.Name]);
                        }
                    }
                    else
                    {
                        TryFoldSourceConstant(field, out var literal);
                        owner.LiteralOperand(literal);
                    }
                }
            }
        }

        private bool TryEmitCountedQueue(FunctionDefinition function)
        {
            if (function.Clauses is not [var early,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Pattern: Pattern.Variable ticket, Value: Expr.Call { Arguments: [var kind, Expr.Variable recipient] } create },
                Expr.Call { Arguments: [Expr.Variable notified, var message] } effect,
                Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [
                            { Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail } },
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Variable current,
                                    Right: Expr.Literal { Value: Integer step }
                                } increment
                            }, ..]
                        } update]
                    }
                } active]
                || active.Patterns is not [.., AliasPattern alias] || early.Patterns is not [.., AliasPattern alternate]
                || !TryReadPatternAlias(alias, out var state, out var pattern) || !TryReadPatternAlias(alternate, out var prior, out var old)
                || pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] fields }
                || old is not Pattern.Tuple { Items: [Pattern.Literal other, ..] before }
                || !tag.Equals(other.Value) || tag.Name != update.Name || fields.Count != update.Arity || before.Count != update.Arity
                || update.Arity >= RecordUpdateArityLimit || target.Name != state.Name || head.Name != ticket.Name
                || recipient.Name != notified.Name || !TryFoldSourceConstant(kind, out var category)
                || !TryFoldSourceConstant(message, out var eventName) || !TryFoldSourceConstant(update.Fields[^1].Value, out var completed)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(effect, out _))
            {
                return false;
            }

            int list = update.Fields[0].Index;
            int count = update.Fields[1].Index;
            int flag = update.Fields[^1].Index;
            int input = function.Arity - 1;
            if (list >= count || count >= flag || fields[list] is not Pattern.Variable items || items.Name != tail.Name
                || fields[count] is not Pattern.Variable number || number.Name != current.Name
                || !HasProvenRecordInput(
                    function,
                    input,
                    tag.Name,
                    fields.Count
                )
                || !HasProjectedInput(
                    function,
                    input,
                    count,
                    FieldFact.Integer
                ))
            {
                return false;
            }

            int waiting;
            bool unique = false;
            long? upper = null;
            long? shifted = null;
            int empty = 0;
            if (input == 0 && update.Fields.Count == 4 && early.Guard is null && early.Body is Expr.Variable result
                && prior.Name == result.Name && !IsWildcard(prior))
            {
                waiting = update.Fields[2].Index;
                if (waiting <= count || waiting >= flag || !IsEmptyListPattern(before[waiting])
                    || !Clear(before, waiting) || !Clear(
                        fields,
                        list,
                        count,
                        waiting
                    )
                    || fields[waiting] is not Pattern.List { Items: [Pattern.Variable first], Tail: Pattern.Variable rest }
                    || first.Name != recipient.Name || update.Fields[2].Value is not Expr.Variable leftover || rest.Name != leftover.Name
                    || !DistinctBindings(
                        first,
                        rest,
                        state,
                        items,
                        number,
                        ticket
                    )
                    || !HasProjectedInput(
                        function,
                        input,
                        waiting,
                        FieldFact.ProperList
                    ))
                {
                    return false;
                }

                // The update from a preceding protected call is a fresh
                // tuple only when no intervening expression can alias it.
                unique = HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, invocation) =>
                    caller.Clauses.Any(row => HasUnshadowedInvocation(row, invocation)
                        && row.Body is Expr.Try
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Pattern.Variable earlier, Value: Expr.Call { Arguments: [Expr.Variable _, Expr.Variable _] } },
                            Expr.Match { Pattern: Pattern.Variable temporary, Value: Expr.RecordUpdate { Fields.Count: >= 2 } write },
                            Expr.Call last]
                            }
                        }
                        && ReferenceEquals(last, invocation) && write.Name == update.Name && write.Arity == update.Arity
                        && MatchesVariables(last.Arguments, temporary) && !IsWildcard(temporary)
                        && earlier.Name != temporary.Name && !ClauseBindsName(row.Patterns, temporary.Name)
                        && write.Value is Expr.Variable && write.Fields.All(f => f.Value is Expr.Variable or Expr.Literal
                            or Expr.Binary { Left: Expr.Variable, Right: Expr.Literal }))
                );
                empty = Label();
                owner.EmitTuplePart(0, waiting, 1);
                owner.EmitNonemptyList(1, empty);
                EmitFrameAllocation(2, 3);
                SaveOutgoingX(0, 2);
                owner.EmitListParts(
                    1,
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
                ReloadOutgoingY(1, 1);
            }
            else if (input == 1 && update.Fields.Count == 3 && active.Patterns[0] is Pattern.Variable item
                && item.Name == recipient.Name && DistinctBindings(
                    item,
                    state,
                    items,
                    number,
                    ticket
                )
                && early.Patterns[0] is Pattern.Variable deferred
                && early.Guard is Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable size, Right: Expr.Variable limit }
                && early.Body is Expr.RecordUpdate
                {
                    Value: Expr.Variable baseValue, Fields: [
                    { Index: var queue, Value: Expr.List { Items: [Expr.Variable added], Tail: Expr.Variable previous } }]
                } delay
                && baseValue.Name == prior.Name && delay.Name == tag.Name && delay.Arity == fields.Count
                && queue > count && before[queue] is Pattern.Variable queued && queued.Name == previous.Name
                && added.Name == deferred.Name && before[count] is Pattern.Variable length && length.Name == size.Name)
            {
                waiting = queue;
                int threshold = Array.FindIndex(before.ToArray(), p => p is Pattern.Variable v && v.Name == limit.Name);
                if (threshold <= 0 || before[threshold] is not Pattern.Variable maximum
                    || !DistinctBindings(
                        deferred,
                        prior,
                        length,
                        maximum,
                        queued
                    )
                    || !Clear(
                        before,
                        waiting,
                        count,
                        threshold
                    ) || !Clear(fields, count, list)
                    || !HasProjectedInput(
                        function,
                        input,
                        threshold,
                        FieldFact.BoundedNumber,
                        value => upper = upper.HasValue ? Math.Max(value, upper.Value) : value
                    )
                    || !upper.HasValue || step.Value + upper.Value < long.MinValue || step.Value + upper.Value > long.MaxValue)
                {
                    return false;
                }

                shifted = (long)(step.Value + upper.Value);
                int ready = Label();
                owner.EmitTuplePart(1, count, 2);
                owner.EmitTuplePart(1, threshold, 3);
                owner.Op(IsGreaterOrEqual, LabelTag, ready);
                owner.EmitTypedRegister(2, IntegerTypeBits);
                owner.EmitTypedRegister(3, NumberTypeBits, upper: upper);
                EmitOwnedRecordHeap(update.Arity + 1 + ConsHeapWords, 2);
                owner.EmitTuplePart(1, waiting, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    XRegisterTag,
                    1,
                    0,
                    [(waiting, XRegisterTag, 0, null)],
                    operandType: ConsTypeBits,
                    forceCopy: true
                );
                owner.instructions.WriteByte(Return);
                Mark(ready);
                EmitBranchFrame(3, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                return false;
            }

            int record = input == 0 ? 2 : 1;
            int saved = input == 0 ? 1 : 2;
            owner.EmitConstant(category, 0);
            var at = EmitBranchCall(create, location);
            owner.Op(Swap, YRegisterTag, saved);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(eventName, 1);
            at = EmitBranchCall(effect, at);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitSavedTuplePart(
                record,
                list,
                XRegisterTag,
                0
            );
            if (input == 0)
            {
                EmitSavedTuplePart(
                    record,
                    count,
                    XRegisterTag,
                    1
                );
            }

            EmitBranchCons(() => owner.Operand(YRegisterTag, saved), 0, 0);
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            EmitCheckedArithmetic(increment.Operator, input == 0 ? 2 : 1);
            owner.EmitTypedRegister(
                input == 0 ? 1 : 0,
                IntegerTypeBits,
                upper: upper,
                registerTag: input == 0 ? XRegisterTag : YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            if (input == 0)
            {
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    record,
                    0,
                    [(list, XRegisterTag, 0, null), (count, XRegisterTag, 1, null), (waiting, YRegisterTag, 0, null), (flag, 0, 0, completed)],
                    unique: unique,
                    fieldTypes: new Dictionary<int, (int Type, long? Lower)>
                    {
                        [list] = (ConsTypeBits, null),
                        [count] = (IntegerTypeBits, null),
                        [waiting] = (ProperListTypeBits, null)
                    }
                );
            }
            else
            {
                EmitStackUpdateHeader(
                    update.Arity,
                    record,
                    0,
                    false,
                    3
                );
                owner.Operand(BeamWire.UnsignedTag, list + 1);
                owner.EmitTypedRegister(0, ConsTypeBits);
                owner.Operand(BeamWire.UnsignedTag, count + 1);
                owner.EmitTypedRegister(1, IntegerTypeBits, upper: shifted);
                owner.Operand(BeamWire.UnsignedTag, flag + 1);
                owner.LiteralOperand(completed);
            }

            owner.EmitFrameReturn(3);
            if (input == 0)
            {
                Mark(empty);
                owner.instructions.WriteByte(Return);
            }

            return true;

            static bool Clear(IReadOnlyList<Pattern> pattern, params int[] selected) =>
                pattern.Skip(1).Select((item, i) => IsWildcard(item) || selected.Contains(i + 1)).All(ok => ok);
        }

        private sealed record MonitorArm(
            Atom Key,
            Atom Live,
            Expr.Binary SendEvent,
            Term Payload,
            Expr.Call Watch,
            Term Kind,
            Term Exit,
            Term Subject,
            Term Reply,
            Expr.Call Release,
            Term Options
        );

        private MonitorArm? ReadMonitorArm(Clause row, Atom stopped)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Variable pid, Pattern.Variable id,
                    Pattern.Literal { Value: Atom live }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                            Right: Expr.Tuple { Items: [var payload, Expr.Variable value] }
                        } send,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable reference, Value: Expr.Call
                            {
                                Function: AutoImportNames.Monitor, Arguments: [Expr.Literal kind, Expr.Variable target]
                            } watch
                        },
                    Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal exit, Pattern.Variable ticket,
                            Pattern.Literal subject, Pattern.Variable source, Pattern.Variable ignored]
                                }], Body: Expr.Literal failure
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal reply, Pattern.Variable echoed] }],
                                Body: Expr.Sequence
                                {
                                    Items: [Expr.Call
                                    {
                                        Function: AutoImportNames.Demonitor,
                                        Arguments: [Expr.Variable released, var options]
                                    } close, Expr.Literal success]
                                }
                            }]
                        }]
                    }
                }
                || !DistinctBindings(pid, id, reference) || !IndependentVariables(
                    [ignored],
                    pid,
                    id,
                    reference
                )
                || recipient.Name != pid.Name || value.Name != id.Name || target.Name != pid.Name
                || ticket.Name != reference.Name || source.Name != pid.Name || echoed.Name != id.Name || released.Name != reference.Name
                || !failure.Value.Equals(stopped) || !success.Value.Equals(live) || stopped.Equals(live)
                || !owner.ResolvesErlangBif(watch) || !owner.ResolvesErlangBif(close)
                || !TryFoldSourceConstant(payload, out var message) || !TryFoldSourceConstant(options, out var flags))
            {
                return null;
            }

            return new(
                key,
                live,
                send,
                message,
                watch,
                kind.Value,
                exit.Value,
                subject.Value,
                reply.Value,
                close,
                flags
            );
        }

        private bool TryEmitMonitorArms(FunctionDefinition function)
        {
            if (!owner.ReceiveOptimizationEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b, Pattern.Variable c,
                    Pattern.Literal { Value: Atom stopped }], Body: Expr.Literal result
                }, _, ..]
                || !IndependentVariables([a, b, c]) || !stopped.Equals(result.Value))
            {
                return false;
            }

            var arms = new List<MonitorArm>();
            var keys = new HashSet<Atom>();
            foreach (var row in function.Clauses.Skip(1))
            {
                if (ReadMonitorArm(row, stopped) is not { } arm || !keys.Add(arm.Key)
                    || arms.Count > 0 && !arm.Live.Equals(arms[0].Live))
                {
                    return false;
                }

                arms.Add(arm);
            }

            if (ReadFiniteAtomArguments(function, 0, requireInferredAtomType: false) is not { } cases || !keys.SetEquals(cases)
                || ReadFiniteAtomArguments(function, 3, requireInferredAtomType: false) is not { } states
                || !states.SetEquals([stopped, arms[0].Live]) || !HasProjectedInput(
                    function,
                    1,
                    null,
                    FieldFact.Process
                ))
            {
                return false;
            }

            int active = Label();
            int common = Label();
            owner.Op(ExactEqualTest, LabelTag, active);
            owner.EmitTypedRegister(3, AtomTypeBits);
            owner.LiteralOperand(stopped);
            owner.EmitLiteralReturn(stopped);
            Mark(active);
            for (int i = 0; i < arms.Count; i++)
            {
                bool last = i == arms.Count - 1;
                int alternate = last ? 0 : Label();
                if (!last)
                {
                    EmitColumnComparison(0, arms[i].Key, alternate);
                }

                EmitMonitorArm(
                    arms[i],
                    stopped,
                    common,
                    last
                );
                if (!last)
                {
                    Mark(alternate);
                }
            }

            return true;
        }

        private void EmitMonitorArm(
            MonitorArm arm,
            Atom stopped,
            int common,
            bool last
        )
        {
            int scan = Label();
            int wait = Label();
            int next = Label();
            int down = Label();
            int reply = Label();
            EmitFrameAllocation(3, 4, 3);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(arm.Payload);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(3, 0);
            var at = location;
            owner.EmitArithmeticLine(arm.SendEvent.SourceLine, ref at);
            owner.instructions.WriteByte(Send);

            // Only the longer message depends on the fresh reference. Bind
            // its marker but never skip messages queued before the monitor.
            owner.Op(ReceiveMarkerReserve, YRegisterTag, 1);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(arm.Kind, 0);
            at = EmitBranchCall(arm.Watch, at);
            SaveOutgoingX(0, 0);
            owner.Op(ReceiveMarkerBind, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(next, [(2, reply), (5, down)]);
            Mark(down);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitTuplePart(0, 3, 0);
            EmitColumnComparison(1, arm.Exit, next);
            EmitColumnComparison(3, arm.Subject, next);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTypedRegister(0, ReferenceTypeBits, registerTag: YRegisterTag);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(3, PidTypeBits, registerTag: YRegisterTag);
            if (last)
            {
                Mark(common);
                owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(stopped, 0);
                owner.EmitFrameReturn(4);
            }
            else
            {
                owner.Op(Jump, LabelTag, common);
            }

            Mark(reply);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitColumnComparison(1, arm.Reply, next);
            owner.Op(ExactEqualTest, LabelTag, next);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(arm.Options, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(arm.Release, at);
            owner.Op(ReceiveMarkerClear, YRegisterTag, 0);
            owner.EmitConstant(arm.Live, 0);
            owner.EmitFrameReturn(1);
            Mark(next);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);
        }

        private bool IsGuardedBooleanInput(FunctionDefinition function, int argument)
        {
            return ReadClosedBooleanParameter(function, argument)
                || HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (caller, invocation) =>
                    invocation.Arguments[argument] is Expr.Variable value
                    && caller.Clauses.Any(row => HasUnshadowedInvocation(row, invocation)
                        && ClauseBindsName(row.Patterns, value.Name) && ProvesUnaryGuard(row.Guard, value.Name, AutoImportNames.IsBoolean))
                );
        }

        private bool ProvesUnaryGuard(Expr? expression, string variable, string predicate) => expression switch
        {
            Expr.Call { Arguments: [Expr.Variable read] } call =>
                call.Function == predicate && read.Name == variable && owner.ResolvesErlangBif(call),
            Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction =>
                ProvesUnaryGuard(conjunction.Left, variable, predicate) || ProvesUnaryGuard(conjunction.Right, variable, predicate),
            _ => false
        };

        private bool TryEmitGuardedContinuation(FunctionDefinition function)
        {
            if (function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable flag, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call effect, Expr.Case { Value: Expr.Variable decision } outer]
                    }
                }]
                || !DistinctBindings(key, flag, state) || !MatchesVariables(effect.Arguments, key, flag)
                || !Static(effect) || decision.Name != flag.Name || !ReadBooleanBranches(outer, out var yes, out var no)
                || yes is not Expr.Variable saved || saved.Name != state.Name
                || no is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable queried, var option] } read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Variable original
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Variable ignored, Pattern.Variable updated] },
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Call { Arguments.Count: 0 } seed,
                                        Expr.Variable input, var mode, Expr.Variable current]
                                } produce
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Literal check, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable subject, var action]
                                } finish
                            },
                                Expr.Variable result]
                        }
                    }]
                } choice
                || queried.Name != key.Name || original.Name != state.Name || input.Name != key.Name
                || current.Name != state.Name || subject.Name != key.Name || result.Name != updated.Name
                || !DistinctBindings(
                    key,
                    flag,
                    state,
                    updated
                ) || !IndependentVariables(
                    [ignored],
                    key,
                    flag,
                    state,
                    updated
                )
                || !TryFoldSourceConstant(option, out var lookup) || !TryFoldSourceConstant(mode, out var tag)
                || !TryFoldSourceConstant(action, out var close)
                || !Static(read) || !Static(seed) || !Static(finish) || !HasOrdinaryClosedTryTarget(produce)
                || !HasFixedTupleCallResult(produce, 2) || !IsGuardedBooleanInput(function, 1))
            {
                return false;
            }

            int resume = Label();
            int work = Label();
            int failed = Label();
            int invalid = Label();
            EmitBranchFrame(3, 0);
            var at = EmitBranchCall(effect, location);
            EmitColumnComparison(
                1,
                Term.A(ErlangBooleanAtoms.True),
                resume,
                ExactNotEqualTest,
                YRegisterTag
            );
            owner.EmitConstant(lookup, 1);
            owner.InitStackSlot(1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(read, at);
            EmitBooleanSelector(work, resume, invalid);
            at = EmitBranchCall(seed, at);
            owner.EmitConstant(tag, 2);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(produce, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(close, 1);
            EmitBranchCall(finish, at);
            EmitColumnComparison(0, check.Value, failed);
            EmitSavedTuplePart(
                0,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(resume);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);
            Mark(failed);
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            bool Static(Expr.Call call) => !call.DynamicRemote && (call.Module is not null || TryResolveOrdinaryCallTarget(call, out _));
        }

        // Enter the framed loop only after the terminal cursor test and
        // the guard. Failure of the arithmetic in the guard must reach the
        // next clause, while the recursive increment still raises normally.
        private bool TryEmitCountedCursor(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var one, var two, Pattern.Variable size, Pattern.Literal { Value: Atom end }],
                    Body: Expr.Tuple { Items: [Expr.Variable finished, Expr.Literal stop] }
                },
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable capacity,
                        Right: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable existing, Right: Expr.Variable extra }
                    },
                    Patterns: [var left, var right, Pattern.Variable used, Pattern.Variable remaining],
                    Body: Expr.Tuple { Items: [Expr.Variable total, Expr.Variable rest] }
                },
                {
                    Guard: null, Patterns: [AliasPattern header, AliasPattern state, Pattern.Variable current, Pattern.Variable cursor],
                    Body: Expr.Case
                    {
                        Value: Expr.Call next, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal empty], Body: Expr.Tuple { Items: [Expr.Variable count, Expr.Literal nil] } },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable item, Pattern.Variable tail] }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call emit, Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable config, Expr.Variable saved, Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus,
                                        Left: Expr.Variable value, Right: Expr.Literal { Value: Integer step }
                                    } add, Expr.Variable following]
                                } repeat]
                            }
                        }]
                    } choice
                }]
                || !end.Equals(stop.Value) || !end.Equals(empty.Value) || !end.Equals(nil.Value)
                || IsWildcard(size) || size.Name != finished.Name || used.Name != existing.Name || total.Name != used.Name
                || remaining.Name != rest.Name || count.Name != current.Name || current.Name != value.Name
                || following.Name != tail.Name || repeat.Function != function.Name || !entries.TryGetValue((function.Name, 4), out int entry)
                || !MatchesVariables(next.Arguments, cursor) || next.DynamicRemote || next.Module is null && !TryResolveOrdinaryCallTarget(next, out _)
                || !TryResolveOrdinaryCallTarget(emit, out _) || !TryReadPatternAlias(header, out var first, out var primary)
                || !TryReadPatternAlias(state, out var second, out var secondary) || !MatchesVariables(emit.Arguments, first, item)
                || config.Name != first.Name || saved.Name != second.Name || !DistinctBindings(
                    first,
                    second,
                    current,
                    cursor,
                    item,
                    tail
                )
                || !Field(
                    one,
                    left,
                    primary,
                    capacity.Name,
                    0,
                    out int limit,
                    out var upper
                )
                || !Field(
                    two,
                    right,
                    secondary,
                    extra.Name,
                    1,
                    out int pending,
                    out var lower
                )
                || !DistinctBindings(
                    upper,
                    lower,
                    used,
                    remaining
                )
                || !HasProjectedInput(
                    function,
                    2,
                    null,
                    FieldFact.Integer
                )
                || !HasProjectedInput(
                    function,
                    1,
                    pending,
                    FieldFact.Integer
                ))
            {
                return false;
            }

            int guard = Label();
            int loop = Label();
            int atom = Label();
            int reject = Label();
            EmitColumnComparison(3, end, guard);
            Result(3, 2, false);
            Mark(guard);
            owner.EmitTuplePart(1, pending, 4);
            EmitCheckedArithmetic(ErlangOperators.Plus, 5, loop);
            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.EmitTypedRegister(4, IntegerTypeBits);
            owner.Operand(XRegisterTag, 4);
            owner.EmitTuplePart(0, limit, 5);
            owner.Op(IsGreaterOrEqual, LabelTag, loop);
            owner.EmitTypedRegister(4, IntegerTypeBits);
            owner.Operand(XRegisterTag, 5);
            Result(4, 2, true);
            Mark(loop);
            EmitFrameAllocation(4, 4);
            owner.InitStackSlot(0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(next, location);
            EmitProjectionTest(IsTuple, 0, atom);
            owner.Op(TestArity, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                0,
                1,
                0,
                outputTag: YRegisterTag
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(emit, at);
            owner.EmitArithmeticLine(add.SourceLine, ref at);
            EmitCheckedArithmetic(add.Operator, 0);
            owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitTailLocal(entry, 4, 4);
            Mark(atom);
            EmitColumnComparison(0, end, reject);
            Result(0, 1, false);
            EmitBooleanCaseFailure(reject, CaseSourceLocation(choice));

            return true;

            bool Field(
                Pattern initial,
                Pattern guarded,
                Pattern active,
                string variable,
                int index,
                out int position,
                out Pattern.Variable binding
            )
            {
                position = -1;
                binding = null!;
                if (initial is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] a }
                    || guarded is not Pattern.Tuple { Items: [Pattern.Literal same, ..] b }
                    || active is not Pattern.Tuple { Items: [Pattern.Literal last, ..] d }
                    || !tag.Equals(same.Value) || !tag.Equals(last.Value)
                    || a.Count != b.Count || a.Count != d.Count || !a.Skip(1).All(IsWildcard) || !d.Skip(1).All(IsWildcard))
                {
                    return false;
                }

                for (int i = 1; i < b.Count; i++)
                {
                    if (IsWildcard(b[i]))
                    {
                        continue;
                    }

                    if (position >= 0 || b[i] is not Pattern.Variable v || v.Name != variable)
                    {
                        return false;
                    }

                    position = i;
                    binding = v;
                }

                return position >= 0 && HasProvenRecordInput(
                    function,
                    index,
                    tag.Name,
                    b.Count
                );
            }

            void Result(int live, int register, bool keep)
            {
                EmitOwnedRecordHeap(3, live);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(live == 0 ? YRegisterTag : XRegisterTag, register);
                if (keep)
                {
                    owner.Operand(XRegisterTag, 3);
                }
                else
                {
                    owner.LiteralOperand(end);
                }

                if (live == 0)
                {
                    owner.EmitFrameReturn(4);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }

        // Partition the pattern matrix by arity, then by distinct literal
        // tags. The default continuation is shared only when the original
        // state is still in X1 on every failing edge.
        private sealed record EffectRow(
            Atom Tag,
            Pattern.Tuple Input,
            Pattern.Variable State,
            Expr.Call Action,
            Expr.Binary? SendEvent,
            bool ProjectResult,
            Term? Prefix,
            Term? Operation,
            Term? Reply,
            (byte Test, string Name)[] Tests
        );

        private EffectRow? ReadEffectRow(Clause row, string continuation)
        {
            if (row is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, _, _, ..] } input, Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [var first, .., Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable final]
                        } tail]
                    } sequence
                }
                || tail.Function != continuation || input.Items.Count >= FirstReservedXRegister - 1 || IsWildcard(state))
            {
                return null;
            }

            var tests = new List<(byte, string)>();
            if (row.Guard is not null && !Collect(row.Guard))
            {
                return null;
            }

            if (sequence.Items.Count == 2 && input.Items.Skip(1).All(item => item is Erlang.Pattern.Variable))
            {
                var args = input.Items.Skip(1).Cast<Pattern.Variable>().ToArray();
                if (!DistinctBindings([.. args, state]))
                {
                    return null;
                }

                if (first is Expr.Call effect && final.Name == state.Name && MatchesVariables(effect.Arguments, args)
                    && TryResolveOrdinaryCallTarget(effect, out _))
                {
                    return new(
                        tag,
                        input,
                        state,
                        effect,
                        null,
                        false,
                        null,
                        null,
                        null,
                        tests.ToArray()
                    );
                }

                if (first is Expr.Match { Pattern: Pattern.Variable updated, Value: Expr.Call producer }
                    && final.Name == updated.Name && DistinctBindings([.. args, state, updated])
                    && MatchesVariables(producer.Arguments, [.. args, state]) && TryResolveOrdinaryCallTarget(producer, out _))
                {
                    return new(
                        tag,
                        input,
                        state,
                        producer,
                        null,
                        false,
                        null,
                        null,
                        null,
                        tests.ToArray()
                    );
                }

                return null;
            }

            if (sequence.Items is not [Expr.Match { Value: Expr.Call call } match,
                Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                    Right: Expr.Tuple { Items: [var prefix, var operation, var payload, Expr.Variable token] }
                } send, _]
                || input.Items is not [_, var parameter, Pattern.Variable recipient, Pattern.Variable id]
                || recipient.Name != destination.Name || token.Name != id.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || !TryFoldSourceConstant(prefix, out var head) || !TryFoldSourceConstant(operation, out var label))
            {
                return null;
            }

            Pattern.Variable[] parameters;
            if (parameter is Pattern.Variable single)
            {
                parameters = [single];
            }
            else if (parameter is Pattern.Tuple { Items: [Pattern.Variable left, Pattern.Variable right] })
            {
                parameters = [left, right];
            }
            else
            {
                return null;
            }

            if (!MatchesVariables(call.Arguments, [.. parameters, state]))
            {
                return null;
            }

            if (match.Pattern is Pattern.Tuple { Items: [Pattern.Variable part, Pattern.Variable rest] }
                && payload is Expr.Variable value && value.Name == part.Name && final.Name == rest.Name
                && DistinctBindings([.. parameters, recipient, id, state, part, rest]) && HasFixedTupleCallResult(call, 2))
            {
                return new(
                    tag,
                    input,
                    state,
                    call,
                    send,
                    true,
                    head,
                    label,
                    null,
                    tests.ToArray()
                );
            }

            if (match.Pattern is Pattern.Variable result && final.Name == result.Name
                && DistinctBindings([.. parameters, recipient, id, state, result]) && TryFoldSourceConstant(payload, out var reply))
            {
                return new(
                    tag,
                    input,
                    state,
                    call,
                    send,
                    false,
                    head,
                    label,
                    reply,
                    tests.ToArray()
                );
            }

            return null;

            bool Collect(Expr test)
            {
                if (test is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    return Collect(both.Left) && Collect(both.Right);
                }

                if (test is not Expr.Call { Arguments: [Expr.Variable read] } guard || !owner.ResolvesErlangBif(guard)
                    || TypeGuardOpcode(guard) is not (IsAtom or IsBoolean or IsPid or IsInteger or IsList)
                    || !ClauseBindsName([input], read.Name))
                {
                    return false;
                }

                tests.Add((TypeGuardOpcode(guard), read.Name));

                return true;
            }
        }

        private bool TryEmitEffectMatrix(FunctionDefinition function)
        {
            if (function.IsInlineFailure || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [Pattern.Variable ignored, Pattern.Variable input],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable saved] } finish
                }]
                || !IndependentVariables([ignored], input) || input.Name != saved.Name
                || !entries.TryGetValue((finish.Function, 1), out int entry))
            {
                return false;
            }

            var rows = new List<EffectRow>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadEffectRow(row, finish.Function) is not { } plan)
                {
                    return false;
                }

                rows.Add(plan);
            }

            var groups = rows.GroupBy(row => row.Input.Items.Count).OrderBy(group => group.Key).ToArray();
            if (groups.Length < 2 || !rows.Any(row => row.SendEvent is not null))
            {
                return false;
            }

            foreach (var group in groups)
            {
                if (group.Count() == 1)
                {
                    var single = group.First();
                    if (single.SendEvent is not null || single.Action.Arguments.Count != group.Key
                        || single.Tests.Length >= group.Key - 1
                        || !single.Tests.Select(test => test.Name).SequenceEqual(single.Input.Items.Skip(1)
                            .Take(single.Tests.Length).Cast<Pattern.Variable>().Select(v => v.Name)))
                    {
                        return false;
                    }
                }
                else if (group.Select(row => row.Tag).Distinct().Count() != group.Count())
                {
                    return false;
                }
            }

            int target = owner.LocalCallTarget(finish.Function, 1, entry);
            int failure = Label();
            var branches = groups.Select(group => (Group: group, Start: Label())).ToArray();
            owner.EmitTupleArityDispatch(failure, branches.Select(b => (b.Group.Key, b.Start)).ToArray());
            foreach (var branch in branches.Reverse())
            {
                Mark(branch.Start);
                var group = branch.Group;
                if (group.Count() == 1)
                {
                    EmitEffectPrefix(group.First(), target, failure);
                    continue;
                }

                int width = group.Key;
                for (int column = 0; column < width; column++)
                {
                    owner.EmitTuplePart(0, column, column == width - 1 ? 0 : column + 2);
                }

                var arms = group.OrderBy(row => row.Tag, Comparer<Atom>.Create((x, y) => TermOrder.Compare(x, y, exact: true)))
                    .Select(row => (Row: row, Start: Label())).ToArray();
                EmitAtomMatrixSelection(2, failure, arms.Select(arm => (arm.Row.Tag, arm.Start)));
                foreach (var arm in arms.Reverse())
                {
                    Mark(arm.Start);
                    EmitSelectedEffect(arm.Row, target, failure);
                }
            }

            Mark(failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitTailLocal(target, 1, null);

            return true;
        }

        // Keep the source tuple live up to the last projection. A singleton
        // tag can relinquish its temporary before any stack is reserved.
        private void EmitEffectPrefix(EffectRow row, int target, int failure)
        {
            int width = row.Input.Items.Count;
            owner.EmitTuplePart(0, 0, 2);
            EmitColumnComparison(2, row.Tag, failure);
            int proved = row.Tests.Length;
            for (int i = 0; i < proved; i++)
            {
                owner.EmitTuplePart(0, i + 1, i + 2);
                EmitProjectionTest(row.Tests[i].Test, i + 2, failure);
            }

            EmitFrameAllocation(proved + 2, 0);
            for (int i = proved + 1; i < width; i++)
            {
                owner.EmitTuplePart(0, i, i == width - 1 ? 0 : i + 1);
            }

            var moves = Enumerable.Range(0, width - 2).Select(i => (i, i + 2)).ToList();
            moves.Add((width - 2, 0));
            moves.Add((width - 1, 1));
            owner.EmitOrderedTailMoves(moves, []);
            EmitBranchCall(row.Action, location);
            EmitTailLocal(target, 1, 0);
        }

        private void EmitSelectedEffect(EffectRow row, int target, int failure)
        {
            int width = row.Input.Items.Count;
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < width; i++)
            {
                if (row.Input.Items[i] is Pattern.Variable v)
                {
                    fields.Add(v.Name, i == width - 1 ? 0 : i + 2);
                }
            }

            var pair = row.Input.Items[1] as Pattern.Tuple;
            if (pair is not null)
            {
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    2,
                    failure
                );
                fields.Add(((Pattern.Variable)pair.Items[0]).Name, 2);
                fields.Add(((Pattern.Variable)pair.Items[1]).Name, 3);
            }

            int projected = 0;
            foreach (var test in row.Tests)
            {
                int reg = fields[test.Name];
                if (pair is not null && reg is 2 or 3)
                {
                    ProjectThrough(reg - 1);
                }

                EmitProjectionTest(test.Test, reg, failure);
            }

            if (pair is not null)
            {
                ProjectThrough(2);
            }

            if (row.SendEvent is null)
            {
                bool keep = row.Action.Arguments.Count < width;
                EmitFrameAllocation(width + 1, keep ? 1 : 0);
                if (keep)
                {
                    SaveOutgoingX(1, 0);
                }

                fields.Add(row.State.Name, 1);
                var moves = row.Action.Arguments.Cast<Expr.Variable>()
                    .Select((arg, i) => (Destination: i, Source: fields[arg.Name]))
                    .Where(move => move.Destination != move.Source).ToList();
                owner.EmitOrderedTailMoves(moves, []);
                EmitBranchCall(row.Action, location);
                if (keep)
                {
                    ReloadOutgoingY(0, 0);
                }

                EmitTailLocal(target, 1, keep ? 1 : 0);

                return;
            }

            EmitFrameAllocation(width + 1, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(0, 1);
            if (pair is null)
            {
                owner.MoveToX0(XRegisterTag, 3);
            }
            else
            {
                owner.EmitOrderedTailMoves([(0, 2), (1, 3), (2, 1)], []);
            }

            var at = EmitBranchCall(row.Action, location);
            EmitOwnedRecordHeap(5, 1);
            if (row.ProjectResult)
            {
                owner.EmitTuplePart(0, 0, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(row.Prefix!);
            owner.LiteralOperand(row.Operation!);
            if (row.ProjectResult)
            {
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                owner.LiteralOperand(row.Reply!);
            }

            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitMessageSource(row.SendEvent, at);
            if (row.ProjectResult)
            {
                EmitSavedTuplePart(
                    0,
                    1,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                ReloadOutgoingY(0, 0);
            }

            EmitTailLocal(target, 1, 1);

            void ProjectThrough(int end)
            {
                while (projected < end)
                {
                    owner.EmitTuplePart(3, projected, projected + 2);
                    projected++;
                }
            }
        }

        private sealed record CursorEntry(
            Pattern.Variable Config,
            Pattern.Variable Pair,
            Pattern.Variable State,
            Pattern.Variable Queue,
            Pattern.Variable Count,
            Pattern.Variable Iterator,
            Pattern.Variable Ticket,
            int FlagField,
            int ReferenceField,
            Term Terminal,
            int[] EmptyFields,
            int ResultField,
            Term Completed,
            int Finish,
            int Loop,
            Expr.Receive Receive
        );

        // Infer the entry facts from the callers, including the paths that
        // carry the same cursor across a message. A type annotation must
        // describe every incoming edge before a pattern test can disappear.
        private CursorEntry? ReadCursorEntry(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern positive, var terminal, Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom stateTag }, ..]
                    } state, Pattern.Variable q1],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, _, Expr.Variable answer] } done
                },
                {
                    Guard: null, Patterns: [AliasPattern negative, var same, Pattern.Variable unused, Pattern.Variable q2],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, _, Expr.Literal completed] } pass
                },
                {
                    Guard: null, Patterns: [AliasPattern header, AliasPattern cursor, Pattern.Variable current, Pattern.Variable queue],
                    Body: Expr.Receive { Timeout: null, After: null } receive
                }]
                || !TryReadPatternAlias(header, out var config, out var active)
                || active is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } record
                || !TryReadPatternAlias(cursor, out var pair, out var fields)
                || fields is not Pattern.Tuple { Items: [Pattern.Variable count, Pattern.Variable iterator] }
                || !TryReadPatternAlias(positive, out var yes, out var p) || !TryReadPatternAlias(negative, out var no, out var n)
                || p is not Pattern.Tuple a || n is not Pattern.Tuple b
                || a.Items.Count != record.Items.Count || b.Items.Count != record.Items.Count
                || !Equals(ReadClosedTuplePatternLiteral(a.Items[0]), tag) || !Equals(ReadClosedTuplePatternLiteral(b.Items[0]), tag)
                || ReadClosedTuplePatternLiteral(terminal) is not { } stop || !stop.Equals(ReadClosedTuplePatternLiteral(same))
                || !IndependentVariables([unused], no, q2) || !DistinctBindings(no, q2)
                || !MatchesVariables(done.Arguments.Take(2).ToArray(), yes, q1)
                || !MatchesVariables(pass.Arguments.Take(2).ToArray(), no, q2)
                || pass.Function != done.Function || !entries.TryGetValue((pass.Function, 3), out int finish)
                || !entries.TryGetValue((function.Name, 4), out int loop))
            {
                return null;
            }

            int flag = -1;
            int key = -1;
            for (int i = 1; i < record.Items.Count; i++)
            {
                if (!IsWildcard(a.Items[i]) || !IsWildcard(b.Items[i]))
                {
                    if (flag >= 0 || a.Items[i] is not Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                        || b.Items[i] is not Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } })
                    {
                        return null;
                    }

                    flag = i;
                }

                if (!IsWildcard(record.Items[i]))
                {
                    if (key >= 0)
                    {
                        return null;
                    }

                    key = i;
                }
            }

            int result = -1;
            var empty = new List<int>();
            for (int i = 1; i < state.Items.Count; i++)
            {
                if (IsEmptyListPattern(state.Items[i]))
                {
                    empty.Add(i);
                }
                else if (!IsWildcard(state.Items[i]))
                {
                    if (result >= 0 || state.Items[i] is not Pattern.Variable value || answer.Name != value.Name || !DistinctBindings(yes, q1, value))
                    {
                        return null;
                    }

                    result = i;
                }
            }

            if (key < 0 || flag < 0 || result < 0 || record.Items[key] is not Pattern.Variable ticket
                || !DistinctBindings(
                    config,
                    pair,
                    current,
                    queue,
                    count,
                    iterator,
                    ticket
                )
                || !HasProvenRecordInput(
                    function,
                    0,
                    tag.Name,
                    record.Items.Count
                )
                || !HasProvenRecordInput(
                    function,
                    2,
                    stateTag.Name,
                    state.Items.Count
                )
                || !HasProjectedInput(
                    function,
                    0,
                    flag,
                    FieldFact.Boolean
                )
                || !HasProjectedInput(
                    function,
                    0,
                    key,
                    FieldFact.Reference
                )
                || !HasProjectedInput(
                    function,
                    1,
                    0,
                    FieldFact.Integer
                )
                || !empty.All(i => HasProjectedInput(
                    function,
                    2,
                    i,
                    FieldFact.ProperList
                ))
                || !HasOnlyLocalCalls(
                    function,
                    4,
                    (caller, invocation) => invocation.Arguments[1] switch
                {
                    Expr.Call maker => HasFixedTupleCallResult(maker, 2),
                    Expr.Variable variable => caller == function && variable.Name == pair.Name
                        && HasUnshadowedInvocation(function.Clauses[2], invocation),
                    _ => false
                }
                ))
            {
                return null;
            }

            return new(
                config,
                pair,
                current,
                queue,
                count,
                iterator,
                ticket,
                flag,
                key,
                stop,
                empty.ToArray(),
                result,
                completed.Value,
                owner.LocalCallTarget(pass.Function, 3, finish),
                loop,
                receive
            );
        }

        private sealed record MailboxAdvance(
            Expr.Call? Change,
            Expr.Call Step,
            Expr.Binary? Adjustment,
            Term? Amount
        );

        private MailboxAdvance? ReadMailboxAdvance(
            FunctionDefinition function,
            CursorEntry entry,
            Expr expression,
            Pattern.Variable? payload,
            bool adjust
        )
        {
            Expr.Call? effect = null;
            var state = entry.State;
            if (payload is not null)
            {
                if (expression is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable changed, Value: Expr.Call update }, var tail]
                    }
                    || !MatchesVariables(update.Arguments, payload, state) || !TryResolveOrdinaryCallTarget(update, out _)
                    || !DistinctBindings(
                        entry.Config,
                        entry.State,
                        entry.Pair,
                        entry.Queue,
                        entry.Iterator,
                        entry.Count,
                        entry.Ticket,
                        payload,
                        changed
                    ))
                {
                    return null;
                }

                state = changed;
                effect = update;
                expression = tail;
            }

            if (expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable header, Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, var value, Expr.Variable cursor] } step,
                    Expr.Variable retained, Expr.Variable queue]
                } next
                || next.Function != function.Name || header.Name != entry.Config.Name || first.Name != header.Name
                || second.Name != state.Name || retained.Name != state.Name || queue.Name != entry.Queue.Name
                || cursor.Name != entry.Iterator.Name || !TryResolveOrdinaryCallTarget(step, out _))
            {
                return null;
            }

            if (!adjust)
            {
                return value is Expr.Variable original && original.Name == entry.Count.Name
                    ? new(
                        effect,
                        step,
                        null,
                        null
                    ) : null;
            }

            return value is Expr.Binary
            {
                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer amount }
            } adjustment
                && previous.Name == entry.Count.Name ? new(
                    effect,
                    step,
                    adjustment,
                    amount
                ) : null;
        }

        private bool TryEmitCursorMailbox(FunctionDefinition function)
        {
            if (ReadCursorEntry(function) is not { } entry || entry.Receive.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                    Pattern.Tuple { Items: [Pattern.Variable ticket, Pattern.Variable ignored] },
                    Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }]
                    }], Body: var skip
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal same,
                    Pattern.Tuple { Items: [Pattern.Variable token, Pattern.Variable item] },
                    Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }]
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.RecordAccess { Value: Expr.Variable config } read, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable first, Expr.Variable queue, Expr.Literal rejected] } abort
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var process }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal exit, Pattern.Variable eventId, Pattern.Literal kind,
                    Pattern.Variable x, Pattern.Variable y]
                    }], Body: var update
                },
                {
                    Guard: Expr.GuardAlternatives alternatives, Patterns: [Pattern.Variable message],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Variable header, Expr.Variable pair,
                        Expr.Variable state, Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable list }]
                    } push
                },
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom action }, ..] } fields],
                    Body: Expr.Sequence { Items: [Expr.Call command, Expr.Call following] }
                },
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Call again }]
                || !tag.Equals(same.Value) || ticket.Name != entry.Ticket.Name || token.Name != entry.Ticket.Name
                || config.Name != entry.Config.Name || first.Name != config.Name || queue.Name != entry.Queue.Name
                || read.Index != entry.FlagField || function.Clauses[2].Patterns[0] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out _, out var pattern) || pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom name }, ..] } tuple
                || read.Name != name.Name || read.Arity != tuple.Items.Count
                || !entries.TryGetValue((abort.Function, 3), out int finish) || owner.LocalCallTarget(abort.Function, 3, finish) != entry.Finish
                || !Fresh(ignored) || !Fresh(eventId, x, y) || !Fresh(message) || !Fresh(fallback)
                || push.Function != function.Name || header.Name != entry.Config.Name || pair.Name != entry.Pair.Name
                || state.Name != entry.State.Name || head.Name != message.Name || list.Name != entry.Queue.Name
                || fields.Items.Count < 3 || fields.Items.Count >= FirstReservedXRegister
                || !Fresh(fields.Items.Skip(1).ToArray()) || !MatchesVariables(command.Arguments, fields.Items.Skip(1).Cast<Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(command, out _) || !Forward(following) || !Forward(again)
                || ReadMailboxAdvance(
                    function,
                    entry,
                    skip,
                    null,
                    true
                ) is not { } advance
                || ReadMailboxAdvance(
                    function,
                    entry,
                    process,
                    item,
                    true
                ) is not { } accept
                || ReadMailboxAdvance(
                    function,
                    entry,
                    update,
                    eventId,
                    false
                ) is not { } change)
            {
                return false;
            }

            var tags = new HashSet<Atom>();
            foreach (var guard in alternatives.Items)
            {
                if (guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.Element, Arguments: [
                            Expr.Literal { Value: Integer position }, Expr.Variable source]
                        } element, Right: Expr.Literal { Value: Atom key }
                    }
                    || position.Value != 1 || source.Name != message.Name || !owner.ResolvesErlangBif(element))
                {
                    return false;
                }

                tags.Add(key);
            }

            if (tags.Count < 2)
            {
                return false;
            }

            int scan = Label();
            int wait = Label();
            int secondary = Label();
            int eventArm = Label();
            int replyArm = Label();
            int yes = Label();
            int no = Label();
            int reject = Label();
            EmitCursorEntry(entry);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(secondary, [(3, replyArm), (5, eventArm)]);
            Mark(eventArm);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 2, 2);
            EmitColumnComparison(1, exit.Value, secondary);
            EmitColumnComparison(2, kind.Value, secondary);
            owner.instructions.WriteByte(RemoveMessage);
            EmitMailboxAdvance(entry, change);
            Mark(replyArm);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTuplePart(0, 2, 3);
            EmitColumnComparison(1, tag, secondary);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                2,
                secondary
            );
            owner.EmitTuplePart(2, 0, 1);
            owner.EmitAtomSelection(
                3,
                secondary,
                ErlangBooleanAtoms.False,
                no,
                ErlangBooleanAtoms.True,
                yes
            );
            Mark(yes);
            Correlate();
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(RemoveMessage);
            EmitSavedTuplePart(
                6,
                entry.FlagField,
                XRegisterTag,
                1
            );
            EmitColumnComparison(1, Term.A(ErlangBooleanAtoms.True), reject);
            EmitMailboxAdvance(entry, accept);
            Mark(reject);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(rejected.Value, 2);
            ReloadOutgoingY(6, 0);
            EmitTailLocal(entry.Finish, 3, 7);
            Mark(no);
            Correlate();
            owner.instructions.WriteByte(RemoveMessage);
            EmitMailboxAdvance(entry, advance);
            Mark(secondary);
            EmitQueuedMessages(
                entry,
                tags,
                action,
                command
            );
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool Forward(Expr.Call call) => call.Module is null && !call.DynamicRemote && call.Function == function.Name
                && MatchesVariables(
                    call.Arguments,
                    entry.Config,
                    entry.Pair,
                    entry.State,
                    entry.Queue
                );

            bool Fresh(params Pattern[] variables) => IndependentVariables(
                variables,
                entry.Config,
                entry.Pair,
                entry.State,
                entry.Queue,
                entry.Count,
                entry.Iterator,
                entry.Ticket
            );

            void Correlate()
            {
                owner.Op(ExactEqualTest, LabelTag, secondary);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTypedRegister(2, ReferenceTypeBits, registerTag: YRegisterTag);
            }
        }

        private void EmitCursorEntry(CursorEntry entry)
        {
            int alternative = Label();
            int pending = Label();
            owner.EmitTuplePart(0, entry.FlagField, 4);
            EmitColumnComparison(4, Term.A(ErlangBooleanAtoms.True), alternative);
            CheckTerminal();
            foreach (int field in entry.EmptyFields)
            {
                owner.EmitTuplePart(2, field, 4);
                owner.Op(IsNil, LabelTag, pending);
                owner.EmitTypedRegister(4, ProperListTypeBits);
            }

            owner.EmitTuplePart(2, entry.ResultField, 2);
            Finish();
            Mark(alternative);
            CheckTerminal();
            owner.EmitConstant(entry.Completed, 2);
            Finish();
            Mark(pending);

            // The four original arguments survive the receive. Fill the
            // remaining stack slots from tuple fields before entering it.
            EmitFrameAllocation(4, 7);
            for (int i = 3; i >= 0; i--)
            {
                SaveOutgoingX(i, 6 - i);
            }

            owner.EmitTuplePart(
                0,
                entry.ReferenceField,
                2,
                outputTag: YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                0,
                1,
                outputTag: YRegisterTag
            );
            owner.EmitTuplePart(
                1,
                1,
                0,
                outputTag: YRegisterTag
            );

            void CheckTerminal()
            {
                owner.Op(ExactEqualTest, LabelTag, pending);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.LiteralOperand(entry.Terminal);
            }

            void Finish()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                EmitTailLocal(entry.Finish, 3, null);
            }
        }

        private void EmitMailboxAdvance(CursorEntry entry, MailboxAdvance advance)
        {
            var at = location;
            bool replace = advance.Change is not null;
            if (advance.Change is { } update)
            {
                owner.EmitTuplePart(0, 1, 0);
                ReloadOutgoingY(4, 1);
                owner.EmitSlotKills([2, 4, 5]);
                at = EmitBranchCall(update, at);
            }

            if (advance.Adjustment is { } arithmetic)
            {
                owner.EmitArithmeticLine(arithmetic.SourceLine, ref at);
                EmitCheckedArithmetic(arithmetic.Operator, replace ? 1 : 0);
                owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
                owner.LiteralOperand(advance.Amount!);
                owner.Operand(XRegisterTag, 2);
            }
            else
            {
                ReloadOutgoingY(1, 2);
            }

            // Both paths leave three live values, but the updated state
            // takes the old cursor slot before the low slots are trimmed.
            if (replace)
            {
                ReloadOutgoingY(6, 1);
                SaveOutgoingX(0, 5);
                ReloadOutgoingY(0, 3);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
            else
            {
                ReloadOutgoingY(0, 3);
                ReloadOutgoingY(4, 1);
            }

            int state = replace ? 1 : 0;
            int queue = 1 - state;
            owner.MoveRegister(
                YRegisterTag,
                3,
                YRegisterTag,
                4 + queue
            );
            EmitRangeTrim(4, 3);
            if (!replace)
            {
                ReloadOutgoingY(2, 0);
            }

            EmitBranchCall(advance.Step, at);
            ReloadOutgoingY(state, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(queue, 3);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(entry.Loop, 4, 3);
        }

        private void EmitQueuedMessages(
            CursorEntry entry,
            HashSet<Atom> tags,
            Atom action,
            Expr.Call command
        )
        {
            int dispatch = Label();
            int enqueue = Label();
            int fallback = Label();
            EmitElementInstruction(dispatch);
            owner.LiteralOperand(Term.I(1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitAtomMatrixSelection(
                1,
                dispatch,
                tags.OrderBy(a => a, Comparer<Atom>.Create((x, y) => TermOrder.Compare(x, y, exact: true)))
                .Select(key => (key, enqueue))
            );
            Mark(enqueue);
            EmitOwnedRecordHeap(2, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.instructions.WriteByte(PutList);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 3);
            Resume(7, 2);

            Mark(dispatch);
            int arity = command.Arguments.Count;
            EmitDetailRecordTest(
                0,
                arity + 1,
                action,
                fallback
            );
            owner.instructions.WriteByte(RemoveMessage);
            for (int i = 1; i <= arity; i++)
            {
                owner.EmitTuplePart(0, i, i == arity ? 0 : i);
            }

            owner.EmitOrderedTailMoves(Enumerable.Range(0, arity).Select(i => (i, (i + 1) % arity)).ToList(), []);
            EmitRangeTrim(3, 4);
            EmitBranchCall(command, location);
            Resume(4, 3);
            Mark(fallback);
            owner.instructions.WriteByte(RemoveMessage);
            Resume(7, 3);

            void Resume(int frame, int highest)
            {
                for (int i = highest; i >= 0; i--)
                {
                    ReloadOutgoingY(frame - 1 - i, i);
                }

                EmitTailLocal(entry.Loop, 4, frame);
            }
        }


        private bool TryEmitRecordCounterMailbox(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [
                {
                    Body: Expr.Receive
                    {
                        Clauses: [_,
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom tag },
                        Pattern.Variable parent, Pattern.Variable why]
                            }], Body: Expr.Call stop
                        },
                        {
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom same },
                        Pattern.Variable child, Pattern.Variable reason]
                            }],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable carrier } watch, Right: Expr.Variable compared
                            },
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable error, Expr.RecordUpdate
                                {
                                    Value: Expr.Variable copy,
                                    Fields: [{ Index: var index, Value: Expr.Literal reset }]
                                } clear]
                            } close
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom trigger },
                        var unused, Pattern.Literal { Value: Atom timeout }]
                            }],
                            Body: Expr.Call { Arguments: [Expr.Literal normal, Expr.Variable passed] } timed
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom eventTag },
                        Pattern.Variable removed, var ignored]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable list, Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable item,
                            Expr.RecordAccess { Value: Expr.Variable prior } items]
                                    } delete
                                },
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable count, Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Minus,
                                        Left: Expr.RecordAccess { Value: Expr.Variable old } number, Right: Expr.Literal { Value: Integer step }
                                    } decrease
                                },
                        Expr.Call
                                {
                                    Arguments: [Expr.Variable retained, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable original,
                                        Fields: [{ Index: var first, Value: Expr.Variable updated }, { Index: var second, Value: Expr.Variable computed }]
                                    } change]
                                } resume]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom query }, Pattern.Variable from] }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Send,
                                    Left: Expr.Variable target, Right: var answer
                                } send, Expr.Call repeat]
                            }
                        }, _]
                    }
                }]
                || ReadForwardedMailbox(function, 1) is not { } loop || !tag.Equals(same) || !tag.Equals(trigger) || !tag.Equals(eventTag)
                || !IsEffectWildcard(unused) || !DistinctBindings([.. loop.Arguments, why]) || !DistinctBindings([.. loop.Arguments, child, reason])
                || !DistinctBindings([.. loop.Arguments, removed, list, count]) || !DistinctBindings([.. loop.Arguments, from])
                || !(IsEffectWildcard(ignored) || ignored is Pattern.Variable spare && DistinctBindings([.. loop.Arguments, removed, spare, list, count]))
                || parent.Name != loop.Arguments[0].Name || retained.Name != parent.Name || !MatchesVariables(stop.Arguments, why, loop.Arguments[1])
                || !HasOrdinaryClosedTryTarget(stop) || !HasOrdinaryClosedTryTarget(timed) || !HasOrdinaryClosedTryTarget(close)
                || !HasOrdinaryClosedTryTarget(resume) || resume.Function != function.Name || !HasOrdinaryClosedTryTarget(repeat)
                || repeat.Function != function.Name || !MatchesVariables(repeat.Arguments, loop.Arguments)
                || child.Name != compared.Name || reason.Name != error.Name || removed.Name != item.Name || !TryResolveOrdinaryCallTarget(delete, out _)
                || target.Name != from.Name || !TryFoldSourceConstant(answer, out var payload) || step.Value.Sign == 0
                || new[] { carrier, copy, passed, prior, old, original }.Any(value => value.Name != loop.Arguments[1].Name)
                || list.Name != updated.Name || computed.Name != count.Name || first >= second
                || watch.Index != index || items.Index != first || number.Index != second
                || clear.Name != watch.Name || clear.Arity != watch.Arity || change.Name != watch.Name || change.Arity != watch.Arity
                || items.Name != watch.Name || items.Arity != watch.Arity || number.Name != watch.Name || number.Arity != watch.Arity
                || !ProveRecordShape(
                    function,
                    1,
                    watch.Name,
                    watch.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif,
                    integerField: second
                ))
            {
                return false;
            }

            EmitMailboxLoop(loop, Dispatch);

            return true;

            void Dispatch(int fallback, int entry)
            {
                int exit = Label();
                int check = Label();
                int expiration = Label();
                int update = Label();
                int reply = Label();
                owner.EmitTupleArityDispatch(fallback, [(2, reply), (3, exit)]);
                Mark(exit);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 3);
                owner.EmitAtomTest(1, tag.Name, fallback);
                owner.Op(ExactEqualTest, LabelTag, check);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                CopyColumnX(3, 0);
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(0, 1);
                Finish(stop);

                Mark(check);
                EmitSavedRecordField(0, index, 0);
                owner.Op(ExactEqualTest, LabelTag, expiration);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                EmitOwnedRecordHeap(watch.Arity + 1, 4);
                CopyColumnX(3, 0);
                owner.instructions.WriteByte(RemoveMessage);
                EmitStackUpdateHeader(
                    watch.Arity,
                    0,
                    1,
                    true,
                    1
                );
                owner.Operand(BeamWire.UnsignedTag, index + 1);
                owner.LiteralOperand(reset.Value);
                Finish(close);

                Mark(expiration);
                owner.EmitAtomTest(3, timeout.Name, update);
                owner.instructions.WriteByte(RemoveMessage);
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(normal.Value, 0);
                Finish(timed);

                Mark(update);
                CopyColumnX(2, 0);
                owner.instructions.WriteByte(RemoveMessage);
                EmitSavedRecordField(0, first, 1);
                var at = EmitBranchCall(delete, location);
                EmitSavedRecordField(0, second, 1);
                owner.EmitArithmeticLine(decrease.SourceLine, ref at);
                EmitCheckedArithmetic(decrease.Operator, 2);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.LiteralOperand(step);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(watch.Arity + 1, 2);
                EmitStackRecordUpdateTo(
                    watch.Arity,
                    0,
                    1,
                    false,
                    (first, XRegisterTag, 0, 0),
                    (second, XRegisterTag, 1, IntegerTypeBits)
                );
                ReloadOutgoingY(1, 0);
                EmitTailLocal(entry, 2, 2);

                Mark(reply);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, query.Name, fallback);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitConstant(payload, 1);
                owner.EmitArithmeticLine(send.SourceLine, ref at);
                owner.instructions.WriteByte(Send);
                EmitMailboxRepeat(entry, 2);
            }

            void Finish(Expr.Call call) => EmitTailLocal(owner.LocalCallTarget(call.Function, 2, entries[(call.Function, 2)]), 2, 2);
        }

        private bool TryEmitProjectedRecordBranches(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (!function.IsInlineFailure && TryEmitRecordCounterMailbox(function))
            {
                return true;
            }

            if (!function.IsInlineFailure && function.Arity is 1 or 2 && TryEmitCountedQueue(function))
            {
                return true;
            }

            return function.Arity switch
            {
                4 => !function.IsInlineFailure && (TryEmitCountedInitialization(function) || TryEmitCountedCursor(function) || TryEmitMonitorArms(function) || TryEmitCursorMailbox(function)),
                1 => TryEmitProjectedMembershipChain(function) || TryEmitEmptyRecordForward(function),
                2 => TryEmitEffectMatrix(function) || TryEmitReferenceRemoval(function) || TryEmitProtectedListChange(function) || TryEmitProjectedRecordPipeline(function) || TryEmitRecordConsUpdates(function),
                3 => TryEmitGuardedContinuation(function) || TryEmitSavedListPrefixes(function) || TryEmitMappedListEffects(function) || TryEmitRecordScans(function),
                _ => false
            };
        }

        private EntryCall? ReadProjectedMembership(
            FunctionDefinition function,
            int index,
            Pattern.Variable input,
            Expr value
        )
        {
            if (value is not Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                    Arguments: [Expr.Literal, Expr.RecordAccess { Value: Expr.Variable source } field]
                } call || input.Name != source.Name || IsWildcard(input)
                || !HasProvenRecordInput(
                    function,
                    index,
                    field.Name,
                    field.Arity
                ))
            {
                return null;
            }

            return new EntryCall(
                call,
                call.Module,
                [],
                []
            );
        }

        private void EmitProjectedMembership(EntryCall check, int source, bool saved)
        {
            int field = ((Expr.RecordAccess)check.Call.Arguments[1]).Index;
            if (saved)
            {
                EmitSavedRecordField(source, field, 1);
            }
            else
            {
                owner.EmitTuplePart(source, field, 1);
            }
            owner.EmitConstant(((Expr.Literal)check.Call.Arguments[0]).Value, 0);
        }

        private bool TryEmitProjectedMembershipChain(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                }] || ReadProjectedMembership(
                    function,
                    0,
                    input,
                    choice.Left
                ) is not { } first
                || ReadProjectedMembership(
                    function,
                    0,
                    input,
                    choice.Right
                ) is not { } second)
            {
                return false;
            }

            int next = Label();
            EmitFrameAllocation(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitProjectedMembership(first, 0, false);
            EmitEntryCall(first);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, next);
            owner.EmitFrameReturn(1);
            Mark(next);
            EmitProjectedMembership(second, 0, true);
            EmitPreparedFrameTail(second, CallLocation(first.Call, location), 1);

            return true;
        }

        private bool TryEmitSavedListPrefixes(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right, Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call
                            {
                                Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable input } append,
                            Expr.List { Items: [Expr.Literal head], Tail: Expr.Variable tail }
                        ]
                            } action
                        },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal other }
                ]
                    }
                }] || !DistinctBindings(left, right, state) || input.Name != left.Name || tail.Name != right.Name
                || !TryResolveOrdinaryCallTarget(action, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var literal) || literal is not Cons)
            {
                return false;
            }

            var check = ReadProjectedMembership(
                function,
                2,
                state,
                predicate
            );
            bool projected = check is not null;
            if (check is null)
            {
                if (predicate is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg] }
                    || arg.Name != state.Name || !localFunctions.TryGetValue((predicate.Function, 1), out var helper)
                    || owner.IsDeclaredNative((predicate.Function, 1)) || helper.Clauses is not [
                        {
                            Guard: null, Patterns: [Pattern.Variable variable],
                            Body: Expr.Binary { Operator: ErlangOperators.OrElse } choice
                        }] || ReadProjectedMembership(
                            helper,
                            0,
                            variable,
                            choice.Left
                        ) is null
                    || ReadProjectedMembership(
                        helper,
                        0,
                        variable,
                        choice.Right
                    ) is null)
                {
                    return false;
                }
                check = new EntryCall(
                    predicate,
                    null,
                    [],
                    []
                );
            }

            int reject = Label();
            EmitFrameAllocation(3, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            if (projected)
            {
                EmitProjectedMembership(check, 2, false);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 2);
            }
            EmitEntryCall(check);
            var previous = CallLocation(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
            if (AppendPrefix(new Expr.Literal(literal)) is { } items)
            {
                EmitOwnedRecordHeap((items.Count + 1) * ConsHeapWords, 0);
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(((Expr.Literal)items[i]).Value);
                    owner.Operand(i == items.Count - 1 ? YRegisterTag : XRegisterTag, i == items.Count - 1 ? 1 : 0);
                    owner.Operand(XRegisterTag, 0);
                }
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                EmitFrameInitialization(1, 2);
                owner.EmitConstant(literal, 0);
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords, 1);
            }
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(head.Value);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedFrameTail(new EntryCall(
                action,
                module,
                [],
                []
            ), previous, 2);
            Mark(reject);
            owner.EmitConstant(other.Value, 0);
            owner.EmitFrameReturn(2);

            return true;
        }


        private bool TryEmitMappedListEffects(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, var ignore, var unused]
                } empty || !IsEmptyListPattern(nil) || !IsWildcard(ignore) || !IsWildcard(unused) || !IsNilExpression(empty.Body))
            {
                return false;
            }

            var labels = new RewriteLabels(owner.nextLabel) { Failure = owner.nextLabel - 2 };
            var rows = new List<(Atom Tag, Action Body)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List
                        {
                            Items: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Variable a, Pattern.Variable b
                    ]
                            }], Tail: Pattern.Variable tail
                        }, Pattern.Variable carried, Pattern.Variable state
                ], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Call { Arguments: [var message, Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }, Expr.Variable context] } effect,
                    Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal result, Expr.Variable kept, Expr.Variable key, Expr.Variable value
                    ]
                        }], Tail: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable rest, Expr.Variable forwarded, Expr.Variable same
                    ]
                        } next
                    }
                ]
                }
                    } || !DistinctBindings(
                        a,
                        b,
                        tail,
                        carried,
                        state
                    ) || first.Name != a.Name || second.Name != b.Name
                    || context.Name != state.Name || kept.Name != carried.Name || key.Name != a.Name || value.Name != b.Name
                    || rest.Name != tail.Name || forwarded.Name != carried.Name || same.Name != state.Name || next.Function != function.Name
                    || !TryResolveOrdinaryCallTarget(effect, out var module) || !AttributeLiteral.TryNormalizeConstant(message, out var literal))
                {
                    return false;
                }

                rows.Add((tag, () =>
                {
                    EmitFrameAllocation(7, 5, 2 * ConsHeapWords);
                    int slot = 0;
                    foreach (int register in new[] { 6, 3, 4, 2, 1 })
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            register,
                            YRegisterTag,
                            slot++
                        );
                    }
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 6), 0, 1);
                    owner.EmitConstant(literal, 0);
                    EmitEntryCall(new EntryCall(
                        effect,
                        module,
                        [],
                        []
                    ));
                    owner.EmitOrderedTailMoves([], [], [(0, 2), (1, 4), (2, 3)]);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        3
                    );
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 3);
                    EmitEntryCall(new EntryCall(
                        next,
                        null,
                        [],
                        []
                    ), CallLocation(effect, location));
                    EmitOwnedRecordHeap(5 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, 4, 1);
                    owner.LiteralOperand(result.Value);
                    for (int i = 2; i >= 0; i--)
                    {
                        owner.Operand(YRegisterTag, i);
                    }
                    ReturnCons(() => owner.Operand(XRegisterTag, 1), 3);
                }
                ));
            }
            if (ReadRewriteKeys(
                labels,
                5,
                rows.GroupBy(row => row.Tag),
                group =>
                group.Length == 1 ? group[0].Body : null
            ) is not { } dispatch)
            {
                return false;
            }

            int done = labels.Reserve();
            owner.nextLabel = labels.Next;
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(IsTuple, LabelTag, labels.Failure);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, labels.Failure);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(3, 0, 5);
            owner.EmitTuplePart(3, 1, 6);
            owner.EmitTuplePart(3, 2, 3);
            dispatch();
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, labels.Failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitProjectedRecordPipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable seed, Value: Expr.RecordConstruction { Wildcard: null } initial },
                    Expr.Match { Pattern: Pattern.Variable record, Value: Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable input] } start },
                    .., Expr.RecordAccess { Value: Expr.Variable output } result
                ]
                    } sequence
                }
            ] || !DistinctBindings(
                a,
                b,
                seed,
                record
            ) || arg.Name != b.Name || input.Name != seed.Name
                || initial.Definition.Name != result.Name || initial.Definition.Fields.Count + 1 != result.Arity
                || ReadEntryConstructedArgument(RecordExpressions.Create(initial), 0, [a.Name, b.Name]) is not { } header
                || !ReturnsShape(start))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal) { a.Name, b.Name, seed.Name, record.Name };
            var actions = new List<(int Field, Term Prefix, EntryCall Call)>();
            var stages = new List<Expr.Call>();
            string current = record.Name;
            foreach (var step in sequence.Items.Skip(2).SkipLast(1))
            {
                if (stages.Count == 0 && step is Expr.Call
                    {
                        Arguments: [
                    var prefix, Expr.List { Items: [Expr.RecordAccess { Value: Expr.Variable source } access], Tail: null },
                    Expr.Variable context
                ]
                    } action && source.Name == current && context.Name == current && access.Name == result.Name && access.Arity == result.Arity
                    && AttributeLiteral.TryNormalizeConstant(prefix, out var constant) && TryResolveOrdinaryCallTarget(action, out var module))
                {
                    actions.Add((access.Index, constant, new EntryCall(
                        action,
                        module,
                        [],
                        []
                    )));
                }
                else if (step is Expr.Match
                {
                    Pattern: Pattern.Variable next, Value: Expr.Call { Arguments: [Expr.Variable previous] } call
                } && previous.Name == current && BindOnce(names, next) && ReturnsShape(call))
                {
                    stages.Add(call);
                    current = next.Name;
                }
                else
                {
                    return false;
                }
            }
            if (current != output.Name || stages.Count == 0 || actions.Count == 0)
            {
                return false;
            }

            EmitFrameAllocation(2, 1, header.HeapWords);
            EmitFrameInitialization(0, 1);
            EmitEntryConstruction(header);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitEntryCall(new EntryCall(
                start,
                null,
                [],
                []
            ));
            var at = CallLocation(start, location);
            bool first = true;
            foreach (var (field, prefixValue, action) in actions)
            {
                EmitOwnedRecordHeap(ConsHeapWords, first ? 1 : 0);
                if (first)
                {
                    owner.EmitTuplePart(0, field, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    first = false;
                }
                else
                {
                    EmitSavedRecordField(0, field, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                }
                owner.EmitConstant(prefixValue, 0);
                EmitEntryCall(action, at);
                at = CallLocation(action.Call, at);
            }
            owner.MoveToX0(YRegisterTag, 0);
            EmitRangeTrim(1, 0);
            foreach (var stage in stages)
            {
                EmitEntryCall(new EntryCall(
                    stage,
                    null,
                    [],
                    []
                ), at);
                at = CallLocation(stage, at);
            }
            owner.EmitTuplePart(0, result.Index, 0);
            owner.EmitFrameReturn(0);

            return true;

            bool ReturnsShape(Expr.Call call) =>
                call is { Module: null, DynamicRemote: false }
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && ProveRecordShape(
                    target,
                    -1,
                    result.Name,
                    result.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif
                );
        }

        private bool TryEmitEmptyRecordForward(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable unchanged },
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Call
                    {
                        Arguments: [
                    Expr.RecordAccess { Value: Expr.Variable value } access, var seed, Expr.Variable forwarded
                ]
                    } tail
                }
            ] || !TryReadPatternAlias(alias, out var current, out var shape) || shape is not Pattern.Tuple tuple
                || !ReadOnlyField(tuple, out int field, out var tag) || !IsEmptyListPattern(tuple.Items[field])
                || !IsNilExpression(seed) || !DistinctBindings(input) || !DistinctBindings(current)
                || unchanged.Name != current.Name || value.Name != input.Name || forwarded.Name != input.Name
                || access.Arity != tuple.Items.Count || access.Name != tag.Name || !TryResolveOrdinaryCallTarget(tail, out var target)
                || !HasProvenRecordInput(
                    function,
                    0,
                    tag.Name,
                    tuple.Items.Count
                ))
            {
                return false;
            }

            bool proper = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
                ResolveBinding(caller, call, call.Arguments[0]) is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } producer
                && localFunctions.TryGetValue((producer.Function, 2), out var builder)
                && ReadConsBuilder(
                    builder,
                    out var recordName,
                    out var fields,
                    out _
                ) is not null
                && recordName == tag.Name && fields.Contains(field)
            );
            int next = Label();
            owner.EmitTuplePart(0, field, 1);
            if (proper)
            {
                owner.Op(IsNil, LabelTag, next);
                owner.EmitTypedRegister(1, ProperListTypeBits);
            }
            else
            {
                owner.EmitNilTest(XRegisterTag, 1, next);
            }
            owner.instructions.WriteByte(Return);
            Mark(next);
            owner.EmitTuplePart(0, access.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(Nil.Value, 1);
            EmitRegisterTailTarget(tail with { Module = target }, 3);

            return true;
        }

        private sealed record RecordConsStep(
            Atom Key,
            int[] Fields,
            Expr.Call Next,
            int Arity,
            Term Tag
        );

        private Dictionary<Clause, RecordConsStep>? ReadConsBuilder(
            FunctionDefinition function,
            out string recordName,
            out HashSet<int> fields,
            out Expr.Call fallback
        )
        {
            recordName = string.Empty;
            fields = [];
            fallback = null!;
            if (function.Clauses.Count < 4 || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses[^1] is not { Guard: null, Patterns: [var nil, Pattern.Variable final], Body: Expr.Variable returned }
                || !IsEmptyListPattern(nil) || IsWildcard(final) || returned.Name != final.Name
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [var ignore], Tail: Pattern.Variable tail }, Pattern.Variable previous
                ], Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Variable retained] } other
                }
                || !IsWildcard(ignore) || !DistinctBindings(tail, previous) || rest.Name != tail.Name || retained.Name != previous.Name
                || other.Function != function.Name)
            {
                return null;
            }

            var plans = new Dictionary<Clause, RecordConsStep>(ReferenceEqualityComparer.Instance);
            int arity = -1;
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List
                        {
                            Items: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom }, Pattern.Literal { Value: Atom key }, _, ..
                    ]
                            } tuple], Tail: Pattern.Variable next
                        }, Pattern.Variable state
                ], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable item, Value: Expr.Tuple { Items: [Expr.Literal tag, ..] } payload },
                    .., Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable forwarded, Expr.RecordUpdate { Value: Expr.Variable input } update
                    ]
                    } recurse
                ]
                } sequence
                    } || forwarded.Name != next.Name || input.Name != state.Name || recurse.Function != function.Name
                    || update.Fields.Count == 0 || update.Fields.Count + 2 != sequence.Items.Count
                    || update.Fields.Count + 3 >= FirstReservedXRegister || update.Arity >= RecordUpdateArityLimit
                    || arity != -1 && (update.Arity != arity || update.Name != recordName))
                {
                    return null;
                }

                var names = new HashSet<string>(StringComparer.Ordinal);
                var args = tuple.Items.Skip(2).OfType<Pattern.Variable>().ToArray();
                if (args.Length != tuple.Items.Count - 2 || !BindOnce(names, [state, next, item, .. args])
                    || !payload.Items.Skip(1).SequenceEqual(args.Select(arg => (Expr)new Expr.Variable(arg.Name))))
                {
                    return null;
                }

                int last = 0;
                foreach (var field in update.Fields)
                {
                    if (field.Index <= last || field.Index >= update.Arity || field.Value is not Expr.Variable)
                    {
                        return null;
                    }
                    last = field.Index;
                }
                for (int i = 0; i < update.Fields.Count; i++)
                {
                    if (sequence.Items[i + 1] is not Expr.Match
                        {
                            Pattern: Pattern.Variable bound,
                            Value: Expr.List { Items: [Expr.Variable value], Tail: Expr.RecordAccess { Value: Expr.Variable original } old }
                        } || !BindOnce(names, bound) || value.Name != item.Name || original.Name != state.Name
                        || old.Name != update.Name || old.Arity != update.Arity || old.Index != update.Fields[i].Index
                        || bound.Name != ((Expr.Variable)update.Fields[i].Value).Name)
                    {
                        return null;
                    }
                    fields.Add(old.Index);
                }
                arity = update.Arity;
                recordName = update.Name;
                plans.Add(clause, new(
                    key,
                    update.Fields.Select(field => field.Index).ToArray(),
                    recurse,
                    arity,
                    tag.Value
                ));
            }

            var initialized = fields;
            string record = recordName;
            fallback = other;
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(other, call) || plans.Values.Any(plan => ReferenceEquals(call, plan.Next)))
                {
                    return true;
                }

                // In-place updates are legal only when no root aliases the initial tuple. Require a fresh
                // nonconstant construction and exactly one use of its new binding, in the tail loop input.
                if (call.Arguments[1] is not Expr.Variable actual)
                {
                    return false;
                }
                foreach (var clause in caller.Clauses)
                {
                    if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                        || clause.Patterns.Cast<Pattern.Variable>().Any(v => v.Name == actual.Name)
                        || clause.Body is not Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable created, Value: Expr.RecordConstruction { Wildcard: null } initial },
                            Expr.Match { Value: var invocation }, ..
                        ]
                        } body || !ReferenceEquals(invocation, call) || created.Name != actual.Name
                        || initial.Definition.Name != record || initial.Definition.Fields.Count + 1 != arity
                        || LocalFunctionEntries.Walk(body).OfType<Expr.Variable>().Count(v => v.Name == actual.Name) != 1)
                    {
                        continue;
                    }

                    var tuple = RecordExpressions.Create(initial);
                    if (tuple.Items.All(value => value is not Expr.Variable)
                        || tuple.Items.Any(value => value is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(value, out _))
                        || !initialized.All(index => IsNilExpression(tuple.Items[index])))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }

                return false;
            }
            ) || !seeded)
            {
                return null;
            }

            return plans;
        }

        private bool TryEmitRecordConsUpdates(FunctionDefinition function)
        {
            if (ReadConsBuilder(
                function,
                out _,
                out _,
                out var fallback
            ) is not { } plans)
            {
                return false;
            }

            var rows = plans.Keys.Select(clause =>
            {
                var tuple = (Pattern.Tuple)((Pattern.List)clause.Patterns[0]).Items[0];

                return new RewriteRow(clause, tuple, (Atom)((Pattern.Literal)tuple.Items[0]).Value);
            }).ToList();

            return EmitRewriteWidths(
                rows,
                2,
                ReadWidth,
                () => EmitRegisterTailTarget(fallback, 2),
                complete: () => owner.MoveToX0(XRegisterTag, 1)
            );

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                int width = group[0].Tuple.Items.Count;
                if (group.Any(row => !row.Tag.Equals(group[0].Tag))
                    || ReadRewriteKeys(
                        labels,
                        3,
                        group.GroupBy(row => plans[row.Clause].Key),
                        arms => arms.Length == 1 ? ReadStep(plans[arms[0].Clause]) : null
                    ) is not { } choose)
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(2, 0, 3);
                    owner.EmitAtomTest(3, group[0].Tag.Name, labels.Failure);
                    owner.EmitTuplePart(2, 1, 3);
                    if (group.Length > 1)
                    {
                        Project();
                    }
                    choose();
                };

                void Project()
                {
                    for (int i = 2; i < width; i++)
                    {
                        owner.EmitTuplePart(2, i, i == width - 1 ? 2 : i + 2);
                    }
                }

                Action ReadStep(RecordConsStep step) => () =>
                {
                    EmitOwnedRecordHeap(width + step.Fields.Length * ConsHeapWords + step.Arity + 1,
                        group.Length == 1 ? 3 : width + 1);
                    if (group.Length == 1)
                    {
                        Project();
                    }
                    owner.EmitTupleHeader(XRegisterTag, width - 1, 2);
                    owner.LiteralOperand(step.Tag);
                    for (int i = 2; i < width; i++)
                    {
                        owner.Operand(XRegisterTag, i == width - 1 ? 2 : i + 2);
                    }
                    for (int i = 0; i < step.Fields.Length; i++)
                    {
                        owner.EmitTuplePart(1, step.Fields[i], i + 3);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 2), i + 3, i == step.Fields.Length - 1 ? 2 : i + 3);
                    }
                    owner.Op(UpdateRecord, AtomTag, owner.Intern(UniqueRecordUpdateHint));
                    owner.Operand(BeamWire.UnsignedTag, step.Arity);
                    owner.EmitTypedRegister(1, TupleTypeBits);
                    owner.Operand(XRegisterTag, 1);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, step.Fields.Length * 2);
                    for (int i = 0; i < step.Fields.Length; i++)
                    {
                        owner.Operand(BeamWire.UnsignedTag, step.Fields[i] + 1);
                        owner.EmitTypedRegister(i == step.Fields.Length - 1 ? 2 : i + 3, ConsTypeBits);
                    }
                    EmitRegisterTailTarget(step.Next, 2);
                };
            }
        }


        private sealed record RecordScan(
            string Head,
            string Tail,
            string Acc,
            string State,
            Expr.RecordUpdate End,
            Expr.Call Recur,
            IReadOnlyList<Pattern.Variable> Parameters
        );

        private bool TryEmitRecordScans(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                        Pattern.Variable acc, Pattern.Variable state
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [
                        { Guard: null, Patterns: [var shape] } matched,
                        {
                            Guard: null, Patterns: [Pattern.Variable any], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous },
                                Expr.Variable preserved
                            ]
                            } recur
                        }
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Pattern.Variable list, Pattern.Variable final],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable target, Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                                    Arguments: [Expr.Variable reversed]
                                } finish
                            }]
                    } end
                }
            ] || !DistinctBindings(
                head,
                tail,
                acc,
                state
            ) || !DistinctBindings(list, final)
                || !IsEmptyListPattern(empty) || !IsWildcard(any) && !DistinctBindings(
                    any,
                    head,
                    tail,
                    acc,
                    state
                )
                || head.Name != source.Name || head.Name != item.Name || rest.Name != tail.Name || previous.Name != acc.Name
                || preserved.Name != state.Name || recur.Function != function.Name || reversed.Name != list.Name || target.Name != final.Name
                || !HasProvenRecordInput(
                    function,
                    2,
                    end.Name,
                    end.Arity
                ))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            var labels = new RewriteLabels(owner.nextLabel);
            var scan = new RecordScan(
                head.Name,
                tail.Name,
                acc.Name,
                state.Name,
                end,
                recur,
                [head, tail, acc, state]
            );
            Action? body = shape is AliasPattern alias
                ? ReadReverseAppendScan(
                    labels,
                    scan,
                    alias,
                    matched.Body
                )
                : ReadKeyedRecordScan(
                    labels,
                    scan,
                    shape,
                    matched.Body
                );
            if (body is null)
            {
                return false;
            }

            labels.Failure = labels.Reserve();
            int done = labels.Reserve();
            int rejected = matched.Body is Expr.Case ? labels.Reserve() : -1;
            owner.nextLabel = labels.Next;
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            body();
            Mark(labels.Failure);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 1);
            EmitRegisterTailTarget(recur, 3);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                finish,
                finish.Module,
                [],
                []
            ));
            EmitOwnedRecordHeap(end.Arity + 1, 1);
            EmitTypedReplacement(
                end.Arity,
                end.Fields[0].Index,
                0,
                XRegisterTag,
                0,
                ProperListTypeBits
            );
            owner.EmitFrameReturn(1);
            if (matched.Body is Expr.Case decision)
            {
                EmitBinaryCaseFailure(decision, rejected, 0);
            }

            return true;
        }

        private static bool SameScanRecord(RecordScan scan, Expr.RecordAccess access) =>
            access.Name == scan.End.Name && access.Arity == scan.End.Arity
            && access.Value is Expr.Variable source && source.Name == scan.State;

        private static bool SameScanUpdate(RecordScan scan, Expr.RecordUpdate update, string source) =>
            update.Name == scan.End.Name && update.Arity == scan.End.Arity
            && update.Value is Expr.Variable input && input.Name == source;

        private void EmitScanReplacement(
            int width,
            int slot,
            int field,
            int? clear = null,
            bool unique = false
        )
        {
            EmitOwnedRecordHeap(width + 1, 1);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(unique ? UniqueRecordUpdateHint : RecordCopyHint));
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTypedRegister(slot, TupleTypeBits, registerTag: YRegisterTag);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, clear is null ? 2 : 4);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            owner.Operand(XRegisterTag, 0);
            if (clear is int index)
            {
                owner.Operand(BeamWire.UnsignedTag, index + 1);
                owner.LiteralOperand(Nil.Value);
            }
            owner.EmitFrameReturn(1);
        }

        private Action? ReadReverseAppendScan(
            RewriteLabels labels,
            RecordScan scan,
            AliasPattern alias,
            Expr body
        )
        {
            if (!TryReadPatternAlias(alias, out var whole, out var shape) || shape is not Pattern.Tuple
                {
                    Items: [
                Pattern.Literal { Value: Atom tag }, Pattern.Variable carried, Pattern.Literal key, Pattern.Variable ignored
            ]
                } || !DistinctBindings([.. scan.Parameters, whole, carried])
                || !IsWildcard(ignored) && !DistinctBindings([.. scan.Parameters, whole, carried, ignored])
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable front, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false, Arguments: [
                            Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable prior }
                        ]
                        } reverse
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable result, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable prefix,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: Expr.Call
                                {
                                    Arguments: [Expr.RecordAccess field, Expr.Variable value, Expr.Variable state]
                                } middle, Right: Expr.Variable tail
                            } second
                        } first
                    },
                    Expr.RecordUpdate
                    {
                        Fields: [
                        { Value: Expr.Variable output } set, { Value: var nil } clear
                    ]
                    } update
                ]
                } || !DistinctBindings([.. scan.Parameters, whole, carried, front, result])
                || !IsWildcard(ignored) && (ignored.Name == front.Name || ignored.Name == result.Name)
                || current.Name != whole.Name || prior.Name != scan.Acc || prefix.Name != front.Name
                || value.Name != carried.Name || tail.Name != scan.Tail || state.Name != scan.State
                || output.Name != result.Name || !SameScanRecord(scan, field) || !IsNilExpression(nil)
                || set.Index >= clear.Index || !SameScanUpdate(scan, update, scan.State)
                || !TryResolveOrdinaryCallTarget(middle, out var module))
            {
                return null;
            }

            return () =>
            {
                owner.EmitRecordTest(
                    labels.Failure,
                    XRegisterTag,
                    3,
                    tag,
                    4
                );
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitTuplePart(3, 2, 5);
                CheckRewriteLiteral(5, key.Value, labels.Failure);
                EmitFrameAllocation(5, 3, ConsHeapWords);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    2
                );
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 0);
                EmitEntryCall(new EntryCall(
                    reverse,
                    reverse.Module,
                    [],
                    []
                ));
                EmitSavedRecordField(2, field.Index, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                EmitEntryCall(new EntryCall(
                    middle,
                    module,
                    [],
                    []
                ), CallLocation(reverse, location));
                var previous = CallLocation(middle, location);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                EmitFrameInitialization(1, 2);
                owner.EmitArithmeticLine(second.SourceLine, ref previous);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(YRegisterTag, 0);
                EmitRangeTrim(2, 1);
                owner.EmitArithmeticLine(first.SourceLine, ref previous);
                EmitAppend();
                EmitScanReplacement(
                    update.Arity,
                    0,
                    set.Index,
                    clear.Index
                );
            };
        }


        private Action? ReadKeyedRecordScan(
            RewriteLabels labels,
            RecordScan scan,
            Pattern shape,
            Expr body
        )
        {
            if (shape is not Pattern.Tuple
                {
                    Items: [
                Pattern.Literal { Value: Atom tag }, Pattern.Variable annotation, Pattern.Variable key, Pattern.Variable old
            ]
                } || !DistinctBindings([.. scan.Parameters, annotation, key, old])
                || body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.KeyFind, Arguments: [
                        Expr.Variable needle, Expr.Literal { Value: Integer position }, Expr.RecordAccess lookup
                    ]
                    } find,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Call missing
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom replace }, Pattern.Variable repeated, Pattern.Variable fresh
                            ]
                        }], Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Call report,
                                Expr.Match
                            {
                                Pattern: Pattern.Variable row, Value: Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal replacement, Expr.Variable meta, Expr.Variable id, Expr.Variable value
                                ]
                                }
                            },
                                Expr.Match { Pattern: Pattern.Variable remaining, Value: Expr.Call removeFirst },
                                Expr.Match { Pattern: Pattern.Variable pending, Value: Expr.Call removeSecond },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable updated, Value: Expr.RecordUpdate
                                {
                                    Fields: [
                                    { Value: Expr.Variable a } first, { Value: Expr.Variable b } second
                                ]
                                } update
                            },
                                Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable check, Right: var nil
                                    },
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match
                                        {
                                            Pattern: Pattern.Variable result, Value: Expr.Call
                                            {
                                                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false,
                                                Arguments: [Expr.Variable prefix, Expr.List
                                                {
                                                    Items: [Expr.Variable output], Tail: Expr.Variable suffix
                                                }]
                                            } reverse
                                        },
                                            Expr.RecordUpdate { Fields: [{ Value: Expr.Variable carried } changed] } commit
                                        ]
                                    }
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call keep }
                                ]
                            }
                            ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom delete }, Pattern.Variable same
                            ]
                        }], Body: Expr.Sequence { Items: [Expr.Call warn, Expr.Call skip] }
                    }
                    ]
                } || !DistinctBindings([.. scan.Parameters, annotation, key, old, fresh, row, remaining, pending, updated, result])
                || needle.Name != key.Name || repeated.Name != key.Name || same.Name != key.Name || !SameScanRecord(scan, lookup)
                || !Continues(missing, scan.Head, scan.State) || !Continues(keep, row.Name, updated.Name) || !Continues(skip, null, scan.State)
                || !ReadMessage(
                    report,
                    [key.Name, old.Name, fresh.Name],
                    out var rewriteMessage,
                    out var rewriteTarget
                )
                || !ReadMessage(
                    warn,
                    [key.Name, old.Name],
                    out var dropMessage,
                    out var dropTarget
                )
                || meta.Name != annotation.Name || id.Name != key.Name || value.Name != fresh.Name
                || ReadDeletion(removeFirst, key.Name) is not { } fieldA || ReadDeletion(removeSecond, key.Name) is not { } fieldB
                || !SameScanUpdate(scan, update, scan.State) || first.Index >= second.Index
                || remaining.Name != a.Name || pending.Name != b.Name || check.Name != remaining.Name || !IsNilExpression(nil)
                || prefix.Name != scan.Acc || output.Name != row.Name || suffix.Name != scan.Tail
                || !SameScanUpdate(scan, commit, updated.Name) || carried.Name != result.Name)
            {
                return null;
            }

            int updateLabel = labels.Reserve();
            int deleteLabel = labels.Reserve();
            int continueLabel = labels.Reserve();

            return () =>
            {
                // The original head, actual tail and accumulator stay available on every non-matching edge.
                int rejected = labels.Next - 1;
                owner.EmitRecordTest(
                    labels.Failure,
                    XRegisterTag,
                    3,
                    tag,
                    4
                );
                EmitGeneralFrame(4, 5, 6);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    YRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    5
                );
                owner.EmitTuplePart(2, lookup.Index, 2);
                EmitRangeProjection(3, 2, 1);
                owner.EmitConstant(position, 1);
                owner.MoveToX0(YRegisterTag, 1);
                EmitEntryCall(new EntryCall(
                    find,
                    find.Module,
                    [],
                    []
                ));
                owner.EmitTupleArityDispatch(
                    rejected,
                    [(2, deleteLabel), (3, updateLabel)],
                    typeFailure: continueLabel,
                    selectorType: AtomTypeBits | TupleTypeBits,
                    project: () => EmitSavedRecordField(2, 3, 1)
                );

                Mark(updateLabel);
                MatchKey(replace, rejected);
                EmitOwnedRecordHeap(3 * ConsHeapWords, 2);
                EmitRangeProjection(0, 2, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(rewriteMessage, 0);
                var previous = CallLocation(find, location);
                EmitEntryCall(new EntryCall(
                    report,
                    rewriteTarget,
                    [],
                    []
                ), previous);
                previous = CallLocation(report, previous);
                EmitOwnedRecordHeap(5, 0);
                EmitSavedRecordField(2, 1, 0);
                owner.EmitTupleHeader(YRegisterTag, 4, 2);
                owner.LiteralOperand(replacement.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                EmitSavedRecordField(4, fieldA.Index, 2);
                owner.EmitConstant(((Expr.Literal)removeFirst.Arguments[1]).Value, 1);
                EmitFrameInitialization(0, 1);
                owner.MoveToX0(YRegisterTag, 1);
                EmitEntryCall(new EntryCall(
                    removeFirst,
                    removeFirst.Module,
                    [],
                    []
                ), previous);
                previous = CallLocation(removeFirst, previous);
                EmitSavedRecordField(4, fieldB.Index, 2);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(((Expr.Literal)removeSecond.Arguments[1]).Value, 1);
                EmitEntryCall(new EntryCall(
                    removeSecond,
                    removeSecond.Module,
                    [],
                    []
                ), previous);
                previous = CallLocation(removeSecond, previous);
                EmitOwnedRecordHeap(update.Arity + 1, 1);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(RecordCopyHint));
                owner.Operand(BeamWire.UnsignedTag, update.Arity);
                owner.EmitTypedRegister(4, TupleTypeBits, registerTag: YRegisterTag);
                owner.Operand(YRegisterTag, 4);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, first.Index + 1);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, second.Index + 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitNilTest(YRegisterTag, 1, continueLabel);
                PushSaved(3);
                owner.MoveToX0(YRegisterTag, 5);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    YRegisterTag,
                    5
                );
                EmitRangeTrim(5, 1);
                EmitEntryCall(new EntryCall(
                    reverse,
                    reverse.Module,
                    [],
                    []
                ), previous);
                EmitScanReplacement(
                    commit.Arity,
                    0,
                    changed.Index,
                    unique: true
                );

                Mark(deleteLabel);
                MatchKey(delete, rejected);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                EmitRangeTrim(3, 3);
                owner.EmitConstant(dropMessage, 0);
                EmitEntryCall(new EntryCall(
                    warn,
                    dropTarget,
                    [],
                    []
                ), CallLocation(find, location));
                owner.EmitOrderedTailMoves([], [], [(0, 0), (1, 2), (2, 1)]);
                EmitPreparedFrameTail(new EntryCall(
                    skip,
                    null,
                    [],
                    []
                ), CallLocation(warn, location), 3);

                Mark(continueLabel);
                PushSaved(5);
                owner.EmitOrderedTailMoves([], [], [(0, 3), (2, 4)]);
                EmitPreparedFrameTail(new EntryCall(
                    missing,
                    null,
                    [],
                    []
                ), location, 6);
            };

            void PushSaved(int tail)
            {
                EmitOwnedRecordHeap(ConsHeapWords, 0);
                owner.instructions.WriteByte(PutList);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, tail);
                owner.Operand(XRegisterTag, 1);
            }

            void MatchKey(Atom name, int failure)
            {
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, name.Name, failure);
                owner.EmitTuplePart(0, 1, 2);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
            }

            Expr.RecordAccess? ReadDeletion(Expr.Call call, string keyName) =>
                call is
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.KeyDelete, DynamicRemote: false,
                    Arguments: [Expr.Variable input, Expr.Literal { Value: Integer }, Expr.RecordAccess field]
                }
                && input.Name == keyName && SameScanRecord(scan, field) ? field : null;

            bool ReadMessage(
                Expr.Call call,
                string[] arguments,
                out Term message,
                out string? module
            )
            {
                message = null!;
                module = null;

                return call.Arguments is [var format, Expr.List { Tail: null } items, Expr.Variable state]
                    && state.Name == scan.State && items.Items.SequenceEqual(arguments.Select(name => (Expr)new Expr.Variable(name)))
                    && AttributeLiteral.TryNormalizeConstant(format, out message) && TryResolveOrdinaryCallTarget(call, out module);
            }

            bool Continues(Expr.Call call, string? head, string state) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable tail, var list, Expr.Variable source] }
                && call.Function == scan.Recur.Function && tail.Name == scan.Tail && source.Name == state
                && (head is null ? list is Expr.Variable same && same.Name == scan.Acc
                    : list is Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable rest }
                        && current.Name == head && rest.Name == scan.Acc);
        }

        private sealed record RecordProofScope(FunctionDefinition Function, Clause Clause, IReadOnlyList<Expr> Prefix);

        // A successful dominating tuple match proves the incoming record across
        // local forwarding edges. Keep the update in the second outgoing X
        // register only when the original record dies at that update.
        private bool TryEmitConditionalForward(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, var alias],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [{ Value: Expr.Variable incoming } change]
                        } update]
                    } applied
                },
                {
                    Guard: null, Patterns: [var ignored, Pattern.Variable remaining],
                    Body: Expr.Call { Arguments: [Expr.Variable unchanged] } fallback
                }]
                || !IsEffectWildcard(ignored) || IsWildcard(remaining)
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not
                { Item: Pattern.Literal { Value: Atom expected } } record
                || !DistinctBindings(input, record.State) || incoming.Name != input.Name
                || original.Name != record.State.Name || change.Index != record.Field
                || unchanged.Name != remaining.Name || !HasOrdinaryClosedTryTarget(applied)
                || !HasOrdinaryClosedTryTarget(fallback))
            {
                return false;
            }

            // Updating the selected field cannot fail once the tuple shape
            // holds. A public entry still has to route non-records to fallback.
            int next = Label();
            if (!HasCheckedRecordEdge(
                function,
                1,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    next,
                    XRegisterTag,
                    1,
                    Term.A(update.Name),
                    update.Arity
                );
            }
            owner.EmitTuplePart(1, record.Field, 2);
            owner.EmitAtomTest(2, expected.Name, next);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                1,
                0,
                [(change.Index, XRegisterTag, 0, null)]
            );
            EmitPreparedTail(applied, location);
            Mark(next);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private static bool BindsNestedRecord(
            Pattern pattern,
            string name,
            string tag,
            int width
        )
        {
            // A successful clause head establishes all component patterns,
            // including aliases inside nested event tuples and list cells.
            if (pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape))
            {
                return binding.Name == name && shape is Pattern.Tuple record && record.Items.Count == width
                        && HasTupleTag(record, out var key) && key.Name == tag
                    || BindsNestedRecord(
                        shape,
                        name,
                        tag,
                        width
                    );
            }

            return pattern switch
            {
                Pattern.Tuple tuple => tuple.Items.Any(item => BindsNestedRecord(
                    item,
                    name,
                    tag,
                    width
                )),
                Pattern.List list => list.Items.Any(item => BindsNestedRecord(
                    item,
                    name,
                    tag,
                    width
                ))
                    || list.Tail is { } tail && BindsNestedRecord(
                        tail,
                        name,
                        tag,
                        width
                    ),
                _ => false
            };
        }

        private bool TryEmitLookupFieldPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var table, Expr.Variable key] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.List { Items: [Pattern.Tuple hit], Tail: null }],
                            Body: Expr.RecordUpdate
                            {
                                Value: Expr.Variable original,
                                Fields: [{ Value: Expr.Variable a } left, { Value: Expr.Variable b } right]
                            } update
                        },
                        { Guard: null, Patterns: [var empty], Body: Expr.Variable kept }]
                    } decision
                },
                { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable unchanged }]
                || !TryReadPatternAlias(alias, out var input, out var shape) || shape is not Pattern.Tuple tuple
                || !HasTupleTag(tuple, out var tag) || tag.Name != update.Name || tuple.Items.Count != update.Arity
                || !HasTupleTag(hit, out var resultTag) || !DistinctBindings(
                    input,
                    new Pattern.Variable(key.Name),
                    new Pattern.Variable(a.Name),
                    new Pattern.Variable(b.Name)
                )
                || original.Name != input.Name || kept.Name != input.Name || IsWildcard(other) || unchanged.Name != other.Name
                || ListEntryTest(empty) != IsNil || left.Index >= right.Index || !TryFoldSourceConstant(table, out var source)
                || !TryResolveOrdinaryCallTarget(read, out _)
                || !HasCheckedRecordEdge(
                    function,
                    0,
                    tag.Name,
                    tuple.Items.Count
                ))
            {
                return false;
            }

            int selector = -1;
            int argument = -1;
            Atom? expected = null;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is Pattern.Literal { Value: Atom literal } && expected is null)
                {
                    selector = i;
                    expected = literal;
                }
                else if (tuple.Items[i] is Pattern.Variable variable && variable.Name == key.Name && argument < 0)
                {
                    argument = i;
                }
                else if (!IsEffectWildcard(tuple.Items[i]))
                {
                    return false;
                }
            }

            int first = -1;
            int second = -1;
            for (int i = 1; i < hit.Items.Count; i++)
            {
                if (hit.Items[i] is Pattern.Variable lhs && lhs.Name == a.Name && first < 0)
                {
                    first = i;
                }
                else if (hit.Items[i] is Pattern.Variable rhs && rhs.Name == b.Name && second < 0)
                {
                    second = i;
                }
                else if (!IsEffectWildcard(hit.Items[i]))
                {
                    return false;
                }
            }
            if (first < 0 || second <= first || expected is null || argument < 0)
            {
                return false;
            }

            // Demand the lookup key only on the selected edge. Preserve X0
            // through all shape tests to report the original case value.
            int miss = Label();
            int bypass = Label();
            int failure = Label();
            owner.EmitTuplePart(0, selector, 1);
            owner.EmitAtomTest(1, expected.Name, bypass);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, argument, 1);
            owner.EmitConstant(source, 0);
            var at = EmitBranchCall(read, location);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                resultTag,
                hit.Items.Count
            );
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            owner.EmitTuplePart(1, first, 0);
            owner.EmitTuplePart(1, second, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(left.Index, XRegisterTag, 0, null), (right.Index, XRegisterTag, 1, null)]
            );
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(bypass);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            var site = new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine);
            EmitCaseEnd(site.Line == 0 || site == at ? null : site);

            return true;
        }

        private bool TryEmitGroupedFieldFold(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.List
                    {
                        Items: [Pattern.Tuple
                        {
                            Items: [Pattern.Variable first, Pattern.Tuple
                            {
                                Items: [Pattern.Variable second, Pattern.Variable argument]
                            }]
                        }], Tail: Pattern.Variable tail
                    }, var shape],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var seed] } step,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload] }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match { Pattern: Pattern.Variable previous, Value: Expr.Call read },
                                        Expr.Match
                                {
                                    Pattern: Pattern.Variable next, Value: Expr.List
                                    {
                                        Items: [Expr.Tuple group], Tail: Expr.Call drop
                                    }
                                }, Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                            Expr.Variable original, Expr.Variable rest, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable source, Fields: [{ Index: var index, Value: Expr.Variable replacement }]
                                    } update
                                        ]
                                } recur]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable passthrough }
                            ]
                    }
                },
                {
                    Guard: null, Patterns: [var ignored, Pattern.Literal { Value: Nil } or Pattern.List { Items.Count: 0, Tail: null }, Pattern.Variable result],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom done }, Expr.Variable final] }
                }
                ]
                || !(IsEffectWildcard(ignored) || ignored is Pattern.Variable unused && unused.Name != result.Name)
                || !DistinctBindings(result) || result.Name != final.Name
                || ReadEventRecord(shape) is not { Alias: { } state, Fields.Count: 1 } record
                || update.Name != record.Tag.Name || update.Arity != record.Count || source.Name != state.Name
                || read.Arguments is not [Expr.Variable lookup, Expr.Variable rows, var defaultValue]
                || lookup.Name != key.Name || !record.Fields.TryGetValue(rows.Name, out var field) || field != index
                || !DistinctBindings(
                    key,
                    first,
                    second,
                    argument,
                    tail,
                    state,
                    payload,
                    previous,
                    next,
                    other
                )
                || new[] { key, first, second, argument, tail, payload, previous, next, other }.Any(item => item.Name == rows.Name)
                || input.Name != argument.Name || other.Name != passthrough.Name
                || drop.Arguments is not [Expr.Variable removed, Expr.Variable list] || removed.Name != key.Name || list.Name != rows.Name
                || recur.Function != function.Name || original.Name != key.Name || rest.Name != tail.Name || replacement.Name != next.Name
                || group.Items is not [Expr.Variable groupKey, Expr.List { Items: [Expr.Tuple row], Tail: Expr.Variable old }]
                || groupKey.Name != key.Name || old.Name != previous.Name || row.Items is not [Expr.Variable outer, Expr.Tuple pair]
                || outer.Name != first.Name || !MatchesVariables(pair.Items, second, payload)
                || !TryFoldSourceConstant(seed, out var initial) || !TryFoldSourceConstant(defaultValue, out var empty)
                || !TryResolveOrdinaryCallTarget(step, out var producer) || !HasFixedTupleCallResult(step, 2)
                || !TryResolveOrdinaryCallTarget(read, out var reader) || !TryResolveOrdinaryCallTarget(drop, out var delete)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int rejected = Label();
            int end = Label();
            owner.EmitNonemptyList(1, end);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 2, fail);
            owner.EmitTuplePart(3, 0, 5);
            owner.EmitTuplePart(3, 1, 3);
            EmitTupleArityGuard(3, 2, fail);
            owner.frameEntryTupleReads.Add((entry, 3, 0, 6));
            owner.EmitTuplePart(3, 0, 6);
            EmitDetailRecordTest(
                2,
                record.Count,
                record.Tag,
                fail
            );
            EmitFrameAllocation(7, 7);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(6, 2);
            SaveOutgoingX(5, 3);
            SaveOutgoingX(4, 4);
            SaveOutgoingX(2, 5);
            SaveOutgoingX(0, 6);
            owner.EmitTuplePart(3, 1, 0);
            owner.EmitConstant(initial, 1);
            var produced = EmitBranchCall(step with { Module = producer }, location);
            SaveOutgoingX(0, 1);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                rejected,
                TupleTypeBits
            );

            // Preserve the selector until the last call. A failed tag test
            // returns it unchanged. The record is live for the final copy.
            EmitSavedTuplePart(
                5,
                field,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(empty, 2);
            ReloadOutgoingY(6, 0);
            var fetched = EmitBranchCall(read with { Module = reader }, produced);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(6, 2);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(drop with { Module = delete }, fetched);

            // Only pure constructors move past the tail call expression.
            // One reservation covers the spine, its pairs and the record.
            const int pairWords = 3;
            int heap = 3 * pairWords + 2 * ConsHeapWords + record.Count + 1;
            EmitOwnedRecordHeap(heap, 1);
            EmitSavedRecordField(1, 1, 1);
            EmitPair(2);
            EmitPair(3);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPair(6);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitStackRecordUpdateTo(
                record.Count,
                5,
                2,
                false,
                (field, XRegisterTag, 0, ConsTypeBits)
            );
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(6, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 7);

            Mark(rejected);
            owner.EmitFrameReturn(7);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 1, fail);
            EmitOwnedRecordHeap(pairWords, function.Arity);
            EmitTaggedValue(done, 2, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitPair(int slot) => owner.EmitTagMatchTuple(1, (YRegisterTag, slot), (XRegisterTag, 1));
        }

        private bool TryEmitForwardedRecordUpdate(FunctionDefinition function)
        {
            if (TryEmitGroupedFieldFold(function))
            {
                return true;
            }

            if (TryEmitConditionalForward(function) || TryEmitLookupFieldPair(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable context, Pattern.Variable input, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable payload, Value: Expr.Tuple
                            { Items: [Expr.Literal head, Expr.List { Tail: null, Items: [Expr.Variable item] }] }
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable updated, Value: Expr.RecordUpdate
                            { Value: Expr.Variable source, Fields.Count: > 1 } update
                        },
                            Expr.Match { Pattern: Pattern.Variable converted, Value: Expr.Call convert },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable product, Value: Expr.Tuple
                            { Items: [Expr.Literal wrapper, Expr.Variable value] }
                        },
                            Expr.Case
                        {
                            Value: Expr.Call consume, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable result] }],
                                Body: Expr.Variable answer
                            },
                            {
                                Guard: null, Patterns: [Pattern.Variable failed], Body: Expr.Call
                                { Function: AutoImportNames.Throw, Arguments: [Expr.Variable thrown] } reject
                            }
                            ]
                        }
                        ]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || source.Name != input.Name || value.Name != converted.Name
                || result.Name != answer.Name || failed.Name != thrown.Name || !owner.ResolvesErlangBif(reject)
                || !MatchesVariables(convert.Arguments, context, updated)
                || !MatchesVariables(consume.Arguments, context, product)
                || !TryResolveOrdinaryCallTarget(convert, out var converter)
                || !TryResolveOrdinaryCallTarget(consume, out var consumer)
                || !HasProvenRecordInput(
                    function,
                    1,
                    update.Name,
                    update.Arity
                ))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, payload, updated, converted, product, result])
                || !DistinctBindings([.. parameters, payload, updated, converted, product, failed]))
            {
                return false;
            }

            int Register(Expr.Variable variable) => Array.FindIndex(parameters, p => p.Name == variable.Name);
            int element = Register(item);
            if (element < 0)
            {
                return false;
            }

            var changes = new List<(int Index, int Tag, int Source, Term? Literal)>();
            var facts = new Dictionary<int, (int Type, long? Lower)>();
            foreach (var field in update.Fields.OrderBy(field => field.Index))
            {
                if (field.Value is not Expr.Variable argument || changes.Any(change => change.Index == field.Index))
                {
                    return false;
                }

                if (argument.Name == payload.Name)
                {
                    changes.Add((field.Index, XRegisterTag, 0, null));
                    facts[field.Index] = (TupleTypeBits, null);
                    continue;
                }

                int register = Register(argument);
                if (register <= 0)
                {
                    return false;
                }

                changes.Add((field.Index, XRegisterTag, register, null));
                if (owner.ReadStructuralEntryAtoms((function.Name, function.Arity), register) is { Count: > 0 })
                {
                    facts[field.Index] = (AtomTypeBits, null);
                }
                else if (ForwardedCounterMinimum(function, register) is long minimum)
                {
                    facts[field.Index] = (IntegerTypeBits, minimum);
                }
            }

            const int frame = 1;
            const int pair = 2;
            int failure = Label();
            EmitFrameAllocation(function.Arity, frame, ConsHeapWords + pair + 1 + update.Arity + 1);
            SaveOutgoingX(0, 0);
            owner.Op(PutList, XRegisterTag, element);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, pair);
            owner.LiteralOperand(head.Value);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                1,
                1,
                changes.ToArray(),
                fieldTypes: facts
            );
            owner.MoveToX0(YRegisterTag, 0);
            owner.EmitCallLine(convert, location);
            Call(converter, convert.Function, convert.Arguments.Count);
            EmitOwnedRecordHeap(pair + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, pair, 1);
            owner.LiteralOperand(wrapper.Value);
            owner.Operand(XRegisterTag, 0);
            owner.MoveToX0(YRegisterTag, 0);
            EmitFrameInitialization(0, frame);
            var previous = CallLocation(convert, location);
            owner.EmitCallLine(consume, previous);
            Call(consumer, consume.Function, consume.Arguments.Count);
            EmitDetailRecordTest(
                0,
                pair,
                tag,
                failure,
                HasFixedTupleCallResult(consume, pair) ? TupleTypeBits : 0
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(frame);
            Mark(failure);
            var at = CallLocation(consume, previous);
            if (ReadStackFreeThrow(reject) is { } raise)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(raise, frame, at);
            }
            else
            {
                EmitBranchTail(reject with { Module = ErlangModuleNames.Module }, frame, at);
            }

            return true;
        }

        private long? ForwardedCounterMinimum(FunctionDefinition target, int register)
        {
            long? minimum = null;
            bool proven = HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, call) =>
            {
                if (call.Arguments[register] is not Expr.Variable argument
                    || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } row
                    || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                int parameter = ArgumentRegister(row, argument.Name);
                var edges = LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk)
                    .OfType<Expr.Call>().Where(edge => edge.Module is null && !edge.DynamicRemote
                        && edge.Function == caller.Name && edge.Arguments.Count == caller.Arity).ToArray();
                if (parameter < 0 || edges is not [var recursive] || recursive.Arguments[parameter] is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: Expr.Variable count, Right: Expr.Literal { Value: Integer step }
                    } || step.Value <= 0
                    || !caller.Clauses.Any(branch => HasUnshadowedInvocation(branch, recursive)
                        && ArgumentRegister(branch, count.Name) == parameter)
                    || ReadPositiveRecursiveCounterMinimum(caller, recursive, parameter) is not long seed)
                {
                    return false;
                }

                minimum = Math.Min(minimum ?? seed, seed);

                return true;
            }
            );

            return proven ? minimum : null;
        }

        private bool HasProvenRecordInput(
            FunctionDefinition function,
            int input,
            string recordName,
            int recordArity
        ) => ProveRecordShape(
            function,
            input,
            recordName,
            recordArity,
            owner.exportedFunctions,
            localFunctions,
            owner.IsDeclaredNative,
            owner.ResolvesErlangBif
        );

        internal static bool ProveRecordShape(
            FunctionDefinition function,
            int input,
            string recordName,
            int recordArity,
            IReadOnlySet<(string Name, int Arity)> exports,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
            Func<(string Name, int Arity), bool> native,
            Func<Expr.Call, bool> resolvesBif,
            int? resultField = null,
            int? integerField = null
        )
        {
            var active = new HashSet<(string Function, int Arity, int? Parameter, int? Field)>();

            // Cache within this one shape proof. Every traversed edge is required,
            // so a failed dependency aborts the whole proof, including cycles.
            var provenParameters = new HashSet<(string Function, int Arity, int Parameter)>();

            return input < 0 ? ProveResult(function, resultField) : ProveParameter(function, input);

            bool ProveParameter(FunctionDefinition target, int parameter)
            {
                if (native((target.Name, target.Arity)))
                {
                    return false;
                }

                var key = (target.Name, target.Arity, (int?)parameter, (int?)null);
                var parameterKey = (target.Name, target.Arity, parameter);
                if (provenParameters.Contains(parameterKey) || !active.Add(key))
                {
                    // Every caller on the cycle must preserve the shape on successful return.
                    return true;
                }

                bool proven = HasOnlyLocalCalls(
                    target,
                    target.Arity,
                    exports,
                    localFunctions,
                    (caller, invocation) =>
                {
                    Clause? clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, invocation));
                    if (clause is null)
                    {
                        return false;
                    }

                    var prefix = new List<Expr>();
                    foreach (var sequence in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Sequence>())
                    {
                        int position = Array.FindIndex(sequence.Items.ToArray(),
                            item => LocalFunctionEntries.Walk(item).Any(child => ReferenceEquals(child, invocation)));
                        if (position > 0)
                        {
                            // The binding dominates the use only inside this sequence, never in a sibling alternative.
                            prefix.AddRange(sequence.Items.Take(position));
                        }
                    }

                    return ProveValue(invocation.Arguments[parameter], null, new(caller, clause, prefix));
                }
                );
                active.Remove(key);
                if (proven)
                {
                    provenParameters.Add(parameterKey);
                }

                return proven;
            }

            bool ProveResult(FunctionDefinition target, int? field)
            {
                if (native((target.Name, target.Arity)))
                {
                    return false;
                }

                var key = (target.Name, target.Arity, (int?)null, field);
                if (!active.Add(key))
                {
                    return true;
                }

                bool proven = target.Clauses.All(clause => ProveValue(clause.Body, field, new(target, clause, [])));
                active.Remove(key);

                return proven;
            }

            // A tag check alone says nothing about the type of a field. Trace
            // unchanged fields back through the original carrier, including
            // calls made from receive arms and variables bound by aliases.
            bool IntegerValue(Expr expression, RecordProofScope scope)
            {
                switch (expression)
                {
                    case Expr.Literal { Value: Integer }:
                        return true;
                    case Expr.RecordAccess access:
                        return access.Name == recordName && access.Arity == recordArity && access.Index == integerField
                            && ProveValue(access.Value, null, scope);
                    case Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus } arithmetic:
                        return IntegerValue(arithmetic.Left, scope) && IntegerValue(arithmetic.Right, scope);
                    case Expr.Variable variable:
                        for (int i = scope.Prefix.Count - 1; i >= 0; i--)
                        {
                            if (scope.Prefix[i] is Expr.Match { Pattern: Pattern.Variable binding } match && binding.Name == variable.Name)
                            {
                                return IntegerValue(match.Value, scope with { Prefix = scope.Prefix.Take(i).ToArray() });
                            }
                        }

                        return false;
                    default:
                        return false;
                }
            }

            bool ProveValue(Expr expression, int? field, RecordProofScope scope)
            {
                switch (expression)
                {
                    case Expr.RecordConstruction record when field is null:
                        if (record.Definition.Name != recordName || record.Definition.Fields.Count + 1 != recordArity)
                        {
                            return false;
                        }

                        if (integerField is not int initialized)
                        {
                            return true;
                        }

                        return record.Wildcard is null && IntegerValue(RecordExpressions.Create(record).Items[initialized], scope);
                    case Expr.RecordUpdate update when field is null:
                        if (update.Name != recordName || update.Arity != recordArity)
                        {
                            return false;
                        }

                        if (integerField is not int changed)
                        {
                            return true;
                        }

                        return update.Fields.FirstOrDefault(item => item.Index == changed) is { } assignment
                            ? IntegerValue(assignment.Value, scope)
                            : ProveValue(update.Value, null, scope);
                    case Expr.Tuple tuple:
                        return field is int index
                            ? index < tuple.Items.Count && ProveValue(tuple.Items[index], null, scope)
                            : tuple.Items.Count == recordArity
                                && tuple.Items[0] is Expr.Literal { Value: Atom tag } && tag.Name == recordName
                                && (integerField is not int offset || IntegerValue(tuple.Items[offset], scope));
                    case Expr.Match match:
                        return ProveValue(match.Value, field, scope);
                    case Expr.Sequence sequence:
                        return ProveValue(sequence.Items[^1], field, scope with { Prefix = [.. scope.Prefix, .. sequence.Items.SkipLast(1)] });
                    case Expr.Block block:
                        return ProveValue(block.Body, field, scope);
                    case Expr.Try attempt:
                        // Only returning arms contribute a value. A successful
                        // after expression discards its result, and a throwing
                        // one cannot reach the caller's continuation.
                        bool normal = attempt.Clauses.Count == 0
                            ? ProveValue(attempt.Body, field, scope)
                            : attempt.Clauses.All(branch => ProveValue(branch.Body, field, scope));

                        return normal && attempt.Catches.All(branch => ProveValue(branch.Body, field, scope));
                    case Expr.Case decision:
                        return decision.Clauses.All(branch => ProveValue(branch.Body, field, scope));
                    case Expr.If decision:
                        return decision.Clauses.All(branch => ProveValue(branch.Body, field, scope));
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target):
                        return ProveResult(target, field);
                    case Expr.Call call when IsControlTransfer(call.Function, call.Arguments.Count) && resolvesBif(call):
                        return true;
                    case Expr.Variable variable:
                        return ProveVariable(variable.Name, field, scope);
                    default:
                        return false;
                }
            }

            bool ProveVariable(string name, int? field, RecordProofScope scope)
            {
                for (int index = scope.Prefix.Count - 1; index >= 0; index--)
                {
                    if (scope.Prefix[index] is not Expr.Match match)
                    {
                        continue;
                    }

                    if (match.Pattern is Pattern.Variable variable && variable.Name == name)
                    {
                        return ProveValue(match.Value, field, scope with { Prefix = scope.Prefix.Take(index).ToArray() });
                    }

                    if (field is null && match.Pattern is Pattern.Tuple tuple)
                    {
                        // A match also narrows its right-hand variable on the
                        // continuation, even when none of the fields is bound.
                        if (integerField is null && match.Value is Expr.Variable checkedValue && checkedValue.Name == name
                            && tuple.Items.Count == recordArity
                            && tuple.Items[0] is Pattern.Literal { Value: Atom matchedTag } && matchedTag.Name == recordName)
                        {
                            return true;
                        }

                        int element = tuple.Items.ToList().FindIndex(pattern => pattern is Pattern.Variable item && item.Name == name);
                        if (element >= 0)
                        {
                            return ProveValue(match.Value, element, scope with { Prefix = scope.Prefix.Take(index).ToArray() });
                        }
                    }
                }

                for (int index = 0; index < scope.Clause.Patterns.Count; index++)
                {
                    Pattern pattern = scope.Clause.Patterns[index];
                    if (pattern is Pattern.Variable parameter && parameter.Name == name)
                    {
                        return field is null && ProveParameter(scope.Function, index);
                    }

                    if (integerField is not null && field is null && pattern is AliasPattern alias
                        && TryReadPatternAlias(alias, out var whole, out _) && whole.Name == name)
                    {
                        return ProveParameter(scope.Function, index);
                    }

                    if (integerField is null && field is null && BindsNestedRecord(
                        pattern,
                        name,
                        recordName,
                        recordArity
                    ))
                    {
                        return true;
                    }
                }

                return false;
            }
        }
    }
}
