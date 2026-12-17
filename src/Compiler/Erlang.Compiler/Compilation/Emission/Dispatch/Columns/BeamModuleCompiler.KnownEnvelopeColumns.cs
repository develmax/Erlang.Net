using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKnownEnvelopeColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [_, _, .., { Guard: null, Patterns: var defaults, Body: var last }]
                || !IndependentVariables(defaults) || !TryFoldSourceConstant(last, out var fallback))
            {
                return false;
            }

            Atom? filter = null;
            var groups = new SortedDictionary<int, SortedDictionary<Atom, (EventEnvelope Row, Action<int> Emit)>>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadEventEnvelope(clause) is not { Row.Guard: null } row || !(filter ??= row.Key).Equals(row.Key)
                    || ReadKnownEnvelopeColumn(row) is not { } emit)
                {
                    return false;
                }

                int width = row.Result is null ? 2 : 3;
                if (!groups.TryGetValue(width, out var selectors))
                {
                    selectors = new(Comparer<Atom>.Create(CompareAtoms));
                    groups.Add(width, selectors);
                }

                if (selectors.Count != 0 && (!selectors.Values.First().Row.Tag.Equals(row.Tag) || !selectors.Values.First().Row.Owner.Equals(row.Owner))
                    || !selectors.TryAdd(row.Selector, (row, emit)))
                {
                    return false;
                }
            }

            if (filter is null || groups.Count < 2 || groups.Values.Any(group => group.Count < 2)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, call) =>
                    call.Arguments[1] is Expr.Variable operand && caller.Clauses.Any(arm =>
                        HasUnshadowedInvocation(arm, call) && arm.Patterns.OfType<AliasPattern>().Any(alias =>
                            TryReadPatternAlias(alias, out var name, out var shape) && name.Name == operand.Name
                            && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                            && groups.TryGetValue(tuple.Items.Count, out var selected)
                            && selected.Values.First().Row.Tag.Equals(tag)))
                ))
            {
                return false;
            }

            int miss = Label();
            var widths = groups.Keys.Reverse().ToDictionary(width => width, _ => Label());
            EmitColumnComparison(0, filter, miss);
            owner.EmitKnownTupleArities(miss, groups.Keys.Select(width => (width, widths[width])).ToArray(), 1);
            foreach (var (width, selectors) in groups.Reverse())
            {
                int register = width == 2 ? 1 : 2;
                Mark(widths[width]);
                owner.EmitTuplePart(1, 1, 0);
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    selectors.Values.First().Row.Owner,
                    3
                );
                owner.EmitTuplePart(0, 1, register);
                owner.EmitTuplePart(0, 2, 0);
                var labels = selectors.Keys.Reverse().ToDictionary(key => key, _ => Label());
                owner.EmitMembershipSelect(register, miss, selectors.Keys.Select(key => ((Term)key, labels[key])));
                foreach (var (key, arm) in selectors.Reverse())
                {
                    Mark(labels[key]);
                    arm.Emit(miss);
                }
            }

            Mark(miss);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        private Action<int>? ReadKnownEnvelopeColumn(EventEnvelope row)
        {
            if (row.Row.Body is not Expr.List { Tail: null, Items: [Expr.Call { Arguments: [var first, var arguments] } display] }
                || !BindActionCall(ref display) || !TryFoldSourceConstant(first, out var format))
            {
                return null;
            }

            if (row.Argument is Erlang.Pattern.Literal count && row.Result is Erlang.Pattern.Literal or Erlang.Pattern.Variable
                && IsNilExpression(arguments))
            {
                return failure =>
                {
                    EmitColumnComparison(0, count.Value, failure);
                    if (row.Result is Erlang.Pattern.Literal exact)
                    {
                        owner.EmitTuplePart(1, 2, 0);
                        EmitColumnComparison(0, exact.Value, failure);
                    }

                    EmitFrameAllocation(0, 0);
                    owner.EmitConstant(Nil.Value, 1);
                    Write();
                };
            }

            if (row.Result is not null || row.Argument is not Erlang.Pattern.List { Tail: null } input
                || !IndependentVariables(input.Items) || arguments is not Expr.List { Tail: null, Items.Count: > 0 } values
                || values.Items.Count >= FirstReservedXRegister - 2)
            {
                return null;
            }

            var fields = input.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            var indexes = new List<int>();
            foreach (var item in values.Items)
            {
                if (item is not Expr.Variable value)
                {
                    return null;
                }

                int index = Array.FindIndex(fields, field => !IsWildcard(field) && field.Name == value.Name);
                if (index < 0 || indexes.Count > 0 && index <= indexes[^1])
                {
                    return null;
                }

                indexes.Add(index);
            }

            // Reuse a suffix already present in the input only after validating the end of the proper list.
            int kept = 0;
            while (kept < indexes.Count && indexes[^(kept + 1)] == fields.Length - kept - 1)
            {
                kept++;
            }

            int projected = indexes.Count - kept;
            if (projected == 0)
            {
                return null;
            }

            return failure =>
            {
                int cursor = 0;
                int captured = 0;
                for (int i = 0; i < fields.Length; i++)
                {
                    owner.EmitNonemptyList(cursor, failure);
                    if (captured < projected && indexes[captured] == i)
                    {
                        owner.EmitListParts(
                            cursor,
                            XRegisterTag,
                            ++captured,
                            XRegisterTag,
                            cursor
                        );
                    }
                    else
                    {
                        owner.Op(GetTail, XRegisterTag, cursor);
                        if (i == fields.Length - kept)
                        {
                            cursor = projected + 1;
                        }

                        owner.Operand(XRegisterTag, cursor);
                    }
                }

                owner.EmitNilTest(XRegisterTag, cursor, failure);
                EmitFrameAllocation(projected + 1, 0, 2 * projected);
                for (int i = projected; i > 0; i--)
                {
                    EmitFormatCons(
                        XRegisterTag,
                        i,
                        i == projected && kept == 0 ? null : XRegisterTag,
                        0,
                        i == 1 ? 1 : 0
                    );
                }

                Write();
            };

            void Write()
            {
                owner.EmitConstant(format, 0);
                EmitBranchCall(display, owner.lastEmittedLine);
                EmitOwnedRecordHeap(2, 1);
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                owner.EmitFrameReturn(0);
            }
        }
    }
}
