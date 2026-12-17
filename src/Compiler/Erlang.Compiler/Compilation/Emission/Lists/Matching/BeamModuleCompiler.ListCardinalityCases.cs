using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ShortListRow(Erlang.Pattern.Variable[] Inputs, Expr Body);
        private sealed record ShortListCase(
            Expr.Match? Match,
            Atom? Tag,
            Erlang.Pattern.Variable[] Fields,
            Expr.Call Split,
            Term Seed,
            Expr.Case Choice,
            ShortListRow[] Rows
        );

        private ShortListCase? ReadShortListCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [var pattern], Guard: null, Body: var body }
            ])
            {
                return null;
            }

            Expr.Match? match = null;
            Atom? tag = null;
            Erlang.Pattern.Variable[] fields;
            if (pattern is Erlang.Pattern.Variable whole && body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable second, Erlang.Pattern.Variable last
                        ]
                        }, Value: Expr.Variable source
                    } project, var expression
                ]
                } && source.Name == whole.Name && DistinctBindings(whole, second, last))
            {
                match = project;
                tag = key;
                fields = [whole, second, last];
                body = expression;
            }
            else if (!ReadListFields(pattern, out fields))
            {
                return null;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable payload, var seed] } split,
                    Clauses.Count: 2 or 3
                } choice
                || payload.Name != fields[2].Name || !BindActionCall(ref split) || !TryFoldSourceConstant(seed, out var initial))
            {
                return null;
            }

            List<ShortListRow> rows = [];
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.List { Items: var items, Tail: null }] }
                    || items.Count < 1 || items.Count > choice.Clauses.Count || rows.Any(r => r.Inputs.Length == items.Count)
                    || !IndependentVariables(items, fields) || items.Any(IsWildcard))
                {
                    return null;
                }

                rows.Add(new ShortListRow(items.Cast<Erlang.Pattern.Variable>().ToArray(), row.Body));
            }

            return new ShortListCase(
                match,
                tag,
                fields,
                split,
                initial,
                choice,
                rows.OrderBy(row => row.Inputs.Length).ToArray()
            );
        }

        private sealed record ShortListProduct(
            Term Tag,
            Expr.Call First,
            Expr.Call? Second,
            Term? Default
        );

        private ShortListProduct? ReadShortListProduct(ShortListRow row)
        {
            if ((row.Body is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : row.Body)
                    is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Call first, var rest] }
                || !HasOrdinaryClosedTryTarget(first) || !MatchesVariables(first.Arguments, row.Inputs[0]))
            {
                return null;
            }

            if (row.Inputs.Length == 1)
            {
                return TryFoldSourceConstant(rest, out var fallback)
                    ? new ShortListProduct(
                        tag.Value,
                        first,
                        null,
                        fallback
                    )
                    : null;
            }

            if (row.Body is Expr.RecordConstruction creation && (creation.Fields is not [var left, var right]
                || !ReferenceEquals(left.Value, first) || !ReferenceEquals(right.Value, rest)))
            {
                return null;
            }

            return rest is Expr.Call second && HasOrdinaryClosedTryTarget(second) && MatchesVariables(second.Arguments, row.Inputs[1])
                ? new ShortListProduct(
                    tag.Value,
                    first,
                    second,
                    null
                )
                : null;
        }

        private bool TryEmitListCardinalityCases(FunctionDefinition function, int failure)
        {
            if (ReadShortListCase(function) is not { } plan)
            {
                return false;
            }

            if (plan.Rows.Length == 3)
            {
                return plan.Match is null && TryEmitThreeListRows(plan, failure);
            }

            if (ReadShortListProduct(plan.Rows[0]) is not { } one || ReadShortListProduct(plan.Rows[1]) is not { } pair)
            {
                return false;
            }

            int single = Label();
            int invalid = Label();
            int mismatch = plan.Match is null ? failure : Label();
            if (plan.Tag is { } tag)
            {
                EmitProjectionTest(IsTaggedTuple, 0, mismatch);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(tag);
            }
            else
            {
                owner.EmitTupleCheck(0, 3, mismatch);
            }

            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitConstant(plan.Seed, 1);
            var at = EmitBranchCall(plan.Split, location);
            EmitProjectList(
                0,
                1,
                2,
                invalid
            );
            owner.EmitNonemptyList(2, single);
            owner.EmitListParts(
                2,
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            at = EmitProduct(pair, at);
            Mark(single);
            EmitProduct(one, at);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));
            if (plan.Match is { } match)
            {
                Mark(mismatch);
                owner.EmitLine(match.SourceLine == 0 ? location : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            BeamSourceLocation EmitProduct(ShortListProduct product, BeamSourceLocation previous)
            {
                EmitProjectionTest(IsNil, 2, invalid);
                owner.MoveToX0(XRegisterTag, 1);
                var current = EmitBranchCall(product.First, previous);
                if (product.Second is { } second)
                {
                    owner.Op(Swap, YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    current = EmitBranchCall(second, current);
                }

                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(product.Tag);
                if (product.Second is not null)
                {
                    owner.Operand(YRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
                if (product.Default is { } fallback)
                {
                    owner.LiteralOperand(fallback);
                }

                owner.EmitFrameReturn(1);

                return current;
            }
        }

        private sealed record SegmentCheck(Term First, Term Second, BoundRejection Failure);
        private sealed record MappedPrefix(
            MappedListItem First,
            MappedListItem? Second,
            SegmentCheck? Check,
            Term? Flag
        );

        private SegmentCheck? ReadSegmentCheck(Expr expression, Erlang.Pattern.Variable[] live, Erlang.Pattern.Variable[] source)
        {
            Expr input;
            Expr.Match match;
            Expr test;
            if (expression is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable temporary, Value: var tuple },
                    Expr.Sequence { Items: [Expr.Match { Value: Expr.Variable selected } binding, var branch] }
                ]
                } && selected.Name == temporary.Name && DistinctBindings([.. live, temporary]))
            {
                live = [.. live, temporary];
                input = tuple;
                match = binding;
                test = branch;
            }
            else if (expression is Expr.Sequence { Items: [Expr.Match direct, var body] })
            {
                input = direct.Value;
                match = direct;
                test = body;
            }
            else
            {
                return null;
            }

            if (input is not Expr.Tuple constructed || !MatchesVariables(constructed.Items, source)
                || !ReadListFields(match.Pattern, out var bound) || !DistinctBindings([.. live, .. bound])
                || test is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var first, Right: var second },
                        Body: Expr.Literal
                    },
                    { Guard: var fallback, Body: var reject }
                ]
                }
                || !IsDefaultGuard(fallback) || ReadConstantComparison(first, bound[2].Name) is not { } a
                || ReadConstantComparison(second, bound[2].Name) is not { } b
                || ReadSplitFailure(reject, bound[1], bound[2]) is not { } error || !NeverReturns(error.Target, []))
            {
                return null;
            }

            return new SegmentCheck(a, b, error);
        }

        private MappedPrefix? ReadMappedPrefix(ShortListRow row, Erlang.Pattern.Variable[] fields)
        {
            List<Erlang.Pattern.Variable> reserved = [.. fields, .. row.Inputs];
            if (row.Inputs.Length > 1 && row.Body is Expr.Sequence bindings)
            {
                reserved.AddRange(bindings.Items.OfType<Expr.Match>().Select(m => m.Pattern).OfType<Erlang.Pattern.Variable>());
            }

            if (row.Inputs.Length == 1)
            {
                return Read(row.Body, row.Inputs[0]) is { } item ? new MappedPrefix(
                    item,
                    null,
                    null,
                    null
                ) : null;
            }

            if (row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable x, Value: var first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable y, Value: var second }, .., Expr.Tuple output
                ]
                } sequence || sequence.Items.Count != row.Inputs.Length + 1 || output.Items.Count != row.Inputs.Length
                || !DistinctBindings([.. fields, .. row.Inputs, x, y]) || !MatchesVariables(output.Items.Take(2).ToArray(), x, y)
                || Read(first, row.Inputs[0]) is not { } a || Read(second, row.Inputs[1]) is not { } b)
            {
                return null;
            }

            if (row.Inputs.Length == 2)
            {
                return new MappedPrefix(
                    a,
                    b,
                    null,
                    null
                );
            }

            if (ReadSegmentCheck(sequence.Items[2], reserved.ToArray(), [fields[0], fields[1], row.Inputs[2]])
                    is not { } check || !TryFoldSourceConstant(output.Items[2], out var flag))
            {
                return null;
            }

            return new MappedPrefix(
                a,
                b,
                check,
                flag
            );

            MappedListItem? Read(Expr expression, Erlang.Pattern.Variable value)
            {
                if (expression is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable temporary, Value: Expr.Tuple product },
                        Expr.Call { Arguments: [Expr.Variable current, var a, var b] } target
                    ]
                    } && current.Name == temporary.Name && !IsWildcard(temporary)
                    && !reserved.Any(v => v.Name == temporary.Name))
                {
                    reserved.Add(temporary);
                    expression = target with
                    {
                        Arguments = [product, a, b]
                    };
                }

                return expression is Expr.Call { Arguments: [Expr.Tuple tuple, var low, var high] } call
                    && MatchesVariables(
                        tuple.Items,
                        fields[0],
                        fields[1],
                        value
                    ) && HasOrdinaryClosedTryTarget(call)
                    && TryFoldSourceConstant(low, out var start) && TryFoldSourceConstant(high, out var end)
                        ? new MappedListItem(call, start, end)
                        : null;
            }
        }

        private bool TryEmitThreeListRows(ShortListCase plan, int failure)
        {
            if (ReadMappedPrefix(plan.Rows[0], plan.Fields) is not { } single
                || ReadMappedPrefix(plan.Rows[1], plan.Fields) is not { } pair
                || ReadMappedPrefix(plan.Rows[2], plan.Fields) is not { Check: { } check } triple)
            {
                return false;
            }

            int good = Label();
            int rejected = Label();
            int two = Label();
            int one = Label();
            int invalid = Label();
            owner.EmitTupleCheck(0, 3, failure);
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(0, 3);
            owner.EmitTuplePart(0, 2, 0);
            owner.EmitConstant(plan.Seed, 1);
            var at = EmitBranchCall(plan.Split, location);
            owner.EmitNonemptyList(0, invalid);
            EmitSavedTuplePart(
                3,
                0,
                YRegisterTag,
                2
            );
            EmitSavedTuplePart(
                3,
                1,
                YRegisterTag,
                3
            );
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, one);
            owner.EmitListParts(
                2,
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, two);
            owner.EmitListParts(
                2,
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            EmitPair(triple);
            owner.Op(ExactNotEqualTest, LabelTag, good);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(check.First);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(check.Second);
            Mark(good);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(triple.Flag!);
            owner.EmitFrameReturn(4);
            Mark(rejected);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(check.Failure.Reason);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(check.Failure.Target, 4, location);
            Mark(two);
            EmitPair(pair);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(one);
            Prepare(single.First);
            EmitProtectedProjectionTail(single.First.Call, 4, location);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;

            void Prepare(MappedListItem first)
            {
                EmitProjectionTest(IsNil, 2, invalid);
                EmitOwnedRecordHeap(4, 2);
                owner.EmitTagMatchTuple(
                    0,
                    (YRegisterTag, 2),
                    (YRegisterTag, 3),
                    (XRegisterTag, 1)
                );
                owner.EmitConstant(first.Second, 2);
                owner.EmitConstant(first.First, 1);
            }

            void EmitPair(MappedPrefix row)
            {
                Prepare(row.First);
                var previous = EmitBranchCall(row.First.Call, at);
                var second = row.Second!;
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTagMatchTuple(
                    1,
                    (YRegisterTag, 2),
                    (YRegisterTag, 3),
                    (YRegisterTag, 1)
                );
                SaveOutgoingX(0, row.Check is null ? 3 : 2);
                owner.EmitConstant(second.Second, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(second.First, 1);
                if (row.Check is null)
                {
                    EmitRangeTrim(3, 1);
                }
                else
                {
                    owner.InitStackSlot(1);
                }

                EmitBranchCall(second.Call, previous);
            }
        }
    }
}
