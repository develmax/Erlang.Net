using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTableListChange(FunctionDefinition function)
        {
            if (ReadLookupContext(function) is not { Inputs.Length: 3 } context || ReadTableLookup(context) is not { } table
                || ReadTableMatch(table) is not
                {
                    Columns: [var list], Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } test, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: var present },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var absent }]
                    }
                } row
                || IsWildcard(list) || !MatchesVariables(test.Arguments, context.Inputs[2], list)
                || !TryResolveOrdinaryCallTarget(test, out _))
            {
                return false;
            }

            if (row.Choice.Clauses is [_, { Guard: null, Patterns: [var empty], Body: var initial },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Tuple
                    { Items: [Expr.Literal { Value: Atom error }, Expr.Variable rejected] }
                }]
                && IsEmptyListPattern(empty) && rejected.Name == other.Name && DistinctBindings([.. table.Scope, row.Key, other])
                && present is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                && ReadInsertion(absent, false) is { } update && ReadInsertion(initial, true) is { } create)
            {
                int insert = Label();
                int missing = Label();
                int invalid = Label();
                var at = EmitTableMatch(
                    row,
                    invalid,
                    missing,
                    retainTable: true
                );
                var checkedAt = EmitTest(at);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, insert);
                owner.EmitFrameReturn(4);
                Mark(insert);
                EmitInsert(update, false, checkedAt);
                Mark(missing);
                owner.EmitNilTest(XRegisterTag, 0, invalid);
                EmitInsert(create, true, at);
                Mark(invalid);
                EmitTaggedRegisterResult(error);
                owner.EmitFrameReturn(4);

                return true;
            }
            if (row.Choice.Clauses is not [_, { Guard: null, Patterns: [var any], Body: var failed }]
                || !IsWildcard(any) || !AttributeLiteral.TryNormalizeConstant(failed, out var fallback)
                || !AttributeLiteral.TryNormalizeConstant(absent, out var denied)
                || present is not Expr.Sequence
                {
                    Items: [Expr.Call remove, Expr.Call
                    {
                        Arguments: [
                    Expr.Variable target, Expr.Tuple { Items: [Expr.Variable key, Expr.Call change] }]
                    } put, var success]
                }
                || !MatchesVariables(remove.Arguments, table.Table, row.Key) || !MatchesVariables(change.Arguments, context.Inputs[2], list)
                || target.Name != table.Table.Name || key.Name != row.Key.Name
                || !AttributeLiteral.TryNormalizeConstant(success, out var answer)
                || new[] { remove, put, change }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int miss = Label();
            int fail = Label();
            var previous = EmitTableMatch(row, fail, retainTable: true);
            previous = EmitTest(previous);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            previous = EmitBranchCall(remove, previous);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 2);
            previous = EmitBranchCall(change, previous);
            EmitOwnedRecordHeap(3, 1);
            EmitPut(
                put,
                answer,
                2,
                previous
            );
            Mark(miss);
            owner.EmitConstant(denied, 0);
            owner.EmitFrameReturn(4);
            Mark(fail);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(4);

            return true;

            BeamSourceLocation EmitTest(BeamSourceLocation at)
            {
                SaveRequestField(1, 1, 0);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);

                return EmitBranchCall(test, at);
            }

            (Expr.Call Call, Term Result)? ReadInsertion(Expr body, bool fresh)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Call
                        {
                            Arguments: [Expr.Variable destination, Expr.Tuple
                            {
                                Items: [
                        Expr.Variable name, Expr.List { Items: [Expr.Variable item], Tail: var tail }]
                            }]
                        } call, var result]
                    }
                    || destination.Name != table.Table.Name || name.Name != row.Key.Name || item.Name != context.Inputs[2].Name
                    || !(fresh ? tail is null : tail is Expr.Variable current && current.Name == list.Name)
                    || !TryResolveOrdinaryCallTarget(call, out _) || !AttributeLiteral.TryNormalizeConstant(result, out var value))
                {
                    return null;
                }

                return (call, value);
            }

            void EmitInsert((Expr.Call Call, Term Result) operation, bool fresh, BeamSourceLocation at)
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
                owner.Op(PutList, YRegisterTag, 1);
                owner.Operand(fresh ? AtomTag : YRegisterTag, fresh ? NilAtomIndex : 0);
                owner.Operand(XRegisterTag, 0);
                EmitPut(
                    operation.Call,
                    operation.Result,
                    4,
                    at
                );
            }

            void EmitPut(
                Expr.Call write,
                Term value,
                int frame,
                BeamSourceLocation at
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, frame - 1);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(frame - 2, 0);
                EmitRangeTrim(frame, 0);
                EmitBranchCall(write, at);
                owner.EmitConstant(value, 0);
                owner.EmitFrameReturn();
            }
        }

        private bool TryEmitTableRecordInsert(FunctionDefinition function)
        {
            if (ReadLookupContext(function) is not { Inputs.Length: 2 } context || ReadTableLookup(context) is not { } table
                || context.Sequence.Items is not [_, _,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable record, Value: Expr.Tuple
                    {
                        Items: [Expr.Tuple
                        { Items: [Expr.RecordAccess { Value: Expr.Variable input, Index: > 0 } first, ..] } key, ..]
                    } value
                },
                    Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable handle, Expr.RecordAccess { Value: Expr.Variable same } check]
                    } lookup, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable found], Tail: null }], Body: var duplicate },
                    { Guard: null, Patterns: [var any], Body: Expr.Sequence { Items: [Expr.Call insert, var success] } }]
                }]
                || !DistinctBindings([.. table.Scope, record]) || !IsWildcard(any) || found.Name != record.Name
                || !MatchesVariables(key.Items.Skip(1).ToArray(), context.Fields) || input.Name != context.Inputs[1].Name
                || same.Name != input.Name || check.Index != first.Index || check.Arity != first.Arity || check.Name != first.Name
                || first.Index >= first.Arity || value.Items.Count < 2 || value.Items.Count + context.Fields.Length >= FirstReservedXRegister
                || handle.Name != table.Table.Name || !MatchesVariables(insert.Arguments, table.Table, record)
                || !AttributeLiteral.TryNormalizeConstant(duplicate, out var rejected) || !AttributeLiteral.TryNormalizeConstant(success, out var answer)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(insert, out _))
            {
                return false;
            }

            var fields = new List<int> { first.Index };
            foreach (var field in value.Items.Skip(1))
            {
                if (field is not Expr.RecordAccess { Value: Expr.Variable origin, Index: > 0 } access
                    || origin.Name != input.Name || first.Name != access.Name || first.Arity != access.Arity
                    || access.Index >= first.Arity || fields.Contains(access.Index))
                {
                    return false;
                }

                fields.Add(access.Index);
            }

            int miss = Label();
            int invalid = Label();
            var at = EmitTableLookup(table, 2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                invalid,
                YRegisterTag,
                1,
                Term.A(first.Name),
                first.Arity
            );
            EmitOwnedRecordHeap(key.Items.Count + value.Items.Count + 2, 0);
            for (int i = 0; i < fields.Count; i++)
            {
                owner.EmitTuplePart(
                    1,
                    fields[i],
                    i < 2 ? 1 - i : i,
                    YRegisterTag
                );
            }
            for (int i = 0; i < context.Fields.Length; i++)
            {
                owner.EmitTuplePart(
                    2,
                    i,
                    fields.Count + i,
                    YRegisterTag
                );
            }
            owner.EmitTupleHeader(XRegisterTag, key.Items.Count, fields.Count);
            owner.Operand(XRegisterTag, 1);
            for (int i = 0; i < context.Fields.Length; i++)
            {
                owner.Operand(XRegisterTag, fields.Count + i);
            }
            owner.EmitTupleHeader(YRegisterTag, value.Items.Count, 2);
            owner.Operand(XRegisterTag, fields.Count);
            for (int i = 1; i < fields.Count; i++)
            {
                owner.Operand(XRegisterTag, i == 1 ? 0 : i);
            }
            owner.EmitSlotKills([1]);
            ReloadOutgoingY(0, 0);
            var previous = EmitBranchCall(lookup, at);
            owner.EmitNonemptyList(0, miss);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, miss);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTypedRegister(2, TupleTypeBits, registerTag: YRegisterTag);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(3);
            Mark(miss);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(insert, previous);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn();
            Mark(invalid);
            owner.EmitArithmeticLine(first.SourceLine, ref at);
            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
