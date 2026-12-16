using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TableMatch(
            TableLookup Lookup,
            Erlang.Pattern.Variable Key,
            Expr.Call Probe,
            bool Direct,
            Expr.Case Choice,
            Erlang.Pattern.Variable[] Columns,
            Erlang.Pattern.Variable[] Scope,
            Expr Body
        );

        private TableMatch? ReadTableMatch(TableLookup lookup)
        {
            var source = lookup.Context;
            if (source.Inputs.Length is not (2 or 3) || source.Sequence.Items is not [_, _,
                    Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple tuple },
                    Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable table, Expr.Variable input] } probe, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Tail: null,
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable stored, ..] } row]
                        }], Body: var body
                    }, ..]
                } choice]
                || !MatchesVariables(tuple.Items, [source.Inputs[1], .. source.Fields])
                || !DistinctBindings([.. lookup.Scope, key]) || !IndependentVariables(row.Items.Skip(1), [.. lookup.Scope, key])
                || stored.Name != key.Name || table.Name != lookup.Table.Name || !TryResolveOrdinaryCallTarget(probe, out _)
                || input.Name != key.Name && input.Name != source.Inputs[1].Name)
            {
                return null;
            }

            var columns = row.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();

            return new(
                lookup,
                key,
                probe,
                input.Name == source.Inputs[1].Name,
                choice,
                columns,
                [.. lookup.Scope, key, .. columns.Where(c => !IsWildcard(c))],
                body
            );
        }

        private BeamSourceLocation EmitTableMatch(
            TableMatch match,
            int fail,
            int? empty = null,
            bool retainTable = false,
            bool retainName = false,
            bool retainInput = false
        )
        {
            var source = match.Lookup.Context;
            int size = retainInput || source.Inputs.Length == 3 ? 4 : 2;
            int key = retainInput ? 1 : size - 1;
            int name = size - 2;
            int stored = key - 1;
            BeamSourceLocation at;
            if (retainInput)
            {
                EmitBranchFrame(2, 2);
                at = EmitBranchCall(source.Read, location);
                SaveOutgoingX(0, key);
                ReloadOutgoingY(3, 1);
                owner.EmitConstant(match.Lookup.Property, 0);
                at = EmitBranchCall(match.Lookup.Resolve, at);
            }
            else
            {
                at = EmitTableLookup(match.Lookup, key, size - source.Inputs.Length);
            }

            EmitOwnedRecordHeap(source.Fields.Length + 2, 1);
            for (int i = 0; i < source.Fields.Length; i++)
            {
                owner.EmitTuplePart(
                    key,
                    i,
                    i + 1,
                    YRegisterTag
                );
            }
            owner.EmitTupleHeader(YRegisterTag, source.Fields.Length + 1, key);
            owner.Operand(YRegisterTag, name);
            for (int i = 0; i < source.Fields.Length; i++)
            {
                owner.Operand(XRegisterTag, i + 1);
            }

            if (match.Direct)
            {
                ReloadOutgoingY(name, 1);
            }
            if (retainTable)
            {
                SaveOutgoingX(0, stored);
            }
            if (!match.Direct)
            {
                ReloadOutgoingY(key, 1);
            }
            if (!retainTable && !retainName)
            {
                owner.EmitSlotKills([name]);
            }

            at = EmitBranchCall(match.Probe, at);
            int tail = empty.HasValue ? 2 : 0;
            owner.EmitNonemptyList(0, empty ?? fail);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                tail
            );
            EmitTupleArityGuard(1, match.Columns.Length + 1, fail);
            owner.EmitNilTest(XRegisterTag, tail, fail);
            owner.EmitTuplePart(1, 0, tail);
            owner.Op(ExactEqualTest, LabelTag, fail);
            owner.Operand(XRegisterTag, tail);
            owner.EmitTypedRegister(key, TupleTypeBits, registerTag: YRegisterTag);

            return at;
        }

        private bool TryEmitTableMatch(FunctionDefinition function)
        {
            if (ReadLookupContext(function) is not { Inputs.Length: 2 } context
                || ReadTableLookup(context) is not { } table || ReadTableMatch(table) is not { } match
                || match.Choice.Clauses is not [_, { Guard: null, Patterns: [var any], Body: var rejected }]
                || !IsWildcard(any) || !AttributeLiteral.TryNormalizeConstant(rejected, out var fallback))
            {
                return false;
            }

            if (match.Body is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var value] })
            {
                Expr.Tuple? result = value switch
                {
                    Expr.RecordConstruction { Wildcard: null } construction => RecordExpressions.Create(construction),
                    Expr.Tuple direct => direct,
                    _ => null
                };
                if (match.Columns.Length == 0 || match.Columns.Any(c => IsWildcard(c))
                    || match.Columns.Length + 1 >= FirstReservedXRegister)
                {
                    return false;
                }

                Term? recordTag = null;
                if (result is { Items: [Expr.Literal kind, ..] }
                    && MatchesVariables(result.Items.Skip(1).ToArray(), [context.Inputs[1], .. match.Columns]))
                {
                    recordTag = kind.Value;
                }
                else if (match.Columns.Length != 1 || value is not Expr.Variable field || field.Name != match.Columns[0].Name)
                {
                    return false;
                }

                int miss = Label();
                EmitTableMatch(match, miss, retainName: recordTag is not null);
                EmitOwnedRecordHeap(3 + (recordTag is null ? 0 : match.Columns.Length + 3), 2);
                int[] registers = new int[match.Columns.Length];
                for (int i = 0; i < registers.Length; i++)
                {
                    registers[i] = i == 0 ? 0 : i == registers.Length - 1 ? 1 : i + 1;
                    owner.EmitTuplePart(1, i + 1, registers[i]);
                }
                if (recordTag is not null)
                {
                    owner.EmitTupleHeader(XRegisterTag, registers.Length + 2);
                    owner.LiteralOperand(recordTag);
                    owner.Operand(YRegisterTag, 0);
                    foreach (int index in registers)
                    {
                        owner.Operand(XRegisterTag, index);
                    }
                }
                EmitLookupTag(tag, 0);
                owner.EmitFrameReturn(2);
                Mark(miss);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (match.Body is not Expr.Sequence { Items: [Expr.Call effect, .., var answer] } actions
                || !MatchesVariables(effect.Arguments, table.Table, match.Key) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !AttributeLiteral.TryNormalizeConstant(answer, out var constant))
            {
                return false;
            }

            if (actions.Items.Count == 2)
            {
                int miss = Label();
                var at = EmitTableMatch(match, miss, retainTable: true);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(2, 0);
                EmitBranchCall(effect, at);
                owner.EmitConstant(constant, 0);
                owner.EmitFrameReturn();
                Mark(miss);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            if (actions.Items is not [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom expected }, Erlang.Pattern.Variable rows]
                    },
                    Value: Expr.Call { Module: null, DynamicRemote: false } fetch
                },
                    Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable arg] } consume, _]
                || !DistinctBindings([.. match.Scope, rows]) || arg.Name != rows.Name || !MatchesVariables(fetch.Arguments, context.Inputs[0])
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || !HasClosureInputs(callback, [.. match.Scope, rows], context.Inputs)
                || !localFunctions.TryGetValue((fetch.Function, 1), out var producer) || owner.IsDeclaredNative((fetch.Function, 1))
                || !producer.Clauses.All(row => SameTag(row.Body, expected)))
            {
                return false;
            }

            int fail = Label();
            var previous = EmitTableMatch(
                match,
                fail,
                retainTable: true,
                retainInput: true
            );
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 2);
            previous = EmitBranchCall(effect, previous);
            ReloadOutgoingY(1, 0);
            previous = EmitBranchCall(fetch, previous);
            owner.EmitClosureAllocation(2, 1, 1);
            var order = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [context.Inputs[0].Name] = 0, [context.Inputs[1].Name] = 1 };
            variables.Add(context.Inputs[0].Name, 1);
            variables.Add(context.Inputs[1].Name, 0);
            EmitGeneralClosure(callback, heapChecked: true, destination: 1);
            variables.Remove(context.Inputs[0].Name);
            variables.Remove(context.Inputs[1].Name);
            entryCaptureOrder = order;
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(2, 0);
            EmitBranchCall(consume, previous);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn();
            Mark(fail);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(4);

            return true;

            static bool SameTag(Expr body, Atom tag) => body switch
            {
                Expr.Tuple { Items: [Expr.Literal first, _] } => tag.Equals(first.Value),
                Expr.Literal { Value: TupleTerm { Items: [var item, _] } } => tag.Equals(item),
                Expr.Sequence sequence => SameTag(sequence.Items[^1], tag),
                Expr.Case choice => choice.Clauses.All(row => SameTag(row.Body, tag)),
                _ => false
            };
        }
    }
}
