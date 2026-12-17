using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Partition the ordered alternatives by the old field. Build a
        // singleton record for an absent value, otherwise extend a field of
        // that same record. The nested tuple is borrowed and must be copied.
        private Action<int>? ReadNestedFoldGroup(
            FunctionDefinition function,
            List<FoldEntryRow> group,
            string record,
            int width,
            HashSet<Expr.Call> edges,
            HashSet<int> writers,
            bool scalar,
            out Func<Expr.RecordConstruction, bool>? accepts
        )
        {
            accepts = null;
            if (function.Arity != 3 || group.Count < 4 || group.Count % 2 != 0)
            {
                return null;
            }

            int kinds = group.Count / 2;
            int outer = -1;
            Atom? empty = null;
            string? child = null;
            int childWidth = 0;
            var rows = new List<(byte Test, Term?[]? Fields, int Index, Expr.Call Next)>();
            for (int i = 0; i < group.Count; i++)
            {
                var row = group[i];
                if (row.Clause.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: var condition,
                        Right: Expr.Call { Arguments: [Expr.Variable item] } type
                    }
                    || row.Value is null || item.Name != row.Value.Name || !owner.ResolvesErlangBif(type)
                    || type.Function is not (AutoImportNames.IsAtom or AutoImportNames.IsTuple)
                    || row.Clause.Body is not Expr.Sequence
                    {
                        Items: [
                        .., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable update, Value: Expr.RecordUpdate
                            { Value: Expr.Variable state, Fields: [{ Value: Expr.Variable member } field] } write
                        },
                        Expr.Call recur]
                    } body
                    || state.Name != row.State.Name || write.Name != record || write.Arity != width
                    || row.Extra is null || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                    || !MatchesVariables(
                        recur.Arguments,
                        row.Tail,
                        update,
                        row.Extra
                    ) || !edges.Add(recur)
                    || outer >= 0 && outer != field.Index)
                {
                    return null;
                }

                outer = field.Index;
                byte test = type.Function == AutoImportNames.IsAtom ? IsAtom : IsTuple;
                if (i < kinds)
                {
                    if (ReadFoldGuard(condition) is not { } guard || guard.Access.Index != outer
                        || !IsFoldField(
                            guard.Access,
                            row.State.Name,
                            record,
                            width
                        )
                        || empty is not null && !empty.Equals(guard.Empty)
                        || body.Items.Count != 3 || body.Items[0] is not Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable created,
                            Value: Expr.RecordConstruction { Wildcard: null } construction
                        }
                        || !row.Distinct(update, created) || member.Name != created.Name
                        || child is not null && (child != construction.Definition.Name
                            || childWidth != construction.Definition.Fields.Count + 1))
                    {
                        return null;
                    }

                    empty = guard.Empty;
                    child = construction.Definition.Name;
                    var tuple = RecordExpressions.Create(construction);
                    childWidth = tuple.Items.Count;
                    var items = new Term?[childWidth];
                    int position = -1;
                    for (int j = 0; j < childWidth; j++)
                    {
                        if (position < 0 && tuple.Items[j] is Expr.List { Items: [Expr.Variable head], Tail: null }
                            && head.Name == item.Name)
                        {
                            position = j;
                        }
                        else if (TryFoldSourceConstant(tuple.Items[j], out var literal))
                        {
                            items[j] = literal;
                        }
                        else
                        {
                            return null;
                        }
                    }

                    if (position <= 0 || rows.Any(pair => pair.Test == test))
                    {
                        return null;
                    }

                    rows.Add((test, items, position, recur));
                }
                else
                {
                    if (condition is not Expr.Call
                        {
                            Function: AutoImportNames.IsRecord, Arguments: [
                                Expr.RecordAccess access, Expr.Literal { Value: Atom tag }, Expr.Literal { Value: Integer count }]
                        } verify || !owner.ResolvesErlangBif(verify) || tag.Name != child || count.Value != childWidth
                        || !IsFoldField(
                            access,
                            row.State.Name,
                            record,
                            width
                        ) || access.Index != outer
                        || body.Items is not [
                            Expr.Match { Pattern: Erlang.Pattern.Variable nested, Value: Expr.RecordAccess read },
                            Expr.Match { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess old },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable replacement, Value: Expr.RecordUpdate
                            {
                                Value: Expr.Variable target,
                                Fields: [{ Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail } } change]
                            } updated
                        }, _, _]
                        || !row.Distinct(
                            update,
                            nested,
                            previous,
                            replacement
                        )
                        || read.Index != outer || !IsFoldField(
                            read,
                            row.State.Name,
                            record,
                            width
                        )
                        || !IsFoldField(
                            old,
                            nested.Name,
                            tag.Name,
                            childWidth
                        )
                        || updated.Name != child || updated.Arity != childWidth || target.Name != nested.Name
                        || change.Index != old.Index || head.Name != item.Name || tail.Name != previous.Name
                        || member.Name != replacement.Name || rows[i - kinds].Test != test)
                    {
                        return null;
                    }

                    rows.Add((test, null, old.Index, recur));
                }
            }

            if (empty is null || child is null || !writers.Add(outer))
            {
                return null;
            }

            accepts = seed => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[outer], out var initial)
                && empty.Equals(initial);

            return failure =>
            {
                int input = function.Arity;
                int output = scalar ? input : 0;
                int scratch = input + 2;
                int tail = scalar ? input + 1 : 0;
                int[] labels = rows.Select((_, index) => index == 0 || index == kinds ? 0 : Label()).ToArray();
                int check = Label();
                owner.EmitTuplePart(1, outer, scratch);
                owner.EmitAtomTest(
                    scratch,
                    empty.Name,
                    check,
                    AtomTypeBits | TupleTypeBits
                );
                for (int i = 0; i < rows.Count; i++)
                {
                    bool first = i < kinds;
                    int miss = i + 1 == kinds ? check : i + 1 == rows.Count ? failure : labels[i + 1];
                    if (i == kinds)
                    {
                        Mark(check);
                        owner.Op(IsTuple, LabelTag, failure);
                        owner.EmitTypedRegister(scratch, AtomTypeBits | TupleTypeBits);
                    }

                    if (i > 0 && i != kinds)
                    {
                        Mark(labels[i]);
                    }

                    var row = rows[i];
                    owner.Op(row.Test, LabelTag, miss);
                    owner.Operand(XRegisterTag, input);
                    EmitOwnedRecordHeap(width + childWidth + 2 + ConsHeapWords, first ? (scalar ? input + 1 : scratch) : scratch + 1);
                    if (!first)
                    {
                        owner.EmitTuplePart(scratch, row.Index, tail);
                    }

                    EmitBranchCons(() => owner.Operand(XRegisterTag, input), first ? null : tail, output);
                    if (row.Fields is { } fields)
                    {
                        owner.EmitTupleHeader(XRegisterTag, childWidth, output);
                        foreach (var part in fields)
                        {
                            if (part is null)
                            {
                                owner.Operand(XRegisterTag, output);
                            }
                            else
                            {
                                owner.LiteralOperand(part);
                            }
                        }
                    }
                    else
                    {
                        EmitFoldRecordSet(
                            childWidth,
                            scratch,
                            output,
                            row.Index,
                            () => owner.EmitTypedRegister(output, ConsTypeBits),
                            owned: false
                        );
                    }

                    EmitFoldRecordSet(
                        width,
                        1,
                        1,
                        outer,
                        () => owner.EmitTypedRegister(output, TupleTypeBits)
                    );
                    if (!scalar)
                    {
                        owner.MoveToX0(XRegisterTag, input + 1);
                    }

                    EmitPreparedTail(row.Next, location);
                }
            };
        }
    }
}
