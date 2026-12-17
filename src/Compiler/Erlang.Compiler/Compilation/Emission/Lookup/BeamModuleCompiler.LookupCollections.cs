using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TableLookup(
            LookupContext Context,
            Erlang.Pattern.Variable Table,
            Expr.Call Resolve,
            Term Property,
            Erlang.Pattern.Variable[] Scope
        );

        private TableLookup? ReadTableLookup(LookupContext source)
        {
            if (source.Sequence.Items is not [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable table,
                    Value: Expr.Call { Arguments: [Expr.Literal property, Expr.Variable key] } resolve
                }, ..]
                || key.Name != source.Inputs[0].Name || !DistinctBindings([.. source.Bound, table])
                || !TryResolveOrdinaryCallTarget(resolve, out _))
            {
                return null;
            }

            return new(
                source,
                table,
                resolve,
                property.Value,
                [.. source.Bound, table]
            );
        }

        private BeamSourceLocation EmitTableLookup(TableLookup lookup, int save, int locals = 0)
        {
            var context = lookup.Context;
            EmitBranchFrame(context.Inputs.Length, locals);
            var at = EmitBranchCall(context.Read, location);
            ReloadOutgoingY(context.Inputs.Length + locals - 1, 1);
            SaveOutgoingX(0, save);
            owner.EmitConstant(lookup.Property, 0);

            return EmitBranchCall(lookup.Resolve, at);
        }

        private bool TryEmitLookupCollection(FunctionDefinition function)
        {
            if (ReadLookupContext(function) is not { } context)
            {
                return false;
            }
            if (context.Inputs.Length == 1 && ReadTableLookup(context) is { } query)
            {
                return TryEmitTableCollection(query);
            }
            if (context.Sequence.Items.Count != 2 || context.Inputs.Length > 2
                || ReadLookupTransaction(context) is not { } action || !IsContextCapture(context, action)
                || action.Decision.Clauses is not [_,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable rows] }],
                    Body: var body
                }] || ok.Equals(action.Abort) || !DistinctBindings([.. context.Bound, rows]))
            {
                return false;
            }

            Expr.Call? sort = null;
            Expr.Call? finish = null;
            Expr.Call helper;
            Atom tag;
            if (body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: Expr.Call map },
                    Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom result }, Expr.Call
                        { Arguments: [Expr.Call { Arguments: [Expr.Variable target] } order] } post]
                    }]
                }
                && temp.Name == target.Name && DistinctBindings([.. context.Bound, rows, temp])
                && TryResolveOrdinaryCallTarget(order, out _) && TryResolveOrdinaryCallTarget(post, out _))
            {
                tag = result;
                sort = order;
                finish = post;
                helper = map;
            }
            else if (body is Expr.Tuple { Items: [Expr.Literal { Value: Atom returned }, Expr.Call mapping] })
            {
                tag = returned;
                helper = mapping;
            }
            else
            {
                return false;
            }

            var retained = helper.Arguments.Skip(context.Inputs.Length).OfType<Expr.Variable>()
                .Select(v => v.Name).ToHashSet(StringComparer.Ordinal);
            var ordered = context.Fields.Reverse().Where(f => retained.Contains(f.Name)).ToArray();
            if (helper is not { Module: null, DynamicRemote: false } || retained.Count != ordered.Length
                || !MatchesVariables(helper.Arguments, [rows, .. context.Inputs.Skip(1), .. ordered])
                || !TryResolveOrdinaryCallTarget(helper, out _) || ordered.Length < 2)
            {
                return false;
            }

            EmitTupleLookupInputs(context, retained.Count);
            var at = EmitBranchCall(context.Read, location);
            EmitTupleLookupClosure(action.Closure, context, retained);
            at = EmitBranchCall(action.Run, at);
            var labels = EmitLookupSelection(action, ok, 2);
            int slots = helper.Arguments.Count - 1;
            int[] from = context.Inputs.Length == 1 ? [.. Enumerable.Range(0, slots)] : [slots - 1, .. Enumerable.Range(0, slots - 1)];
            foreach (int index in Enumerable.Range(0, slots).Where(i => i != 1).OrderBy(i => from[i]))
            {
                ReloadOutgoingY(from[index], index + 1);
            }
            owner.MoveToX0(XRegisterTag, 2);
            ReloadOutgoingY(from[1], 2);
            EmitRangeTrim(slots, 0);
            at = EmitBranchCall(helper, at);
            if (sort is not null && finish is not null)
            {
                at = EmitBranchCall(sort, at);
                EmitBranchCall(finish, at);
            }
            EmitTaggedRegisterResult(tag);
            owner.EmitFrameReturn();
            EmitLookupAbort(action, labels, slots);

            return true;
        }

        private bool TryEmitTableCollection(TableLookup table)
        {
            var source = table.Context;
            if (source.Sequence.Items is not [_, _, Expr.Case
                {
                    Value: Expr.Call
                    { Arguments: [Expr.Variable handle, var option] } read, Clauses: { Count: 2 or 3 } arms
                }]
                || handle.Name != table.Table.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || arms[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable rejected], Body: var other }
                || !IndependentVariables([rejected], table.Scope)
                || !AttributeLiteral.TryNormalizeConstant(other, out var fallback)
                || arms[^2] is not { Guard: var guard, Patterns: [Erlang.Pattern.Variable rows], Body: var body }
                || !DistinctBindings([.. table.Scope, rows]) || !IsUnaryBif(guard, AutoImportNames.IsList, rows))
            {
                return false;
            }

            Expr.Call? transform = null;
            Erlang.Pattern.Variable input = rows;
            if (arms.Count == 3)
            {
                if (arms[0] is not { Patterns: [var empty], Guard: null, Body: var constant } || !IsEmptyListPattern(empty)
                    || !AttributeLiteral.TryNormalizeConstant(constant, out var nil) || !nil.Equals(fallback)
                    || body is not Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call map }, var result] }
                    || !MatchesVariables(map.Arguments, rows) || !TryResolveOrdinaryCallTarget(map, out _)
                    || !DistinctBindings([.. table.Scope, rows, next]))
                {
                    return false;
                }

                transform = map;
                input = next;
                body = result;
            }

            Term? literal = null;
            if (body is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag },
                    Expr.Call { Module: null, DynamicRemote: false } helper]
                }
                || !MatchesVariables(helper.Arguments, [input, .. source.Fields.Reverse()]) || !TryResolveOrdinaryCallTarget(helper, out _)
                || !(option is Expr.Fun { SelfName: null } closure && HasClosureInputs(closure, table.Scope)
                    || AttributeLiteral.TryNormalizeConstant(option, out literal)))
            {
                return false;
            }

            int miss = Label();
            var at = EmitTableLookup(table, 0);
            if (option is Expr.Fun callback)
            {
                owner.EmitClosureAllocation(0, 1, 1);
                EmitGeneralClosure(callback, heapChecked: true, destination: 1);
            }
            else
            {
                owner.EmitConstant(literal!, 1);
            }

            at = EmitBranchCall(read, at);
            if (transform is not null)
            {
                owner.Op(ExactNotEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(AtomTag, NilAtomIndex);
                owner.EmitNonemptyList(0, miss);
                at = EmitBranchCall(transform, at);
            }
            else
            {
                owner.Op(IsList, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
            }
            for (int i = 0; i < source.Fields.Length; i++)
            {
                owner.EmitTuplePart(
                    0,
                    i,
                    source.Fields.Length - i,
                    YRegisterTag
                );
            }
            EmitRangeTrim(1, 0);
            EmitBranchCall(helper, at);
            EmitTaggedRegisterResult(tag);
            owner.EmitFrameReturn();
            Mark(miss);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
