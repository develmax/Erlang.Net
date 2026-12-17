using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PredicateAction(
            EntryCall Call,
            int Field,
            Expr.Fun? Callback = null,
            int[]? Prefix = null
        );

        private sealed class PredicateTest(PredicateAction action, bool? success)
        {
            internal PredicateAction Action { get; } = action;
            // null branches around the next predicate on true.
            internal bool? Success { get; } = success;
            internal int ReturnLabel;
            internal int More;
            internal int Resume;
        }

        private sealed class PredicateRow(int width, Atom tag, string key)
        {
            internal int Width { get; } = width;
            internal Atom Tag { get; } = tag;
            internal string Key { get; } = key;
            internal List<PredicateTest> Tests { get; } = [];
            internal PredicateAction? Tail;
            internal Atom? Constant;
            internal int Compare;
            internal int Label;
            internal int Frame;
            internal bool Deferred;
            internal PredicateRow? Shared;
            internal int TailLabel;
            internal readonly Dictionary<int, int> Fields = [];

            internal IEnumerable<int> Uses()
            {
                foreach (var step in Tests)
                {
                    yield return step.Action.Field;
                }
                if (Tail is { } call)
                {
                    if (call.Field > 0)
                    {
                        yield return call.Field;
                    }
                    foreach (int index in call.Prefix ?? [])
                    {
                        yield return index;
                    }
                }
                if (Compare != 0)
                {
                    yield return Compare;
                }
            }
        }

        private PredicateRow? ReadPredicateRow(Clause clause)
        {
            if (LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Fun>().Skip(1).Any())
            {
                return null;
            }

            if (clause.Guard is not null || clause.Patterns is not [Erlang.Pattern.Variable parameter, Erlang.Pattern.Tuple tuple]
                || !HasTupleTag(tuple, out var tag))
            {
                return null;
            }

            var row = new PredicateRow(tuple.Items.Count, tag, parameter.Name);
            if (clause.Body is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } literal }
                && tuple.Items.Skip(1).All(IsEffectWildcard))
            {
                row.Constant = literal;

                return row;
            }
            if (PredicateFields(tuple, parameter, true) is not { } fields)
            {
                return null;
            }

            if (clause.Body is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable key, Right: Expr.Variable field
                } && key.Name == row.Key && fields.TryGetValue(field.Name, out int compare))
            {
                row.Compare = compare;

                return row;
            }

            PredicateAction? ActionFor(Expr expression)
            {
                if (ReadPredicateField(expression, row.Key, fields) is { } call)
                {
                    return new PredicateAction(call.Plan, call.Field);
                }

                if (expression is not Expr.Call
                    {
                        DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Any or ListModuleNames.All,
                        Arguments: [Expr.Fun { SelfName: null } fun, var input]
                    } predicate || !CapturesPredicateKey(fun, row.Key)
                    || ClosureCaptures.Capture(fun, fields.Keys.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != 0)
                {
                    return null;
                }

                int[]? prefix = null;
                int target = 0;
                if (input is Expr.List { Items.Count: > 0 } list)
                {
                    prefix = new int[list.Items.Count];
                    for (int index = 0; index < prefix.Length; index++)
                    {
                        if (list.Items[index] is not Expr.Variable item || !fields.TryGetValue(item.Name, out prefix[index]))
                        {
                            return null;
                        }
                    }
                    input = list.Tail ?? new Expr.Literal(Nil.Value);
                }

                if (input is Expr.Variable value)
                {
                    if (!fields.TryGetValue(value.Name, out target))
                    {
                        return null;
                    }
                }
                else if (prefix is null || !IsNilExpression(input))
                {
                    return null;
                }

                return new PredicateAction(
                    new EntryCall(
                        predicate,
                        predicate.Module,
                        [],
                        []
                    ),
                    target,
                    fun,
                    prefix
                );
            }

            static bool Branch(
                Expr expression,
                out Expr? test,
                out bool success,
                out Expr? next
            )
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } binary)
                {
                    test = binary.Left;
                    success = true;
                    next = binary.Right;

                    return true;
                }

                if (expression is Expr.Case
                    {
                        Value: var source, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } result }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: var alternative
                        }
                        ]
                    })
                {
                    test = source;
                    success = result.Name == ErlangBooleanAtoms.True;
                    next = alternative;

                    return true;
                }

                test = next = null;
                success = false;

                return false;
            }

            bool Check(Expr expression, bool? result)
            {
                if (ActionFor(expression) is not { Prefix: null } action || !HasPredicateResult(action.Call.Call))
                {
                    return false;
                }

                row.Tests.Add(new PredicateTest(action, result));

                return true;
            }

            var body = clause.Body;
            while (Branch(
                body,
                out var selector,
                out bool success,
                out var alternate
            ))
            {
                if (Branch(
                    selector!,
                    out var skip,
                    out bool onTrue,
                    out var guarded
                ))
                {
                    if (onTrue || !Check(skip!, null) || !Check(guarded!, success))
                    {
                        return null;
                    }
                }
                else if (!Check(selector!, success))
                {
                    return null;
                }

                body = alternate!;
            }

            row.Tail = ActionFor(body);
            if (row.Tail is null || row.Tests.Count > 0 && row.Tail.Prefix is not null
                || row.Tests.Skip(1).Any(test => test.Action.Callback is not null))
            {
                return null;
            }

            return row;
        }

        private bool TryEmitPredicateMatrix(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3)
            {
                return false;
            }

            var rows = new List<PredicateRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadPredicateRow(clause) is not { } row
                    || rows.Any(previous => previous.Width == row.Width && previous.Tag.Equals(row.Tag)))
                {
                    return false;
                }
                rows.Add(row);
            }

            var groups = rows.GroupBy(row => row.Width).OrderByDescending(group => group.Key)
                .Select(group => group.OrderByDescending(row => row.Tag, AtomDispatchOrder).ToArray()).ToArray();
            if (groups.Length < 2 || !rows.Any(row => row.Tests.Count > 0))
            {
                return false;
            }

            // Common tuple fields are extracted only after proving the arity.
            // Independent projections stay in their individual tag branches.
            foreach (var group in groups)
            {
                var shared = group.SelectMany(row => row.Uses().Distinct()).GroupBy(index => index)
                    .Where(values => values.Count() > 1).Select(values => values.Key).Order().ToArray();
                if (shared.Length + 3 > BeamWire.MaximumArity)
                {
                    return false;
                }

                foreach (var row in group)
                {
                    for (int index = 0; index < shared.Length; index++)
                    {
                        row.Fields.Add(shared[index], 3 + index);
                    }
                    row.Deferred = shared.Length == 0 && row.Tests.Count > 0;
                    if (row.Deferred)
                    {
                        if (row.Tests.Any(test => test.Action.Callback is not null) || row.Tail!.Callback is not null)
                        {
                            return false;
                        }
                        row.Frame = 2;
                    }
                    else if (row.Uses().Any(index => !row.Fields.ContainsKey(index)))
                    {
                        if (row.Tests.Count > 0 || row.Tail is not { Callback: null })
                        {
                            return false;
                        }
                    }
                    else if (row.Tests.Count > 0)
                    {
                        if (row.Tests.Count > 2 || row.Tests.Any(step => step.Success is null))
                        {
                            return false;
                        }
                        row.Frame = row.Tests.Count + 1;
                    }
                    if (row.Tests.Count > 0 && row.Tests[^1].Success is null
                        || row.Tests.Count > 1 && row.Tests[^2].Success is null)
                    {
                        // The skip edge must have a subsequent predicate to rejoin.
                        return false;
                    }
                }
            }

            // Tail sharing is legal only for identical live frame layouts and the
            // same local target. Never merge closures, even for identical bodies.
            var ordered = groups.SelectMany(group => group).ToArray();
            var tails = new Dictionary<(string Name, int Frame), PredicateRow>();
            var exits = new Dictionary<(int Frame, bool Result), PredicateTest>();
            foreach (var row in ordered.Reverse())
            {
                if (!row.Deferred && row.Tests.Count == 1 && row.Tail is { Callback: null, Call.Module: null } tail)
                {
                    var key = (tail.Call.Call.Function, row.Frame);
                    row.Shared = tails.GetValueOrDefault(key);
                    if (row.Shared is null)
                    {
                        tails.Add(key, row);
                    }
                }

                foreach (var test in row.Tests.AsEnumerable().Reverse())
                {
                    if (test.Success is bool success)
                    {
                        exits.TryAdd((row.Frame, success), test);
                    }
                }
            }

            int failure = owner.nextLabel - 2;
            var labels = new Dictionary<int, int>();
            foreach (var group in groups)
            {
                labels.Add(group[0].Width, Label());
                foreach (var row in group)
                {
                    row.Label = group.Length > 1 ? Label() : labels[row.Width];
                    for (int index = 0; index < row.Tests.Count; index++)
                    {
                        var test = row.Tests[index];
                        if (index >= 2 && row.Tests[index - 2].Success is null)
                        {
                            test.Resume = Label();
                        }
                        if (test.Success is bool result && exits[(row.Frame, result)] == test)
                        {
                            if (ordered.Any(other => other.Frame == row.Frame && other.Shared is null
                                && other.Tests.Any(item => item != test && item.Success == result)))
                            {
                                test.ReturnLabel = Label();
                            }
                            if (row.Shared is null)
                            {
                                test.More = Label();
                            }
                        }
                    }

                    if (ordered.Any(other => other.Shared == row))
                    {
                        var last = row.Tests[^1];
                        row.TailLabel = last.More > 0 ? last.More : Label();
                    }
                }
            }

            owner.Op(IsTuple, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, groups.Length * 2);
            foreach (var (width, label) in labels.OrderBy(pair => pair.Key))
            {
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.Operand(LabelTag, label);
            }

            foreach (var group in groups)
            {
                var first = group[0];
                Mark(labels[first.Width]);
                owner.EmitTuplePart(1, 0, 2);
                foreach (var projection in first.Fields)
                {
                    owner.EmitTuplePart(1, projection.Key, projection.Value);
                }
                if (group.Length == 1)
                {
                    owner.EmitAtomTest(2, first.Tag.Name, failure);
                }
                else
                {
                    EmitAtomMatrixSelection(2, failure, group.Reverse().Select(row => (row.Tag, row.Label)));
                }

                foreach (var row in group)
                {
                    if (group.Length > 1)
                    {
                        Mark(row.Label);
                    }
                    EmitPredicateRow(row, exits);
                }
            }

            return true;
        }


        private void EmitPredicateRow(PredicateRow row, Dictionary<(int Frame, bool Result), PredicateTest> exits)
        {
            if (row.Constant is { } literal)
            {
                owner.EmitConstant(literal, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            if (row.Compare != 0)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, row.Fields[row.Compare]);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            int frame = row.Frame;
            var tail = row.Tail!;
            var previous = owner.lastEmittedLine;
            if (frame == 0)
            {
                if (tail.Callback is { } predicate)
                {
                    int live = row.Uses().Max(index => row.Fields[index]) + 1;
                    owner.EmitClosureAllocation(1 + ConsHeapWords * (tail.Prefix?.Length ?? 0), live, 1);
                    if (tail.Prefix is { } prefix)
                    {
                        int? end = tail.Field == 0 ? null : row.Fields[tail.Field];
                        for (int index = prefix.Length - 1; index >= 0; index--)
                        {
                            int source = row.Fields[prefix[index]];
                            EmitBranchCons(() => owner.Operand(XRegisterTag, source), end, 1);
                            end = 1;
                        }
                    }
                    MakePredicateClosure(predicate, row.Key);
                }
                if (tail.Prefix is null)
                {
                    if (row.Fields.TryGetValue(tail.Field, out int source))
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            source,
                            XRegisterTag,
                            1
                        );
                    }
                    else
                    {
                        owner.EmitTuplePart(1, tail.Field, 1);
                    }
                }

                EmitRegisterTailTarget(tail.Call.Call with { Module = tail.Call.Module }, 2, previous);

                return;
            }

            if (row.Deferred)
            {
                EmitFrameAllocation(2, frame);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
            }
            else
            {
                int live = row.Uses().Max(index => row.Fields[index]) + 1;
                if (row.Tests[0].Action.Callback is null)
                {
                    EmitFrameAllocation(live, frame);
                }
                else
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                    owner.EmitClosureHeap(1, live, 1);
                }

                for (int index = 1; index < row.Tests.Count; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        row.Fields[row.Tests[index].Action.Field],
                        YRegisterTag,
                        index - 1
                    );
                }
                owner.MoveRegister(
                    XRegisterTag,
                    row.Fields[tail.Field],
                    YRegisterTag,
                    frame - 2
                );
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            for (int index = 0; index < row.Tests.Count; index++)
            {
                var test = row.Tests[index];
                var action = test.Action;
                if (test.Resume != 0)
                {
                    Mark(test.Resume);
                }

                if (index == 0)
                {
                    if (action.Callback is { } callback)
                    {
                        MakePredicateClosure(callback, row.Key);
                    }
                    if (row.Deferred)
                    {
                        owner.EmitTuplePart(1, action.Field, 1);
                    }
                    else
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            row.Fields[action.Field],
                            XRegisterTag,
                            1
                        );
                    }
                }
                else
                {
                    if (row.Deferred)
                    {
                        EmitSavedRecordField(0, action.Field, 1);
                    }
                    else
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            index - 1,
                            XRegisterTag,
                            1
                        );
                        EmitFrameInitialization(index - 1, index);
                    }
                    owner.MoveToX0(YRegisterTag, frame - 1);
                }

                EmitEntryCall(action.Call, previous);
                previous = CallLocation(action.Call.Call, previous);
                if (test.Success is null || row.Shared is null && test.More == 0)
                {
                    int target = test.Success is bool result
                        ? exits[(frame, result)].ReturnLabel : row.Tests[index + 2].Resume;
                    owner.Op(ExactNotEqualTest, LabelTag, target);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                }
                else
                {
                    int next = row.Shared?.TailLabel ?? test.More;
                    owner.EmitAtomTest(0, ErlangBooleanAtoms.True, next);
                    if (test.ReturnLabel > 0)
                    {
                        Mark(test.ReturnLabel);
                    }
                    if (test.Success == false)
                    {
                        owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                    }

                    owner.EmitFrameReturn(frame);
                    if (row.Shared is not null)
                    {
                        return;
                    }

                    Mark(test.More);
                }
            }

            if (row.TailLabel > 0 && row.TailLabel != row.Tests[^1].More)
            {
                Mark(row.TailLabel);
            }
            if (tail.Callback is { } fun)
            {
                owner.EmitClosureAllocation(1, 0, 1);
                MakePredicateClosure(fun, row.Key, frame - 1);
            }
            if (row.Deferred)
            {
                EmitSavedRecordField(0, tail.Field, 1);
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    frame - 2,
                    XRegisterTag,
                    1
                );
            }
            if (tail.Callback is null)
            {
                owner.MoveToX0(YRegisterTag, frame - 1);
            }

            EmitPreparedFrameTail(tail.Call, previous, frame);
        }
    }
}
