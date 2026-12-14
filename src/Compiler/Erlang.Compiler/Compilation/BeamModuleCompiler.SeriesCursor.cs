using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove that every element is either a tagged pair, or a four-tuple
        // whose first field is a list. Keep value provenance across recovery
        // calls, and only follow a retry once (no coinductive retry proof).
        private bool HasProjectedSeriesElements(ProductEffects effects)
        {
            var source = effects.Source;
            if (!HasOrdinaryClosedTryTarget(source.Read)
                || ReadAcquiredProduct(localFunctions[(source.Read.Function, source.Read.Arguments.Count)]) is not { } plan
                || !Prove(plan))
            {
                return false;
            }
            if (plan.Recovery is not { } recovery)
            {
                return true;
            }

            return recovery.Constant is TupleTerm { Items: [Atom tag, Nil] } && tag.Equals(source.Tag)
                && HasOrdinaryClosedTryTarget(recovery.Resume)
                && ReadAcquiredProduct(localFunctions[(recovery.Resume.Function, 1)]) is { Recovery: null } retry
                && Prove(retry);

            bool Prove(AcquiredProduct product)
            {
                if (!product.Result.Equals(source.Tag) || product.Failure.Equals(source.Tag)
                    || !HasOrdinaryClosedTryTarget(product.Use))
                {
                    return false;
                }

                var target = localFunctions[(product.Use.Function, 3)];
                var series = ReadProtectedSeries(target)?.Series ?? ReadFlaggedSeries(target)?.Series;

                return series?.First is { Module: ErlangModuleNames.Module, Function: AutoImportNames.AtomToList };
            }
        }

        private long? ReadSeriesCursorFloor(FunctionDefinition function, Expr.Call[] loop)
        {
            long? floor = null;
            if (!HasOnlyLocalCalls(function, function.Arity, Accept))
            {
                return null;
            }

            return floor;

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                if (caller.Name == function.Name && caller.Arity == function.Arity)
                {
                    return loop.Any(edge => ReferenceEquals(edge, call));
                }
                if (caller.Clauses is not [{ Guard: null, Patterns: [_, _, _, Erlang.Pattern.Variable list], Body: Expr.Call entry } row]
                    || !ReferenceEquals(entry, call) || !HasUnconditionalParameters(row) || IsWildcard(list)
                    || call.Arguments is not [_, _, _, _, Expr.Literal { Value: Integer start }, Expr.Variable series, _, Expr.Literal { Value: Atom }]
                    || series.Name != list.Name || start.Value < 0 || start.Value > long.MaxValue
                    || !HasOnlyLocalCalls(
                        caller,
                        4,
                        (parent, supply) =>
                        ReadProductEffects(parent) is { } effects && ReferenceEquals(supply, effects.Body) && HasProjectedSeriesElements(effects)
                    ))
                {
                    return false;
                }
                floor = Math.Min(floor ?? long.MaxValue, (long)start.Value);

                return true;
            }
        }

        private sealed record SeriesCursorRow(
            Erlang.Pattern.Variable Source,
            Erlang.Pattern.Variable Target,
            Erlang.Pattern.Variable Format,
            Atom Tag,
            Erlang.Pattern.Variable Value,
            Erlang.Pattern.Variable Index,
            Erlang.Pattern List,
            Erlang.Pattern.Variable Flag,
            Erlang.Pattern Pending,
            Expr[] Actions,
            Expr.Call Next,
            Expr Item,
            Expr Position,
            Term Mode,
            Expr Update
        );

        private SeriesCursorRow? ReadSeriesCursorRow(FunctionDefinition function, Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable source, Erlang.Pattern.Variable target, Erlang.Pattern.Variable format,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] },
                        Erlang.Pattern.Variable index, var list, Erlang.Pattern.Variable flag, var pending
                    ]
                }
                || !DistinctBindings(
                    source,
                    target,
                    format,
                    value,
                    index,
                    flag
                ))
            {
                return null;
            }

            Expr[] actions = row.Body is Expr.Sequence sequence ? sequence.Items.ToArray() : [row.Body];
            if (actions is not [.., Expr.Call
                {
                    Arguments: [
                        Expr.Variable a, Expr.Variable b, Expr.Variable c, var item, var position, Expr.Variable d, var mode, var update
                    ]
                } next] || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name
                || source.Name != a.Name || target.Name != b.Name || format.Name != c.Name
                || (list is Erlang.Pattern.List { Items.Count: 1, Tail: { } tail } ? tail : list) is not Erlang.Pattern.Variable rest
                || IsWildcard(rest) || rest.Name != d.Name || !TryFoldSourceConstant(mode, out var setting))
            {
                return null;
            }

            return new(
                source,
                target,
                format,
                tag,
                value,
                index,
                list,
                flag,
                pending,
                actions[..^1],
                next,
                item,
                position,
                setting,
                update
            );
        }

        private static HashSet<string> SeriesBindings(SeriesCursorRow row) =>
            new([row.Source.Name, row.Target.Name, row.Format.Name, row.Value.Name, row.Index.Name, row.Flag.Name], StringComparer.Ordinal);

        private static bool RetainsSeriesItem(SeriesCursorRow row) =>
            row.Item is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable member] }
                && tag.Equals(row.Tag) && member.Name == row.Value.Name
                && row.Position is Expr.Variable current && current.Name == row.Index.Name;

        private sealed record SeriesAnnotation(
            SeriesCursorRow Row,
            Expr.Binary Append,
            Term Suffix,
            EntryCall[]? Convert,
            Expr.Call Combine,
            Term Argument,
            Expr.Call Format,
            DeferredListAssembly List,
            RequiredEffect Output,
            Atom? Reset
        );

        private SeriesAnnotation? ReadSeriesAnnotation(SeriesCursorRow row, bool consumes)
        {
            var names = SeriesBindings(row);
            if (!RetainsSeriesItem(row) || row.Actions is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable temporary,
                    Value: Expr.Call
                    {
                        Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable key, Right: var suffix } append,
                            var other
                        ]
                    } combine
                },
                var output
            ] || !TryResolveOrdinaryCallTarget(combine, out var target) || !TryFoldSourceConstant(other, out var argument)
                || !BindOnce(names, temporary)
                || ReadRequiredEffect(output) is not { Call.Arguments: [Expr.Variable destination, Expr.List expression] } effect
                || destination.Name != row.Target.Name)
            {
                return null;
            }

            Expr.Call? format = null;
            if (ReadDeferredCells(expression, ReadMember) is not { } list || format is null)
            {
                return null;
            }

            EntryCall[]? chain = null;
            Atom? reset = null;
            if (consumes)
            {
                if (row.List is not Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable equal, Erlang.Pattern.Variable last
                        ]
                        }],
                        Tail: Erlang.Pattern.Variable rest
                    } || row.Pending is not Erlang.Pattern.Variable discard
                    || !BindOnce(
                        names,
                        first,
                        second,
                        last,
                        rest,
                        discard
                    )
                    || first.Name != key.Name || equal.Name != row.Index.Name
                    || row.Update is not Expr.Tuple result || !MatchesVariables(result.Items, first, last)
                    || suffix is not Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: var conversion }
                    || ReadProjectionChain(conversion, second.Name) is not { Length: > 0 } calls)
                {
                    return null;
                }
                chain = calls;
                suffix = prefix;
            }
            else
            {
                if (row.List is not Erlang.Pattern.Variable all
                    || row.Pending is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable field, Erlang.Pattern.Variable equal] }
                    || !BindOnce(names, all, field) || key.Name != field.Name || equal.Name != row.Index.Name
                    || row.Update is not Expr.Literal { Value: Atom atom })
                {
                    return null;
                }
                reset = atom;
            }
            if (!TryFoldSourceConstant(suffix, out var literal) || consumes && literal is not Cons { Tail: Nil })
            {
                return null;
            }

            return new(
                row,
                append,
                literal,
                chain,
                combine with { Module = target },
                argument,
                format,
                list,
                effect,
                reset
            );

            DeferredCell? ReadMember(Expr member)
            {
                if (format is not null || member is not Expr.Call call || !MatchesVariables(call.Arguments, temporary, row.Format)
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }
                format = call with { Module = module };

                return new(XRegisterTag, 0);
            }
        }

        private sealed record SeriesAdvance(
            SeriesCursorRow Row,
            EntryCall[] Number,
            Expr.Call Convert,
            DeferredListAssembly List,
            RequiredEffect Output,
            Expr.Call Acquire,
            Expr.Binary Step,
            Integer Increment
        );

        private SeriesAdvance? ReadSeriesAdvance(SeriesCursorRow row)
        {
            var names = SeriesBindings(row);
            if (row.List is not Erlang.Pattern.Variable events || row.Pending is not Erlang.Pattern.Variable saved
                || row.Update is not Expr.Variable use || use.Name != saved.Name
                || row.Actions is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable prefix, Value: var number },
                    Expr.Match { Pattern: Erlang.Pattern.Variable body, Value: Expr.Call convert },
                    var output
                ]
                || !BindOnce(
                    names,
                    events,
                    saved,
                    prefix,
                    body
                )
                || ReadProjectionChain(number, row.Index.Name) is not { Length: > 0 } chain
                || !MatchesVariables(convert.Arguments, row.Value, row.Flag)
                || !TryResolveOrdinaryCallTarget(convert, out var mapping)
                || ReadRequiredEffect(output) is not { Call.Arguments: [Expr.Variable to, Expr.List list] } effect
                || to.Name != row.Target.Name
                || ReadDeferredCells(list, e => e is not Expr.Variable v ? null
                    : v.Name == prefix.Name ? new(YRegisterTag, 3) : v.Name == body.Name ? new(XRegisterTag, 0) : null) is not { } cells
                || row.Item is not Expr.Call get || !MatchesVariables(get.Arguments, row.Source)
                || !TryResolveOrdinaryCallTarget(get, out var source)
                || row.Position is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable previous, Right: Expr.Literal { Value: Integer increment }
                } step || previous.Name != row.Index.Name || increment.Value <= 0)
            {
                return null;
            }

            return new(
                row,
                chain,
                convert with { Module = mapping },
                cells,
                effect,
                get with { Module = source },
                step,
                increment
            );
        }

        private void EmitSeriesAnnotation(SeriesAnnotation annotation, List<Action> failures)
        {
            bool consume = annotation.Convert is not null;
            int slots = consume ? 8 : 6;
            var at = location;
            if (annotation.Convert is { } chain)
            {
                EmitGeneralFrame(10, 7, slots);
                SaveOutgoingX(8, 1);
                SaveOutgoingX(9, 2);
                for (int i = 4; i >= 0; i--)
                {
                    SaveOutgoingX(i, 7 - i);
                }

                owner.EmitTuplePart(8, 1, 0);
                at = EmitProjectionChain(chain, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.LiteralOperand(((Cons)annotation.Suffix).Head), 0, 1);
                EmitSavedProductField(1, 0, 0);
                ReloadOutgoingY(0, 0);
            }
            else
            {
                EmitFrameAllocation(8, slots);
                for (int i = 5; i >= 0; i--)
                {
                    SaveOutgoingX(i, 5 - i);
                }
                owner.EmitTuplePart(7, 0, 0);
                owner.EmitConstant(annotation.Suffix, 1);
            }

            owner.EmitArithmeticLine(annotation.Append.SourceLine, ref at);
            EmitAppend();
            owner.EmitConstant(annotation.Argument, 1);
            at = EmitBranchCall(annotation.Combine, at);
            ReloadOutgoingY(slots - 3, 1);
            at = EmitBranchCall(annotation.Format, at);
            EmitDeferredCells(annotation.List, 1);
            ReloadOutgoingY(slots - 2, 0);
            at = EmitRequiredEffect(annotation.Output, at, failures);
            if (consume)
            {
                EmitOwnedRecordHeap(3, 0);
                EmitSavedRecordField(1, 3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 7);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            for (int i = 5; i >= 2; i--)
            {
                ReloadOutgoingY(slots - 1 - i, i);
            }
            if (consume)
            {
                ReloadOutgoingY(slots - 2, 1);
                owner.EmitConstant(annotation.Row.Mode, 6);
            }
            else
            {
                owner.EmitConstant(annotation.Row.Mode, 6);
                ReloadOutgoingY(slots - 2, 1);
                owner.EmitConstant(annotation.Reset!, 7);
            }
            ReloadOutgoingY(slots - 1, 0);
            EmitPreparedFrameTail(new EntryCall(
                annotation.Row.Next,
                null,
                [],
                []
            ), at, slots);
        }

        private void EmitSeriesAdvance(SeriesAdvance advance, long floor, List<Action> failures)
        {
            EmitBranchFrame(8, 0);
            owner.MoveToX0(XRegisterTag, 4);
            var at = EmitProjectionChain(advance.Number);
            EmitSavedRecordField(4, 1, 1);
            SaveOutgoingX(0, 4);
            ReloadOutgoingY(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 7);
            at = EmitBranchCall(advance.Convert, at);
            EmitDeferredCells(advance.List, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(1, 6);
            ReloadOutgoingY(4, 0);
            at = EmitRequiredEffect(advance.Output, at, failures);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(advance.Acquire, at);
            EmitAccumulatorOperation(
                advance.Step,
                1,
                () =>
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    lower: floor,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(advance.Increment);
            },
                4,
                ref at
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(0, 5);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(advance.Row.Mode, 6);
            ReloadOutgoingY(2, 7);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 0);
            EmitPreparedFrameTail(new EntryCall(
                advance.Row.Next,
                null,
                [],
                []
            ), at, 6);
        }

        private bool TryEmitSeriesCursor(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                var end, var begin, var marked, var line,
                {
                    Guard: null, Patterns: [_, _, _, Erlang.Pattern.Literal { Value: Atom done }, Erlang.Pattern.Variable count, _, _, _],
                    Body: Expr.Variable returned
                } finish
            ] || returned.Name != count.Name || IsWildcard(count)
                || !IndependentVariables(finish.Patterns.Where((_, i) => i != 3))
                || ReadSeriesCursorRow(function, end) is not { } stop
                || ReadSeriesCursorRow(function, begin) is not { } start
                || ReadSeriesCursorRow(function, marked) is not
                {
                    Actions.Length: 0, List: Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable index] }],
                        Tail: Erlang.Pattern.Variable tail
                    },
                    Pending: Erlang.Pattern.Variable pending, Update: Expr.Variable same
                } skip || !BindOnce(SeriesBindings(skip), tail, pending) || same.Name != pending.Name
                || index.Name != skip.Index.Name || !RetainsSeriesItem(skip)
                || ReadSeriesCursorRow(function, line) is not { } next
                || !stop.Tag.Equals(start.Tag) || !stop.Tag.Equals(skip.Tag) || !stop.Tag.Equals(next.Tag)
                || ReadSeriesAnnotation(stop, false) is not { } close || ReadSeriesAnnotation(start, true) is not { } open
                || ReadSeriesAdvance(next) is not { } advance
                || ReadSeriesCursorFloor(function, [stop.Next, start.Next, skip.Next, next.Next]) is not { } floor)
            {
                return false;
            }

            var failures = new List<Action>();
            int inspect = Label();
            int consume = Label();
            int drop = Label();
            int step = Label();
            int exit = Label();
            owner.Op(IsTuple, LabelTag, exit);
            owner.Operand(XRegisterTag, 3);
            EmitProvenTupleTag(
                3,
                stop.Tag,
                2,
                failure
            );
            owner.Op(IsTuple, LabelTag, inspect);
            owner.EmitTypedRegister(7, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(7, 1, 8);
            SameIndex(8, inspect);
            EmitSeriesAnnotation(close, failures);

            Mark(inspect);
            owner.EmitNonemptyList(5, step);
            owner.EmitListParts(
                5,
                XRegisterTag,
                8,
                XRegisterTag,
                9
            );
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(8, TupleTypeBits);
            owner.Operand(LabelTag, step);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, drop);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(LabelTag, consume);

            Mark(consume);
            owner.EmitTuplePart(8, 2, 10);
            SameIndex(10, step);
            EmitSeriesAnnotation(open, failures);

            Mark(drop);
            owner.EmitTuplePart(8, 0, 10);
            owner.Op(ExactEqualTest, LabelTag, step);
            owner.EmitTypedRegister(10, AtomTypeBits | ProperListTypeBits);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(8, 1, 8);
            SameIndex(8, step);
            owner.EmitConstant(skip.Mode, 6);
            owner.MoveRegister(
                XRegisterTag,
                9,
                XRegisterTag,
                5
            );
            EmitRegisterTailTarget(skip.Next, function.Arity);

            Mark(step);
            EmitSeriesAdvance(advance, floor, failures);
            Mark(exit);
            owner.EmitAtomTest(3, done.Name, failure);
            owner.MoveToX0(XRegisterTag, 4);
            owner.instructions.WriteByte(Return);
            foreach (var emit in failures)
            {
                emit();
            }

            return true;

            void SameIndex(int register, int miss)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, register);
                owner.EmitTypedRegister(4, IntegerTypeBits, lower: floor);
            }
        }
    }
}
