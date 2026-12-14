using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateAssociation(Expr.Map Map, Atom Key, Term? Constant);

        private static StateAssociation? ReadStateAssociation(Expr expression, Erlang.Pattern.Variable state, Erlang.Pattern.Variable? payload)
        {
            if (expression is not Expr.Map
                {
                    Base: Expr.Variable source,
                    Fields: [{ Exact: false, Key: Expr.Literal { Value: Atom key }, Value: var value }]
                } map
                || state.Name != source.Name)
            {
                return null;
            }

            if (payload is null)
            {
                return TryFoldSourceConstant(value, out var literal) ? new(map, key, literal) : null;
            }

            return value is Expr.Variable used && used.Name == payload.Name ? new(map, key, null) : null;
        }

        private void EmitStateAssociation(
            StateAssociation association,
            int input,
            int live,
            int invalid,
            bool framed
        )
        {
            EmitMapInstruction(
                false,
                0,
                input,
                live,
                1
            );
            owner.LiteralOperand(association.Key);
            if (association.Constant is { } literal)
            {
                owner.LiteralOperand(literal);
            }
            else
            {
                owner.Operand(XRegisterTag, 3);
            }

            if (framed)
            {
                owner.EmitFrameReturn(0);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }

            Mark(invalid);
            EmitBadMapTuple(input);
            var map = association.Map;
            if (map.FailureSourceLine != 0)
            {
                owner.EmitLine(new(map.FailureSourceFile ?? location.File, map.FailureSourceLine));
            }

            owner.Op(framed ? TailExternalCallWithFrame : TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));
            if (framed)
            {
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
        }

        private bool TryEmitMapDefaultAfterCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: Expr.Call { Arguments.Count: 0 } load },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable output,
                            Value: Expr.Call { Arguments: [Expr.Variable input, ..] } transform
                        },
                    Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            {
                                Guard: null, Patterns: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: var skip }] }],
                                Body: Expr.Variable same
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable alias], Body: var update }]
                        }]
                    }
                }]
                || !DistinctBindings(initial, output) || initial.Name != input.Name || output.Name != tested.Name
                || same.Name != output.Name || !IsEffectWildcard(skip)
                || alias.Name != output.Name && !IsWildcard(alias)
                || !TryResolveOrdinaryCallTarget(load, out var source) || !TryResolveOrdinaryCallTarget(transform, out var target)
                || ReadConstantArguments(transform.Arguments.Skip(1)) is not { } options
                || ReadStateAssociation(update, output, null) is not { } map || map.Key.Name != key.Name)
            {
                return false;
            }

            int insert = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(load with { Module = source }, location);
            for (int i = options.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(options[i], i + 1);
            }

            EmitBranchCall(transform with { Module = target }, at);
            EmitMapTypeTest(0, invalid);
            owner.Op(HasMapFields, LabelTag, insert);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.LiteralOperand(key);
            owner.EmitFrameReturn(0);
            Mark(insert);
            EmitStateAssociation(
                map,
                0,
                1,
                invalid,
                true
            );

            return true;
        }

        private sealed record TaggedStateAction(
            Atom Tag,
            StateAssociation? Map = null,
            Expr.Call? Target = null,
            Term? Constant = null,
            bool Wrap = false,
            Expr.Match? Check = null,
            EntryCall[]? Effect = null,
            Atom? Existing = null
        );

        private TaggedStateAction? ReadTaggedStateAction(Clause row, Clause? prior)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }, Erlang.Pattern.Variable state]
                }
                || !DistinctBindings(payload, state))
            {
                return null;
            }

            if (ReadStateAssociation(row.Body, state, payload) is { } map)
            {
                if (prior is null)
                {
                    return new(tag, map);
                }

                return prior is
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom earlier }, Erlang.Pattern.Variable item] }, MapPattern pattern],
                    Body: Expr.Call conflict
                }
                    && earlier.Name == tag.Name && ReadAtomMapFields(pattern) is [(var existing, var found)]
                    && DistinctBindings(found, item) && MatchesVariables(conflict.Arguments, found, item)
                    && HasOrdinaryClosedTryTarget(conflict)
                    ? new(
                        tag,
                        map,
                        conflict,
                        Existing: existing
                    ) : null;
            }

            if (prior is not null)
            {
                return null;
            }

            if (row.Body is Expr.Call { Arguments: [var property, var input, Expr.Variable used] } call
                && used.Name == state.Name && TryFoldSourceConstant(property, out var constant)
                && HasOrdinaryClosedTryTarget(call))
            {
                bool singleton = input is Expr.List { Items.Count: 1, Tail: null };
                var value = singleton ? ((Expr.List)input).Items[0] : input;

                return value is Expr.Variable arg && arg.Name == payload.Name
                    ? new(
                        tag,
                        Target: call,
                        Constant: constant,
                        Wrap: singleton
                    ) : null;
            }

            return row.Body is Expr.Sequence
            {
                Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: var effect } check, Expr.Variable original]
            }
                && original.Name == state.Name && ReadProjectionChain(effect, payload.Name) is { } chain
                ? new(
                    tag,
                    Constant: expected.Value,
                    Check: check,
                    Effect: chain
                ) : null;
        }

        private bool TryEmitTaggedStateRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3)
            {
                return false;
            }

            var tuples = new SortedDictionary<Atom, List<Clause>>(AtomDispatchOrder);
            var atoms = new SortedDictionary<Atom, StateAssociation>(AtomDispatchOrder);
            foreach (var row in function.Clauses)
            {
                if (row.Patterns[0] is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _] })
                {
                    if (!tuples.TryGetValue(tag, out var rows))
                    {
                        tuples.Add(tag, rows = []);
                    }

                    rows.Add(row);
                }
                else if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable state] }
                    || IsWildcard(state) || ReadStateAssociation(row.Body, state, null) is not { } map || !atoms.TryAdd(key, map))
                {
                    return false;
                }
            }

            if (tuples.Count < 2 || atoms.Count < 2)
            {
                return false;
            }

            var actions = new List<TaggedStateAction>();
            foreach (var rows in tuples.Values.Reverse())
            {
                if (rows.Count > 2 || ReadTaggedStateAction(rows[^1], rows.Count == 1 ? null : rows[0]) is not { } action)
                {
                    return false;
                }

                actions.Add(action);
            }

            int failure = owner.nextLabel - 2;
            int literal = Label();
            owner.Op(IsTuple, LabelTag, literal);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            var labels = actions.Select(action => (Action: action, Start: Label())).ToArray();
            EmitAtomMatrixSelection(2, failure, labels.Reverse().Select(pair => (pair.Action.Tag, pair.Start)));

            var checks = new List<(int Label, BeamSourceLocation Location)>();
            int pending = actions.Count(action => action.Effect is not null);
            int resume = pending == 0 ? 0 : Label();
            foreach (var (action, start) in labels)
            {
                Mark(start);
                if (action.Map is { } map)
                {
                    int invalid = Label();
                    EmitMapTypeTest(1, invalid);
                    if (action.Existing is { } key)
                    {
                        int absent = Label();
                        EmitKnownMapFields(
                            XRegisterTag,
                            1,
                            absent,
                            (key, XRegisterTag, 0)
                        );
                        owner.MoveRegister(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            1
                        );
                        EmitRegisterTailTarget(action.Target!, 2);
                        Mark(absent);
                    }

                    EmitStateAssociation(
                        map,
                        1,
                        4,
                        invalid,
                        false
                    );
                }
                else if (action.Effect is { } chain)
                {
                    EmitFrameAllocation(4, 1);
                    SaveOutgoingX(1, 0);
                    owner.MoveToX0(XRegisterTag, 3);
                    var at = EmitProjectionChain(chain);
                    int failed = Label();
                    var check = action.Check!;
                    checks.Add((failed, check.SourceLine == 0 ? at : new(check.PreprocessorFile ?? location.File, check.SourceLine)));
                    owner.Op(ExactEqualTest, LabelTag, failed);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(action.Constant!);
                    if (--pending == 0)
                    {
                        Mark(resume);
                        ReloadOutgoingY(0, 0);
                        owner.EmitFrameReturn(1);
                    }
                    else
                    {
                        owner.Op(Jump, LabelTag, resume);
                    }
                }
                else
                {
                    if (action.Wrap)
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, 4);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 0);
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        action.Wrap ? 0 : 3,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(action.Constant!, 0);
                    EmitRegisterTailTarget(action.Target!, 3);
                }
            }

            Mark(literal);
            var cases = atoms.Reverse().Select(pair => (pair.Key, pair.Value, Start: Label())).ToArray();
            EmitAtomMatrixSelection(0, failure, cases.Reverse().Select(pair => (pair.Key, pair.Start)));
            foreach (var (_, map, start) in cases)
            {
                Mark(start);
                int invalid = Label();
                EmitMapTypeTest(1, invalid);
                EmitStateAssociation(
                    map,
                    1,
                    2,
                    invalid,
                    false
                );
            }

            EmitRegisterTupleMatchFailures(checks);

            return true;
        }
    }
}
