using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SeriesColumn(
            int Field,
            int Arity,
            Atom? Literal,
            bool Context
        );

        // Reduce a tuple pattern with a single nested path to tests in source
        // order. Descent consumes X0, so no later sibling can require its parent.
        private static SeriesColumn[]? ReadSeriesColumns(
            Erlang.Pattern.Tuple tuple,
            HashSet<string> names,
            string? known,
            bool selected
        )
        {
            var tests = new List<SeriesColumn>();
            var bound = new HashSet<string>(names, StringComparer.Ordinal);

            return Walk(tuple, -1, selected) ? tests.ToArray() : null;

            bool Walk(Erlang.Pattern.Tuple node, int field, bool proven)
            {
                int start = 0;
                if (!proven)
                {
                    Atom? tag = (node.Items.FirstOrDefault() as Erlang.Pattern.Literal)?.Value as Atom;
                    tests.Add(new(
                        field,
                        node.Items.Count,
                        tag,
                        false
                    ));
                    start = tag is null ? 0 : 1;
                }

                // A nested projection consumes X0. Only the outer carrier
                // remains available when another sibling is visited.
                if (field >= 0 && node.Items.Skip(start).Count(item => !IsEffectWildcard(item)
                    && (item is not Erlang.Pattern.Variable variable || variable.Name == known)) > 1)
                {
                    return false;
                }

                for (int i = start; i < node.Items.Count; i++)
                {
                    switch (node.Items[i])
                    {
                        case var item when IsEffectWildcard(item):
                            break;
                        case Erlang.Pattern.Variable key when key.Name == known:
                            tests.Add(new(
                                i,
                                0,
                                null,
                                true
                            ));
                            break;
                        case Erlang.Pattern.Variable variable when bound.Add(variable.Name):
                            break;
                        case Erlang.Pattern.Literal { Value: Atom atom }:
                            tests.Add(new(
                                i,
                                0,
                                atom,
                                false
                            ));
                            break;
                        case Erlang.Pattern.Tuple nested when i == node.Items.Count - 1 && nested.Items.Count > 0:
                            return Walk(nested, i, false);
                        default:
                            return false;
                    }
                }

                return true;
            }
        }

        private void EmitSeriesColumns(SeriesColumn[] tests, int failure, int alternate)
        {
            bool root = true;
            foreach (var test in tests)
            {
                if (test.Field >= 0)
                {
                    if (root)
                    {
                        EmitSavedRecordField(2, test.Field, 0);
                    }
                    else
                    {
                        owner.EmitTuplePart(0, test.Field, 0);
                    }
                }

                if (test.Context)
                {
                    owner.Op(ExactEqualTest, LabelTag, alternate);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 4);
                }
                else if (test.Arity == 0)
                {
                    owner.EmitAtomTest(0, test.Literal!.Name, failure);
                }
                else if (test.Literal is { } tag)
                {
                    owner.EmitRecordTest(
                        failure,
                        test.Field < 0 ? YRegisterTag : XRegisterTag,
                        test.Field < 0 ? 2 : 0,
                        tag,
                        test.Arity
                    );
                }
                else if (test.Field < 0)
                {
                    owner.Op(IsTuple, LabelTag, failure);
                    owner.Operand(YRegisterTag, 2);
                    owner.Op(TestArity, LabelTag, failure);
                    owner.Operand(YRegisterTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, test.Arity);
                }
                else
                {
                    EmitTupleArityGuard(0, test.Arity, failure);
                }
                if (test.Field >= 0 && test.Arity > 0)
                {
                    root = false;
                }
            }
        }

        private sealed record SeriesSwitch(
            int Width,
            SeriesColumn[] Tests,
            Expr.Call Match,
            Term OnMatch,
            Expr.Call Other,
            Term OnOther
        );

        private SeriesSwitch? ReadSeriesSwitch(
            Clause first,
            Clause second,
            FunctionDefinition function,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable context,
            HashSet<string> names
        )
        {
            if (first is not { Guard: null, Patterns: [Erlang.Pattern.Tuple left], Body: Expr.Call yes }
                || second is not { Guard: null, Patterns: [Erlang.Pattern.Tuple right], Body: Expr.Call no }
                || left.Items.Count != right.Items.Count
                || ReadSeriesColumns(
                    left,
                    names,
                    context.Name,
                    true
                ) is not [.., { Context: true }] tests
                || ReadSeriesColumns(
                    right,
                    names,
                    null,
                    true
                ) is not { } fallback
                || !tests.SkipLast(1).SequenceEqual(fallback) || fallback.Any(item => item.Context)
                || ReadState(yes) is not { } a || ReadState(no) is not { } b)
            {
                return null;
            }

            return new(
                left.Items.Count,
                tests,
                yes,
                a,
                no,
                b
            );

            Term? ReadState(Expr.Call call) =>
                call.Function == function.Name && HasOrdinaryClosedTryTarget(call)
                && call.Arguments is [Expr.Variable s, Expr.Variable c, var v] && s.Name == source.Name && c.Name == context.Name
                && TryFoldSourceConstant(v, out var state) ? state : null;
        }

        private sealed record FlaggedSeries(
            Expr.Case Choice,
            Expr.Call Read,
            Atom Success,
            Atom Fault,
            Atom[] Skip,
            Atom Done,
            SeriesSwitch Switch,
            ProjectedSeries Series,
            SeriesColumn[] Tests,
            Atom Error,
            Expr.Call Raise,
            Expr.Call Continue
        );

        private FlaggedSeries? ReadFlaggedSeries(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable payload] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Variable selected,
                                Clauses: [
                                        var left, var right, { Guard: Expr.Variable enabled } active,
                                { Guard: null, Patterns: [var rest], Body: Expr.Call resume }
                                    ]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom fault }, AliasPattern alias] }],
                            Body: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Throw, Arguments: [
                                        Expr.Tuple { Items: [Expr.Literal { Value: Atom error }, Expr.Variable reason, Expr.Variable flag] }
                                    ]
                            } raise
                        },
                            ..,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom done }, var last] }],
                            Body: var nil
                        }
                        ]
                    } choice
                }
            ] || choice.Clauses.Count < 4 || !DistinctBindings(source, context, state) || !MatchesVariables(read.Arguments, source)
                || !TryResolveOrdinaryCallTarget(read, out var module) || !IsNilExpression(nil) || success.Equals(fault)
                || success.Equals(done) || fault.Equals(done) || payload.Name != selected.Name || state.Name != enabled.Name
                || !IsSeriesContinuation(
                    resume,
                    function,
                    source,
                    context,
                    state
                ) || !owner.ResolvesErlangBif(raise)
                || !TryReadPatternAlias(alias, out var caught, out var shape) || shape is not Erlang.Pattern.Tuple { Items.Count: > 0 } tuple
                || caught.Name != reason.Name || state.Name != flag.Name)
            {
                return null;
            }

            var names = new HashSet<string>([source.Name, context.Name, state.Name], StringComparer.Ordinal);
            var skipped = new List<Atom>();
            for (int i = 2; i < choice.Clauses.Count - 1; i++)
            {
                if (choice.Clauses[i] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var unused] }], Body: var tail
                    }
                    || !AcceptsFreshDiscards(names, unused) || !IsSeriesContinuation(
                        tail,
                        function,
                        source,
                        context,
                        state
                    )
                    || tag.Equals(success) || tag.Equals(done) || skipped.Contains(tag))
                {
                    return null;
                }
                skipped.Add(tag);
            }

            var faultNames = new HashSet<string>(names, StringComparer.Ordinal);
            if (!skipped.Contains(fault) || !AcceptsFreshDiscards(names, last) || !BindOnce(faultNames, caught)
                || ReadSeriesColumns(
                    tuple,
                    faultNames,
                    null,
                    false
                ) is not { } tests
                || !BindOnce(names, payload) || !AcceptsFreshDiscards(names, rest)
                || ReadSeriesSwitch(
                    left,
                    right,
                    function,
                    source,
                    context,
                    names
                ) is not { } transition
                || ReadProjectedSeries(
                    function,
                    active,
                    source,
                    context,
                    names,
                    null
                ) is not { } series
                || transition.Width == series.Record.Count)
            {
                return null;
            }

            return new(
                choice,
                read with { Module = module },
                success,
                fault,
                skipped.Where(t => !t.Equals(fault)).ToArray(),
                done,
                transition,
                series,
                tests,
                error,
                raise,
                resume
            );
        }

        private bool TryEmitFlaggedSeries(FunctionDefinition function)
        {
            if (ReadFlaggedSeries(function) is not { } plan)
            {
                return false;
            }

            int item = Label();
            int active = Label();
            int toggle = Label();
            int other = Label();
            int fault = Label();
            int skip = Label();
            int end = Label();
            int invalid = Label();
            EmitBranchFrame(3, 3);
            var at = EmitBranchCall(plan.Read, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 2);
            var arms = plan.Skip.Select(tag => (tag, skip))
                .Append((plan.Done, end)).Append((plan.Fault, fault)).Append((plan.Success, item));
            EmitAtomMatrixSelection(1, invalid, arms.OrderBy(p => p.Item1, AtomDispatchOrder));

            Mark(item);
            var widths = new[] { (plan.Switch.Width, toggle), (plan.Series.Record.Count, active) };
            owner.EmitTupleArityDispatch(
                skip,
                widths.OrderBy(p => p.Item1).ToArray(),
                2,
                YRegisterTag
            );
            Mark(active);
            EmitSavedRecordField(2, 0, 0);
            owner.EmitAtomTest(0, plan.Series.Record.Tag.Name, skip);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            EmitProjectedSeries(plan.Series, at);

            Mark(toggle);
            EmitSeriesColumns(plan.Switch.Tests, skip, other);
            Transfer(plan.Switch.Match, plan.Switch.OnMatch);
            Mark(other);
            Transfer(plan.Switch.Other, plan.Switch.OnOther);
            Mark(fault);
            EmitSeriesColumns(plan.Tests, skip, skip);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Error);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 3);
            EmitPreparedFrameTail(new EntryCall(
                plan.Raise,
                ErlangModuleNames.Module,
                [],
                []
            ), at, 6);
            Mark(skip);
            EmitSeriesContinuation(plan.Continue, at, 6);
            Mark(end);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn(6);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;

            void Transfer(Expr.Call call, Term state)
            {
                ReloadOutgoingY(4, 1);
                owner.EmitConstant(state, 2);
                ReloadOutgoingY(5, 0);
                EmitPreparedFrameTail(new EntryCall(
                    call,
                    null,
                    [],
                    []
                ), at, 6);
            }
        }
    }
}
