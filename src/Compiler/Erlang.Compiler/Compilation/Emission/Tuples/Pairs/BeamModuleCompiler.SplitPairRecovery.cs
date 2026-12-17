using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (EntryCall First, Expr.Call Second, int Left, int Right)? ReadSplitPairProducer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Arity < 2 || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call first },
                        Expr.Tuple { Items: [Expr.Variable stored, Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b] } second] }
                    ]
                    }
                } clause] || !HasUnconditionalParameters(clause) || stored.Name != result.Name
                || !DistinctBindings([.. clause.Patterns.Cast<Erlang.Pattern.Variable>(), result])
                || !TryResolveOrdinaryCallTarget(second, out var module))
            {
                return null;
            }

            var names = clause.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            int left = Array.IndexOf(names, a.Name);
            int right = Array.IndexOf(names, b.Name);
            if (right < 0 || left <= right || ReadEntryCall(first, names) is not { } plan)
            {
                return null;
            }

            return (plan, second with { Module = module }, left, right);
        }

        private bool TryEmitSplitPairProducer(FunctionDefinition function)
        {
            if (recursiveClosure is not null || ReadSplitPairProducer(function) is not { } plan)
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(plan.Left, 0);
            SaveOutgoingX(plan.Right, 1);
            EmitEntryCall(plan.First);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCall(plan.Second, CallLocation(plan.First.Call, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitLookupRecovery(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom fastKey }, Erlang.Pattern.Variable ignored, var first],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable fresh,
                            Value: Expr.Call { Arguments: [Expr.Variable seed] } generate
                        },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom quick }, Expr.Variable generated, Expr.Variable kept] }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [var request, Erlang.Pattern.Variable other, var second],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable key] } lookup,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom miss }, var missing, Expr.Variable same] }
                        },
                        {
                            Guard: null, Patterns: [var found],
                            Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable candidate, Expr.Variable arg] } validate } check
                        }
                            ]
                    } decision
                }
                ] || ReadEventRecord(first) is not { Alias: { } fast } shortState
                || !shortState.Fields.TryGetValue(seed.Name, out int seedIndex)
                || !TryResolveOrdinaryCallTarget(generate, out var generateModule)
                || fresh.Name != generated.Name || kept.Name != fast.Name || IsWildcard(fresh)
                || !TryFoldSourceConstant(missing, out var notFound)
                || ReadEventRecord(request) is not { Alias: null, Count: 2, Fields.Count: 1 } command
                || !command.Fields.ContainsKey(key.Name)
                || ReadEventRecord(second) is not { Alias: { } state } record || record.Count >= RecordUpdateArityLimit
                || !record.Fields.TryGetValue(a.Name, out int left) || !record.Fields.TryGetValue(b.Name, out int right)
                || !record.Fields.TryGetValue(arg.Name, out int extra) || same.Name != state.Name
                || ReadEventRecord(found) is not { Alias: { } bound } value || bound.Name != candidate.Name
                || !TryResolveOrdinaryCallTarget(lookup, out var lookupModule)
                || !TryResolveOrdinaryCallTarget(validate, out var checkModule)
                || !ReadBooleanBranches(check, out var accepted, out var rejected)
                || accepted is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom success }, Expr.Variable result, Expr.Variable retained]
                } || result.Name != bound.Name || retained.Name != state.Name
                || rejected is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] },
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                            Expr.Variable p, Expr.Variable q, Expr.Variable context, Expr.Variable id, Expr.Variable payload
                        ]
                        } repair
                    },
                    Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom failed }, var replacement, Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [
                            { Value: Expr.Variable u } firstChange, { Value: Expr.Variable v } secondChange
                        ]
                        } update]
                    }
                ]
                }
                || !TryFoldSourceConstant(replacement, out var substitute) || target.Name != state.Name
                || update.Name != record.Tag.Name || update.Arity != record.Count || firstChange.Index <= 0
                || firstChange.Index >= secondChange.Index || secondChange.Index >= record.Count
                || !DistinctBindings(x, y) || x.Name != u.Name || y.Name != v.Name
                || a.Name != p.Name || b.Name != q.Name || key.Name != id.Name
                || !value.Fields.TryGetValue(payload.Name, out int payloadIndex)
                || !record.Fields.TryGetValue(context.Name, out int contextIndex)
                || !localFunctions.TryGetValue((repair.Function, repair.Arguments.Count), out var producer)
                || ReadSplitPairProducer(producer) is null)
            {
                return false;
            }

            string[] quickBindings = [.. shortState.Fields.Keys, fast.Name, fresh.Name, ignored.Name];
            string[] bindings = [.. record.Fields.Keys, .. command.Fields.Keys, .. value.Fields.Keys, state.Name, bound.Name,
                other.Name, x.Name, y.Name];
            if (quickBindings.Distinct(StringComparer.Ordinal).Count() != quickBindings.Length
                || bindings.Distinct(StringComparer.Ordinal).Count() != bindings.Length)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int valid = Label();
            int invalid = Label();
            int atom = Label();
            int simple = Label();
            int notBoolean = Label();
            int notRecord = Label();
            owner.Op(IsTuple, LabelTag, simple);
            owner.Operand(XRegisterTag, 0);
            TestTuple(command, failure);
            EmitDetailRecordTest(
                2,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(3, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 4);
            EmitSavedTupleField(
                XRegisterTag,
                2,
                left,
                3
            );
            EmitSavedTupleField(
                XRegisterTag,
                2,
                right,
                2
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            var previous = EmitBranchCall(lookup with { Module = lookupModule }, location);
            SaveOutgoingX(0, 0);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            TestTuple(value, notRecord);
            owner.EmitTuplePart(
                4,
                extra,
                1,
                YRegisterTag
            );
            previous = EmitBranchCall(validate with { Module = checkModule }, previous);
            owner.EmitAtomSelection(
                0,
                notBoolean,
                ErlangBooleanAtoms.False,
                invalid,
                ErlangBooleanAtoms.True,
                valid
            );
            Mark(valid);
            EmitOwnedRecordHeap(4, 0);
            Reply(
                success,
                null,
                YRegisterTag,
                0,
                YRegisterTag,
                4,
                5
            );
            Mark(invalid);
            owner.EmitTuplePart(
                0,
                payloadIndex,
                4,
                YRegisterTag
            );
            owner.EmitTuplePart(
                4,
                contextIndex,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            EmitRangeTrim(4, 1);
            EmitBranchCall(repair, previous);
            // The local pair producer returns a tuple on every normal exit.
            EmitOwnedRecordHeap(record.Count + 1 + 4, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                0,
                0,
                [(firstChange.Index, XRegisterTag, 1, null), (secondChange.Index, XRegisterTag, 0, null)]
            );
            Reply(
                failed,
                substitute,
                0,
                0,
                XRegisterTag,
                0,
                1
            );
            Mark(atom);
            owner.EmitAtomTest(0, absent.Name, notRecord);
            EmitOwnedRecordHeap(4, 0);
            Reply(
                miss,
                notFound,
                0,
                0,
                YRegisterTag,
                4,
                5
            );
            Mark(simple);
            owner.EmitAtomTest(0, fastKey.Name, failure);
            EmitDetailRecordTest(
                2,
                shortState.Count,
                shortState.Tag,
                failure
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitTuplePart(2, seedIndex, 0);
            EmitBranchCall(generate with { Module = generateModule }, location);
            EmitOwnedRecordHeap(4, 1);
            Reply(
                quick,
                null,
                XRegisterTag,
                0,
                YRegisterTag,
                0,
                1
            );
            Mark(notBoolean);
            EmitCaseEnd(CaseSourceLocation(check));
            Mark(notRecord);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void TestTuple(EventRecord input, int rejectedAt)
            {
                owner.Op(IsTaggedTuple, LabelTag, rejectedAt);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, input.Count);
                owner.LiteralOperand(input.Tag);
            }

            void Reply(
                Atom tag,
                Term? literal,
                int resultTag,
                int output,
                int stateTag,
                int carrier,
                int frame
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                if (literal is null)
                {
                    owner.Operand(resultTag, output);
                }
                else
                {
                    owner.LiteralOperand(literal);
                }

                owner.Operand(stateTag, carrier);
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
