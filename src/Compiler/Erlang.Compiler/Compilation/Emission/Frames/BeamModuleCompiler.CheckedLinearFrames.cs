using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<(string Name, int Arity)> checkedLinearPlans = [];

    private sealed partial class GeneralEmitter
    {
        private static IEnumerable<int> ConsumedBeforeSpill(
            LinearStage stage,
            List<LinearBinding> all,
            int index
        )
        {
            if (stage.Check is not null || stage.Build is not null
                || all.Any(value => value.First == index && (value.Parent is not null || value.Payload)))
            {
                yield break;
            }

            foreach (var operand in stage.Arguments)
            {
                if (operand is not { Fields: { } fields, Tail: not null })
                {
                    continue;
                }

                foreach (var field in fields)
                {
                    if (field.Value is { Slot: >= 0 } source && source.Start < index && source.Last == index
                        && stage.Arguments.All(argument => argument.Value != source))
                    {
                        yield return source.Slot;
                    }
                }
            }
        }

        // Stages are numbered by calls. The prefix of a stage can inspect the
        // previous result and build pure operands. Values consumed in the next
        // stage only stay in X. Captures and destructive rebinding are excluded.
        private sealed class LinearBinding(int start)
        {
            public int Start { get; } = start;
            public int First { get; set; } = int.MaxValue;
            public int Last { get; set; } = -1;
            public int Slot { get; set; } = -1;
            public int Register { get; set; }
            public bool Resident { get; set; }
            public LinearBinding? Parent { get; init; }
            public int Field { get; init; }
            public bool Payload { get; set; }

            public void Read(int stage)
            {
                First = Math.Min(First, stage);
                Last = Math.Max(Last, stage);
            }
        }

        private sealed record LinearOperand(
            Term? Literal = null,
            LinearBinding? Value = null,
            Expr.Fun? Closure = null,
            LinearOperand[]? Fields = null,
            Term? Tail = null
        )
        {
            public int Words => Fields is null ? 0 : (Tail is null ? Fields.Length + 1 : Fields.Length * ConsHeapWords)
                + Fields.Sum(item => item.Words);

            public void Read(int stage)
            {
                Value?.Read(stage);
                foreach (var field in Fields ?? [])
                {
                    field.Read(stage);
                }
            }
        }

        private sealed class LinearStage
        {
            public Expr.Call? Call { get; set; }
            public Expr.Binary? Append { get; set; }
            public LinearOperand[] Arguments { get; set; } = [];
            public LinearBinding? Incoming { get; set; }
            public LinearBinding? Built { get; set; }
            public LinearOperand? Build { get; set; }
            public LinearBinding? Matched { get; set; }
            public Expr.Match? Check { get; set; }
            public bool Proved { get; set; }
            public List<LinearBinding> Children { get; } = [];
            public int Failure { get; set; }
        }

        private bool TryEmitCheckedLinearFrame(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity == 0
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } row]
                || !HasUnconditionalParameters(row) || row.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                || !sequence.Items.Any(item => item is Expr.Match { Pattern: Erlang.Pattern.List })
                    && !sequence.Items.Any(item => item is Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.List] }
                    }))
            {
                return false;
            }

            var all = new List<LinearBinding>();
            var environment = new Dictionary<string, LinearBinding>(StringComparer.Ordinal);
            var known = new List<(Erlang.Pattern.Tuple Shape, LinearBinding Source)>();
            var stages = new List<LinearStage> { new() };

            LinearBinding NewValue(bool resident = false)
            {
                var result = new LinearBinding(stages.Count - 1) { Resident = resident };
                all.Add(result);

                return result;
            }

            bool Bind(Erlang.Pattern.Variable name, LinearBinding source) =>
                !IsWildcard(name) && environment.TryAdd(name.Name, source);

            foreach (var parameter in row.Patterns.Cast<Erlang.Pattern.Variable>())
            {
                if (!Bind(parameter, NewValue(true)))
                {
                    return false;
                }
            }

            Term? result = null;
            for (int i = 0; i < sequence.Items.Count; i++)
            {
                Expr expression = sequence.Items[i];
                if (i + 1 == sequence.Items.Count)
                {
                    if (expression is Expr.Call)
                    {
                        if (Visit(expression)?.Value is not { } final || !ReferenceEquals(stages[^1].Incoming, final))
                        {
                            return false;
                        }

                        stages.RemoveAt(stages.Count - 1);
                    }
                    else if (!TryFoldSourceConstant(expression, out result))
                    {
                        return false;
                    }

                    break;
                }

                if (expression is Expr.Match assignment)
                {
                    if (!Match(assignment))
                    {
                        return false;
                    }
                }
                else if (expression is not Expr.Call || Visit(expression) is null)
                {
                    return false;
                }
            }

            if (stages.Count < 2 || !stages.Any(stage => stage.Check?.Pattern is Erlang.Pattern.Tuple)
                || all.Take(function.Arity).Any(value => value.Last < 0)
                || stages.Any(stage => stage.Check is { SourceLine: <= 0 }))
            {
                return false;
            }

            foreach (var projection in all)
            {
                if (projection.Parent is { } source && projection.Last >= 0)
                {
                    source.Read(projection.First);
                }
            }

            int frame = 0;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var occupied = all.Where(v => v.Slot >= 0 && v.Last >= i).Select(v => v.Slot).ToHashSet();
                foreach (var value in all)
                {
                    int start = value.Parent is null ? value.Start : value.First;
                    if (start != i || !value.Resident && value.Last <= i)
                    {
                        continue;
                    }

                    if (value == stage.Incoming && !value.Resident && !value.Payload && value.Last > i)
                    {
                        // The cons cells have already copied their sources when the
                        // previous X0 is spilled. A later move to a call argument,
                        // or the direct use of the old Y as a receiver, blocks reuse.
                        foreach (var register in ConsumedBeforeSpill(stage, all, i))
                        {
                            occupied.Remove(register);
                        }
                    }
                    int slot = 0;
                    while (!occupied.Add(slot))
                    {
                        slot++;
                    }

                    value.Slot = slot;
                    frame = Math.Max(frame, slot + 1);
                }

                if (!CanBuildLinearStage(stage, i, all))
                {
                    return false;
                }
            }

            foreach (var value in all.Where(value => value.Slot >= 0))
            {
                value.Slot = frame - value.Slot - 1;
            }

            owner.checkedLinearPlans.Add((function.Name, function.Arity));
            EmitCheckedLinearFrame(
                function.Arity,
                stages,
                all,
                frame,
                result
            );

            return true;

            bool Match(Expr.Match assignment)
            {
                LinearOperand? source = Visit(assignment.Value);
                if (source is null)
                {
                    return false;
                }

                var stage = stages[^1];
                if (assignment.Pattern is Erlang.Pattern.Variable assigned)
                {
                    if (source.Value is { } plain)
                    {
                        return Bind(assigned, plain);
                    }

                    if (source.Fields is null || source.Tail is not null || stage.Build is not null
                        || source.Fields.Any(item => item.Literal is null && item.Value is null))
                    {
                        return false;
                    }

                    source.Read(stages.Count - 1);
                    stage.Built = NewValue(true);
                    stage.Build = source;

                    return Bind(assigned, stage.Built);
                }

                if (stage.Check is not null || stage.Build is not null || source.Value is not { } input)
                {
                    return false;
                }

                stage.Check = assignment;
                stage.Matched = input;
                if (assignment.Value is Expr.Variable && assignment.Pattern is Erlang.Pattern.Tuple tuple && input.Resident)
                {
                    input.Read(stages.Count - 1);

                    return Project(tuple, input);
                }

                if (assignment.Value is not Expr.Call call || !ReferenceEquals(input, stage.Incoming))
                {
                    return false;
                }

                switch (assignment.Pattern)
                {
                    case Erlang.Pattern.Literal:
                        return true;
                    case Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }:
                        input.Payload = true;
                        stage.Proved = ProvesPairTags(call, tag, tag);

                        return Bind(item, input);
                    case Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom },
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null }]
                    }:
                        input.Resident = true;

                        return Bind(head, input);
                    case Erlang.Pattern.List { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: { } rest }
                        when IsEffectWildcard(rest):
                        input.Register = 1;

                        return Bind(first, input) && (IsWildcard(second) || Bind(second, new LinearBinding(stages.Count - 1) { Register = -1 }));
                    default:
                        return false;
                }
            }

            bool Project(Erlang.Pattern.Tuple tuple, LinearBinding parent)
            {
                if (tuple.Items.Count < 2 || tuple.Items[0] is not Erlang.Pattern.Literal { Value: Atom })
                {
                    return false;
                }

                for (int i = 1; i < tuple.Items.Count; i++)
                {
                    switch (tuple.Items[i])
                    {
                        case Erlang.Pattern.Variable variable:
                            if (!AddField(variable, parent, i))
                            {
                                return false;
                            }

                            break;
                        case Erlang.Pattern.Tuple inner when inner.Items.Count >= 2:
                            var child = NewValue(true);
                            stages[^1].Children.Add(child);
                            known.Add((inner, child));
                            int offset = inner.Items[0] is Erlang.Pattern.Literal { Value: Atom } ? 1 : 0;
                            for (int j = offset; j < inner.Items.Count; j++)
                            {
                                if (inner.Items[j] is not Erlang.Pattern.Variable field || !AddField(field, child, j))
                                {
                                    return false;
                                }
                            }

                            break;
                        default:
                            return false;
                    }
                }

                return true;
            }

            bool AddField(Erlang.Pattern.Variable name, LinearBinding parent, int index)
            {
                var value = new LinearBinding(stages.Count - 1) { Parent = parent, Field = index };
                all.Add(value);

                return Bind(name, value);
            }

            LinearOperand? Visit(Expr expression)
            {
                if (expression is Expr.Variable name)
                {
                    return environment.TryGetValue(name.Name, out var bound) && bound.Register >= 0
                        ? new(Value: bound) : null;
                }

                if (TryFoldSourceConstant(expression, out var literal))
                {
                    return new(Literal: literal);
                }

                if (expression is Expr.Fun { SelfName: null, Clauses.Count: > 0 } closure)
                {
                    var available = environment.ToDictionary(pair => pair.Key, _ => (Term)Nil.Value);

                    return ClosureCaptures.Capture(closure, available).Count == 0 ? new(Closure: closure) : null;
                }

                if (expression is Expr.Tuple tuple)
                {
                    foreach (var (shape, original) in known)
                    {
                        if (shape.Items.Count == tuple.Items.Count && shape.Items.Zip(tuple.Items).All(pair =>
                            pair.First is Erlang.Pattern.Variable key && pair.Second is Expr.Variable reference && key.Name == reference.Name
                            || pair.First is Erlang.Pattern.Literal test && pair.Second is Expr.Literal value
                                && TermOrder.Compare(test.Value, value.Value, exact: true) == 0))
                        {
                            return new(Value: original);
                        }
                    }

                    return VisitItems(tuple.Items) is { } fields ? new(Fields: fields) : null;
                }

                if (expression is Expr.List { Tail: null } list && VisitItems(list.Items) is { } items)
                {
                    Term suffix = Nil.Value;
                    int length = items.Length;
                    while (length > 0 && items[length - 1].Literal is { } item)
                    {
                        suffix = new Cons(item, suffix);
                        length--;
                    }

                    return length == 0 ? new(Literal: suffix) : new(Fields: items[..length], Tail: suffix);
                }

                if (expression is Expr.Call call && TryResolveOrdinaryCallTarget(call, out var module)
                    && VisitItems(call.Arguments) is { } arguments)
                {
                    stages[^1].Call = call with { Module = module };
                    stages[^1].Arguments = arguments;
                }
                else if (expression is Expr.Binary { Operator: ErlangOperators.Append } append
                    && Visit(append.Left) is { } left && Visit(append.Right) is { } right)
                {
                    stages[^1].Append = append;
                    stages[^1].Arguments = [left, right];
                }
                else
                {
                    return null;
                }

                foreach (var argument in stages[^1].Arguments)
                {
                    argument.Read(stages.Count - 1);
                }

                stages.Add(new());
                var incoming = NewValue();
                stages[^1].Incoming = incoming;

                return new(Value: incoming);
            }

            LinearOperand[]? VisitItems(IReadOnlyList<Expr> expressions)
            {
                var inputs = new LinearOperand[expressions.Count];
                for (int i = 0; i < expressions.Count; i++)
                {
                    if (Visit(expressions[i]) is not { } item)
                    {
                        return null;
                    }

                    inputs[i] = item;
                }

                return inputs;
            }
        }

        private static bool CanBuildLinearStage(LinearStage stage, int index, List<LinearBinding> values)
        {
            // A single construction can occupy a temporary X register. A tuple
            // element is built only as the final cons head before a literal tail.
            if (stage.Build is not null && stage.Check is not null
                || stage.Incoming is { Register: 1 } list && (list.Last != index || list.First != index)
                || stage.Incoming is { Payload: true, Last: -1 }
                || stage.Children.Any(child => child.Last < index)
                || stage.Built is { Last: -1 })
            {
                return false;
            }

            var constructs = stage.Arguments.Where(a => a.Fields is not null || a.Closure is not null).ToArray();
            if (constructs.Length > 1 || constructs.Length > 0 && stage.Build is not null)
            {
                return false;
            }

            if (constructs is [var operand])
            {
                if (index == 0 || stage.Incoming is { Register: 1 })
                {
                    return false;
                }

                if (operand.Fields is { } fields)
                {
                    if (operand.Tail is null || fields.Length == 0
                        || fields.Any(field => field.Closure is not null || field.Value is { Payload: true } payload
                            && payload.First == index)
                        || fields.SkipLast(1).Any(field => field.Fields is not null
                            || field.Value == stage.Incoming && field.Value?.Resident == false
                            || field.Value is { Parent: not null } saved && saved.First == index)
                        || fields[^1].Fields is { } parts && (fields[^1].Tail is not null
                            || parts.Any(part => part.Fields is not null || part.Closure is not null
                                || part.Value is { } v && (v.Slot < 0 || v.Parent is not null || v.Payload))))
                    {
                        return false;
                    }
                }
            }

            if (stage.Build?.Fields is { } build && build.Any(field => field.Value is { } value
                && (value.Parent is not null || value.Payload || value == stage.Incoming && value.Slot >= 0)))
            {
                return false;
            }

            var direct = stage.Arguments.Select(a => a.Value).OfType<LinearBinding>().ToArray();
            if (direct.Any(v => v == stage.Incoming && v.Register != 0 && Array.FindIndex(stage.Arguments, a => a.Value == v) != v.Register)
                || direct.Count(v => v.Slot < 0 || v == stage.Incoming && !v.Resident) > 1
                || constructs.Length > 0 && direct.Any(value => value == stage.Incoming && !value.Payload && !value.Resident)
                || constructs.Length > 0 && stage.Incoming is { Payload: true } && Array.IndexOf(stage.Arguments, constructs[0]) == 0
                || stage.Incoming is { Slot: >= 0, Resident: false, Payload: false } && constructs is [{ Closure: not null }])
            {
                return false;
            }

            var deferred = values.Where(v => v.First == index && (v.Parent is not null || v.Payload)).ToArray();
            if (deferred.Length != 1)
            {
                return deferred.Length == 0;
            }

            var field = deferred[0];

            return field.Slot >= 0 || stage.Arguments.Count(argument => argument.Value == field) == 1
                && constructs.All(item => item.Closure is not null || field.Payload)
                && (field.Payload || stage.Incoming is not { Slot: >= 0 } && stage.Incoming?.Last < index)
                || constructs is [{ Fields: [.., var last] }] && last.Value == field && !direct.Contains(field);
        }


        private void EmitCheckedLinearFrame(
            int arity,
            List<LinearStage> stages,
            List<LinearBinding> values,
            int frame,
            Term? result
        )
        {
            EmitBranchFrame(arity, frame - arity);
            var at = location;
            foreach (var stage in stages.AsEnumerable().Reverse())
            {
                if (stage.Check is not null && !stage.Proved)
                {
                    stage.Failure = Label();
                }
            }

            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var incoming = stage.Incoming;
                if (stage.Check is { } check)
                {
                    EmitLinearCheck(stage, i, check);
                }

                bool save = incoming is { Resident: false, Payload: false, Slot: >= 0 };
                int live = incoming is { Resident: false } && (save || incoming.First == i) ? 1 : 0;
                int words = stage.Arguments.Sum(operand => operand.Words) + (stage.Build?.Words ?? 0);
                if (stage.Arguments.Any(a => a.Closure is not null))
                {
                    owner.EmitClosureAllocation(words, live, 1);
                }
                else if (words > 0)
                {
                    EmitOwnedRecordHeap(words, live);
                }

                var projection = values.FirstOrDefault(value => value.First == i && (value.Parent is not null || value.Payload));
                int deferredRegister = -1;
                if (stage.Build?.Fields is { } tuple)
                {
                    EmitTuple(tuple, YRegisterTag, stage.Built!.Slot);
                }

                var x = new List<(int Destination, int Source)>();
                var y = new List<(int Destination, int Source)>();
                var constants = new List<(int Destination, Term Value)>();
                for (int j = 0; j < stage.Arguments.Length; j++)
                {
                    var argument = stage.Arguments[j];
                    if (argument.Closure is { } closure)
                    {
                        EmitOrderedCapture(closure, j);
                    }
                    else if (argument.Fields is { } items)
                    {
                        int scratch = save || incoming is { Payload: true, First: var first } && first == i ? 1 : 0;
                        int destination = scratch == 1 && j == 0 ? 1 : j;
                        for (int k = items.Length - 1; k >= 0; k--)
                        {
                            var item = items[k];
                            if (item.Fields is { } fields)
                            {
                                EmitTuple(fields, XRegisterTag, scratch);
                            }
                            else if (projection is not null && item.Value == projection && deferredRegister < 0)
                            {
                                Materialize(scratch);
                            }

                            owner.instructions.WriteByte(PutList);
                            if (item.Fields is not null)
                            {
                                owner.Operand(XRegisterTag, scratch);
                            }
                            else
                            {
                                EmitOperand(item);
                            }

                            if (k == items.Length - 1)
                            {
                                owner.LiteralOperand(argument.Tail!);
                            }
                            else
                            {
                                owner.Operand(XRegisterTag, scratch);
                            }

                            owner.Operand(XRegisterTag, k == 0 ? destination : scratch);
                        }

                        if (destination != j)
                        {
                            x.Add((j, destination));
                        }
                    }
                }

                if (projection is not null && deferredRegister < 0)
                {
                    Materialize(Array.FindIndex(stage.Arguments, operand => operand.Value == projection));
                }

                if (save)
                {
                    SaveOutgoingX(0, incoming!.Slot);
                }

                for (int j = 0; j < stage.Arguments.Length; j++)
                {
                    var argument = stage.Arguments[j];
                    if (argument.Literal is { } constant)
                    {
                        constants.Add((j, constant));
                    }
                    else if (argument.Value is { } value)
                    {
                        if (value.Slot < 0 || value == incoming && save)
                        {
                            int source = value == projection ? deferredRegister : value.Register;
                            if (j != source)
                            {
                                x.Add((j, source));
                            }
                        }
                        else if (i != 0 || words != 0 || j >= arity || !ReferenceEquals(values[j], value))
                        {
                            y.Add((j, value.Slot));
                        }
                    }
                }

                bool tail = i == stages.Count - 1 && result is null;
                var retired = values.Where(value => value.Last == i && value.Slot >= 0
                        && (!save || value.Slot != incoming!.Slot))
                    .Select(value => value.Slot).Order().ToArray();
                owner.EmitOrderedTailMoves(
                    x,
                    constants,
                    y,
                    tail ? null : retired
                );
                if (stage.Append is { } append)
                {
                    owner.EmitArithmeticLine(append.SourceLine, ref at);
                    EmitAppend();
                }
                else if (stage.Call is { } call)
                {
                    if (tail)
                    {
                        EmitPreparedFrameTail(new EntryCall(
                            call,
                            call.Module,
                            [],
                            []
                        ), at, frame);
                    }
                    else
                    {
                        at = EmitBranchCall(call, at);
                    }
                }
                else
                {
                    owner.EmitConstant(result!, 0);
                    owner.EmitFrameReturn(frame);
                }

                void Materialize(int output)
                {
                    var value = projection!;
                    bool fromX = value.Payload && value.Start == i;
                    int source = value.Parent?.Slot ?? (fromX ? 0 : value.Slot);
                    owner.Op(GetTupleElement, fromX ? XRegisterTag : YRegisterTag, source);
                    owner.Operand(BeamWire.UnsignedTag, value.Payload ? 1 : value.Field);
                    deferredRegister = value.Slot < 0 ? output : value.Slot;
                    owner.Operand(value.Slot < 0 ? XRegisterTag : YRegisterTag, deferredRegister);
                }

                void EmitTuple(LinearOperand[] fields, int kind, int register)
                {
                    owner.EmitTupleHeader(kind, fields.Length, register);
                    foreach (var item in fields)
                    {
                        EmitOperand(item);
                    }
                }

                void EmitOperand(LinearOperand operand)
                {
                    if (operand.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else if (operand.Value is { } value)
                    {
                        if (value == incoming && save || value.Slot < 0)
                        {
                            owner.Operand(XRegisterTag, value == projection ? deferredRegister : value.Register);
                        }
                        else
                        {
                            owner.Operand(YRegisterTag, value.Slot);
                        }
                    }
                }
            }

            foreach (var stage in stages.AsEnumerable().Reverse())
            {
                if (stage.Failure == 0)
                {
                    continue;
                }

                Mark(stage.Failure);
                var check = stage.Check!;
                owner.EmitLine(new(check.PreprocessorFile ?? location.File, check.SourceLine));
                if (check.Value is Expr.Variable)
                {
                    owner.Op(BadMatch, YRegisterTag, stage.Matched!.Slot);
                }
                else
                {
                    owner.Op(BadMatch, XRegisterTag, 0);
                }
            }
        }

        private void EmitLinearCheck(LinearStage stage, int index, Expr.Match check)
        {
            int failure = stage.Failure;
            var selected = stage.Matched!;
            switch (check.Pattern)
            {
                case Erlang.Pattern.Literal literal:
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(literal.Value);
                    break;
                case Erlang.Pattern.List:
                    owner.EmitNonemptyList(0, failure);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.EmitNonemptyList(2, failure);
                    break;
                case Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple:
                    if (check.Value is Expr.Variable)
                    {
                        owner.EmitRecordTest(
                            failure,
                            YRegisterTag,
                            selected.Slot,
                            tag,
                            tuple.Items.Count
                        );
                        int child = 0;
                        for (int i = 1; i < tuple.Items.Count; i++)
                        {
                            if (tuple.Items[i] is not Erlang.Pattern.Tuple inner)
                            {
                                continue;
                            }

                            int slot = stage.Children[child++].Slot;
                            owner.Op(GetTupleElement, YRegisterTag, selected.Slot);
                            owner.Operand(BeamWire.UnsignedTag, i);
                            owner.Operand(YRegisterTag, slot);
                            if (inner.Items[0] is Erlang.Pattern.Literal { Value: Atom name })
                            {
                                owner.EmitRecordTest(
                                    failure,
                                    YRegisterTag,
                                    slot,
                                    name,
                                    inner.Items.Count
                                );
                            }
                            else
                            {
                                owner.Op(IsTuple, LabelTag, failure);
                                owner.Operand(YRegisterTag, slot);
                                owner.Op(TestArity, LabelTag, failure);
                                owner.Operand(YRegisterTag, slot);
                                owner.Operand(BeamWire.UnsignedTag, inner.Items.Count);
                            }
                        }
                    }
                    else
                    {
                        if (selected.Payload && selected.First > index)
                        {
                            SaveOutgoingX(0, selected.Slot);
                        }

                        if (!stage.Proved)
                        {
                            owner.EmitRecordTest(
                                failure,
                                XRegisterTag,
                                0,
                                tag,
                                tuple.Items.Count
                            );
                        }

                        if (!selected.Payload)
                        {
                            owner.EmitTuplePart(0, 1, 1);
                            owner.EmitNonemptyList(1, failure);
                            owner.EmitListParts(
                                1,
                                YRegisterTag,
                                selected.Slot,
                                XRegisterTag,
                                1
                            );
                            owner.EmitNilTest(XRegisterTag, 1, failure);
                        }
                    }

                    break;
            }
        }
    }
}
