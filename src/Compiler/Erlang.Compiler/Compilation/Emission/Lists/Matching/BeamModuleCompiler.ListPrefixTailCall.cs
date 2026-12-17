using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (int Register, Term[] Heads)? ReadRegisterAppendPrefix(Clause clause, Expr.Call call)
        {
            if (call.Arguments is not [Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var prefix,
                    Right: Expr.Variable { Name: not VariableScopeNames.Wildcard } tail
                }]
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term list))
            {
                return null;
            }

            var heads = new List<Term>(4);
            while (list is Cons cell && heads.Count < 4)
            {
                heads.Add(cell.Head);
                list = cell.Tail;
            }

            if (list is not Nil)
            {
                return null;
            }

            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable binding && binding.Name == tail.Name)
                {
                    return (index, heads.ToArray());
                }
            }

            return null;
        }

        private void EmitRegisterAppendPrefix(Expr.Call target, int tail, Term[] heads)
        {
            if (heads.Length == 0)
            {
                if (tail != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        tail,
                        XRegisterTag,
                        0
                    );
                }
            }
            else
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, heads.Length * ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, tail + 1);
                for (int index = heads.Length - 1; index >= 0; index--)
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(heads[index]);
                    owner.Operand(XRegisterTag, tail);
                    owner.Operand(XRegisterTag, 0);
                    tail = 0;
                }
            }

            EmitRegisterTailTarget(target, 1);
        }

        private static (int? Register, Term? Value)[]? ReadRegisterTailList(Clause clause, Expr.Call call)
        {
            if (call.Arguments is not [Expr.List { Tail: null, Items.Count: > 0 } list]
                || AttributeLiteral.TryNormalizeConstant(list, out _))
            {
                return null;
            }

            var elements = new (int? Register, Term? Value)[list.Items.Count];
            for (int index = 0; index < list.Items.Count; index++)
            {
                Expr item = list.Items[index];
                if (item is Expr.Variable { Name: not VariableScopeNames.Wildcard } variable)
                {
                    int register = 0;
                    while (register < clause.Patterns.Count
                        && (clause.Patterns[register] is not Pattern.Variable binding || binding.Name != variable.Name))
                    {
                        register++;
                    }

                    if (register == clause.Patterns.Count)
                    {
                        return null;
                    }

                    elements[index] = (register, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term value))
                {
                    elements[index] = (null, value);
                }
                else
                {
                    return null;
                }
            }

            return elements;
        }

        private void EmitRegisterTailList(Expr.Call call, (int? Register, Term? Value)[] elements, bool heapChecked = false)
        {
            var remaining = new Dictionary<int, int>();
            foreach (var (register, _) in elements)
            {
                if (register is int input)
                {
                    remaining[input] = remaining.GetValueOrDefault(input) + 1;
                }
            }

            int lastRegister = Array.FindLastIndex(elements, element => element.Register.HasValue);
            int consCount = lastRegister + 1;
            Term literalTail = Cons.From(elements.Skip(consCount).Select(element => element.Value!));
            int live = remaining.Keys.Max() + 1;
            if (!heapChecked)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, consCount * ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, live);
            }
            int? tail = null;
            for (int index = lastRegister; index >= 0; index--)
            {
                var (register, value) = elements[index];
                if (register is int input)
                {
                    if (--remaining[input] == 0)
                    {
                        remaining.Remove(input);
                    }

                    owner.Op(PutList, XRegisterTag, input);
                }
                else
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(value!);
                }

                if (tail is int previous)
                {
                    owner.Operand(XRegisterTag, previous);
                }
                else
                {
                    owner.LiteralOperand(literalTail);
                }

                int destination = !remaining.ContainsKey(0) ? 0
                    : register is int reusable && !remaining.ContainsKey(reusable) ? reusable
                    : tail ?? live;
                owner.Operand(XRegisterTag, destination);
                tail = destination;
            }

            EmitRegisterTailTarget(call, 1);
        }

        private static (int Register, Atom Tag)? ReadRegisterTupleTail(Clause clause, Expr.Call call)
        {
            if (clause.Patterns.Count != call.Arguments.Count)
            {
                return null;
            }

            var bindings = new HashSet<string>(StringComparer.Ordinal);
            (int Register, Atom Tag)? result = null;
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } parameter
                    && call.Arguments[index] is Expr.Variable argument
                    && parameter.Name == argument.Name && bindings.Add(parameter.Name))
                {
                    continue;
                }

                if (result is not null
                    || clause.Patterns[index] is not Pattern.Tuple
                    {
                        Items: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } first,
                            Pattern.Variable { Name: not VariableScopeNames.Wildcard } second]
                    }
                    || call.Arguments[index] is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag }, Expr.Variable field,
                            Expr.List { Items: [Expr.Variable item], Tail: null }]
                    }
                    || first.Name != field.Name || second.Name != item.Name
                    || !bindings.Add(first.Name) || !bindings.Add(second.Name))
                {
                    return null;
                }

                result = (index, tag);
            }

            return result;
        }

        private void EmitRegisterTupleTail(Expr.Call call, int register, Atom tag)
        {
            int arity = call.Arguments.Count;
            owner.Op(TestHeap, BeamWire.UnsignedTag, 4 + ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, arity);
            owner.EmitTuplePart(register, 0, arity);
            owner.EmitTuplePart(register, 1, register);
            owner.Op(PutList, XRegisterTag, register);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, register);
            owner.EmitTagMatchTuple(
                register,
                (AtomTag, owner.Intern(tag.Name)),
                (XRegisterTag, arity),
                (XRegisterTag, register)
            );
            EmitRegisterTailTarget(call, arity);
        }

        private bool TryEmitSharedConsIdentityTail(FunctionDefinition function)
        {
            var clauses = function.Clauses;
            if (function.Arity != 1 || clauses.Count < 3 || clauses[^1] is not
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returned }
                || fallback.Name == VariableScopeNames.Wildcard || fallback.Name != returned.Name)
            {
                return false;
            }

            var keys = new HashSet<Term>();
            Expr.Call? target = null;
            foreach (Clause clause in clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Pattern.List
                        {
                            Items: [Pattern.Literal { Value: Atom or Integer } key],
                            Tail: Pattern.Variable tail
                        }
                    ], Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] } call
                    }
                    || tail.Name == VariableScopeNames.Wildcard || tail.Name != input.Name
                    || target is not null && target.Function != call.Function
                    || !keys.Add(key.Value))
                {
                    return false;
                }

                target = call;
            }

            if (!entries.ContainsKey((target!.Function, 1)))
            {
                return false;
            }

            int selected = Label();
            int rejected = Label();
            owner.EmitNonemptyList(0, rejected);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            var order = Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
            owner.EmitMembershipSelect(1, rejected, keys.Order(order).Select(key => (key, selected)));
            Mark(selected);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitRegisterTailTarget(target, 1);
            Mark(rejected);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCallInsideTailList(Expr body, (Pattern.Variable Variable, int Register)[] inputs)
        {
            if (body is not Expr.Call { Arguments: [Expr.List { Tail: null } list] } tail
                || !TryResolveOrdinaryCallTarget(tail, out string? module)
                || list.Items.OfType<Expr.Call>().ToArray() is not [var producer])
            {
                return false;
            }

            int producerIndex = Array.IndexOf(list.Items.ToArray(), producer);
            var parameters = Enumerable.Repeat(VariableScopeNames.Wildcard,
                inputs.Select(input => input.Register + 1).DefaultIfEmpty(0).Max()).ToArray();
            foreach (var (variable, register) in inputs)
            {
                parameters[register] = variable.Name;
            }

            Expr.Call resolved = owner.ResolveImportedCall(producer, entries);
            EntryCall? first = ReadEntryCall(producer, parameters);
            if (first is null && resolved is
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Function: AutoImportNames.PidToList, Arguments: [Expr.Variable input]
                }
                && (resolved.Module == ErlangModuleNames.Module || !entries.ContainsKey((resolved.Function, 1))
                    && owner.ResolveExternalModule(resolved.Function, 1) == ErlangModuleNames.Module)
                && Array.IndexOf(parameters, input.Name) is >= 0 and var source)
            {
                first = new EntryCall(
                    resolved,
                    ErlangModuleNames.Module,
                    source == 0 ? [] : [(0, source)],
                    []
                );
            }

            if (first is null)
            {
                return false;
            }

            var elements = new (int Register, Term? Literal)[list.Items.Count];
            var saved = new List<int>();
            for (int index = 0; index < list.Items.Count; index++)
            {
                Expr item = list.Items[index];
                if (ReferenceEquals(item, producer))
                {
                    elements[index] = (-1, null);
                }
                else if (item is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard
                    && Array.IndexOf(parameters, variable.Name) is >= 0 and var register)
                {
                    elements[index] = (register, null);
                    if (!saved.Contains(register))
                    {
                        saved.Add(register);
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term literal))
                {
                    elements[index] = (-1, literal);
                }
                else
                {
                    return false;
                }
            }

            saved.Sort();
            int frame = saved.Count;
            int live = Math.Max(EntryCallLiveCount(first, parameters), saved.DefaultIfEmpty(-1).Max() + 1);
            EmitFrameAllocation(live, frame);
            for (int index = frame - 1; index >= 0; index--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved[index],
                    YRegisterTag,
                    frame - index - 1
                );
            }

            EmitEntryCall(first);
            int last = Array.FindLastIndex(elements, element => element.Literal is null);
            Term literalTail = Cons.From(elements.Skip(last + 1).Select(element => element.Literal!));
            owner.Op(TestHeap, BeamWire.UnsignedTag, (last + 1) * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = last; index >= 0; index--)
            {
                var (register, literal) = elements[index];
                owner.instructions.WriteByte(PutList);
                if (literal is not null)
                {
                    owner.LiteralOperand(literal);
                }
                else if (register >= 0)
                {
                    owner.Operand(YRegisterTag, frame - saved.IndexOf(register) - 1);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                if (index == last)
                {
                    owner.LiteralOperand(literalTail);
                }
                else
                {
                    owner.Operand(XRegisterTag, index + 1 > producerIndex ? 1 : 0);
                }

                owner.Operand(XRegisterTag, index > producerIndex ? 1 : 0);
            }

            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), CallLocation(first.Call, location), frame);

            return true;
        }

        private void EmitRegisterTailCall(EntryCall tail, BeamSourceLocation? previous = null)
        {
            tail = PrepareStackFreeTailThrow(tail);
            EmitEntryCallArguments(tail);
            EmitRegisterTailTarget(tail.Call with { Module = tail.Module }, tail.Call.Arguments.Count, previous);
        }

        private void EmitRegisterTailTarget(Expr.Call call, int arity, BeamSourceLocation? previous = null)
        {
            if (call.Module is null)
            {
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, arity);
                owner.Operand(LabelTag, entries[(call.Function, arity)]);
            }
            else
            {
                MarkValueMapDefault(call, call);
                owner.EmitCallLine(call, IsRecursiveListGeneratorFailure(call) ? owner.lastEmittedLine : previous ?? location);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, arity);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module, call.Function, arity));
            }
        }

        private bool TryEmitListResultTailCall(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    { Module: null, DynamicRemote: false } output
                } clause]
                || !HasUnconditionalParameters(clause) || output.Arguments.Count != function.Arity
                || output.Arguments[^1] is not Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module),
                    DynamicRemote: false,
                    Arguments: [Expr.List { Tail: null, Items.Count: > 0 } list]
                } input
                || !entries.TryGetValue((output.Function, function.Arity), out int target))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            int frame = function.Arity - 1;
            for (int index = 0; index < frame; index++)
            {
                if (parameters[index] == VariableScopeNames.Wildcard
                    || output.Arguments[index] is not Expr.Variable forwarded || forwarded.Name != parameters[index])
                {
                    return false;
                }
            }

            var registers = new int[list.Items.Count];
            for (int index = 0; index < registers.Length; index++)
            {
                if (list.Items[index] is not Expr.Variable { Name: not VariableScopeNames.Wildcard } item
                    || (registers[index] = Array.IndexOf(parameters, item.Name)) < 0)
                {
                    return false;
                }
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
            owner.Operand(BeamWire.UnsignedTag, registers.Length * ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            for (int index = frame - 1; index >= 0; index--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    index,
                    YRegisterTag,
                    frame - index - 1
                );
            }

            for (int index = registers.Length - 1; index >= 0; index--)
            {
                bool first = index == registers.Length - 1;
                int register = registers[index];
                if (!first && register == 0)
                {
                    owner.Op(PutList, YRegisterTag, frame - 1);
                }
                else
                {
                    owner.Op(PutList, XRegisterTag, register);
                }

                if (first)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitCallLine(input, location);
            owner.EmitStaticRemoteCall(input);
            foreach (int destination in IndependentCallMoveOrder(function.Arity))
            {
                if (destination == frame)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        destination
                    );
                }
                else
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        frame - destination - 1,
                        XRegisterTag,
                        destination
                    );
                }
            }

            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, target);
            owner.Operand(BeamWire.UnsignedTag, frame);

            return true;
        }

        private bool TryEmitSingletonListTailCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false } call
                } clause]
                || !HasUnconditionalParameters(clause) || call.Arguments.Count != function.Arity)
            {
                return false;
            }

            int wrapped = -1;
            for (int index = 0; index < call.Arguments.Count; index++)
            {
                var parameter = (Pattern.Variable)clause.Patterns[index];
                if (parameter.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                if (call.Arguments[index] is Expr.List { Items: [Expr.Variable value], Tail: null }
                    && value.Name == parameter.Name && wrapped < 0)
                {
                    wrapped = index;
                }
                else if (call.Arguments[index] is not Expr.Variable forwarded || forwarded.Name != parameter.Name)
                {
                    return false;
                }
            }

            if (wrapped < 0)
            {
                return false;
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Op(PutList, XRegisterTag, wrapped);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, wrapped);
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module, call.Function, function.Arity));

            return true;
        }

        private sealed record ProjectedListCall(
            Expr.Call Target,
            Term Constant,
            int Width,
            Atom? Key,
            bool IncludeKey
        );

        // Group constructor columns before allocating any destinations. On a
        // failed shape or key test the original selector must still be live.
        private bool TryEmitProjectedListDispatch(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not (null or { SelfName: null, CaptureCount: 1, GuardFailure: null })
                || function.Arity is not (2 or 3) || function.Clauses is not [var first, .., { Guard: null } fallback]
                || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            bool separate = function.Arity == 3;
            int selector = !separate && first.Patterns[0] is Pattern.Tuple ? 0 : 1;
            var original = (Pattern.Variable)fallback.Patterns[selector];
            if (recursiveClosure is not null && (selector != 0 || separate) || IsWildcard(original) || fallback.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, var rejected] }]
                } reject || !entries.ContainsKey((reject.Function, 1)))
            {
                return false;
            }

            if (separate)
            {
                if (rejected is not Expr.Tuple pair || !MatchesVariables(pair.Items, original, (Pattern.Variable)fallback.Patterns[2]))
                {
                    return false;
                }
            }
            else if (rejected is not Expr.Variable bad || bad.Name != original.Name)
            {
                return false;
            }

            if (!separate && selector == 1 && TryEmitGuardedListContinuation(function, Reject))
            {
                return true;
            }

            var rows = new List<ProjectedListCall>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Guard is not null || clause.Patterns[1 - selector] is not Pattern.Variable context
                    || clause.Body is not Expr.Call
                    {
                        Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                        Arguments: [Expr.Variable sink, var literal, Expr.List { Items: var items, Tail: null }]
                    } target || context.Name != sink.Name || !AttributeLiteral.TryNormalizeConstant(literal, out var constant))
                {
                    return false;
                }

                IReadOnlyList<Pattern> fields;
                if (separate)
                {
                    fields = [clause.Patterns[1], clause.Patterns[2]];
                }
                else if (clause.Patterns[selector] is Pattern.Tuple tuple)
                {
                    fields = tuple.Items;
                }
                else
                {
                    return false;
                }

                if (fields.Count < 2 || fields.Count + function.Arity >= FirstReservedXRegister)
                {
                    return false;
                }

                var values = new List<Pattern.Variable>();
                Pattern leading = fields[0];
                bool includeKey = leading is AliasPattern;
                if (leading is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out leading))
                    {
                        return false;
                    }

                    values.Add(binding);
                }

                Atom? key = (leading as Pattern.Literal)?.Value as Atom;
                if (key is null && (separate || includeKey))
                {
                    return false;
                }

                foreach (var field in fields.Skip(key is null ? 0 : 1))
                {
                    if (field is not Pattern.Variable value)
                    {
                        return false;
                    }

                    values.Add(value);
                }

                if (values.Count < 2 || !DistinctBindings([context, .. values]) || !MatchesVariables(items, [.. values]))
                {
                    return false;
                }

                rows.Add(new ProjectedListCall(
                    target,
                    constant,
                    fields.Count,
                    key,
                    includeKey
                ));
            }

            var groups = rows.GroupBy(row => row.Width).OrderByDescending(group => group.Key).ToArray();
            if (groups.Any(group => group.Count() > 1 && (group.Any(row => row.Key is null)
                || group.Select(row => row.Key).Distinct().Count() != group.Count()))
                || groups.Any(group => group.Any(row => row.IncludeKey) && !group.All(row => row.IncludeKey))
                || separate && rows.Count < 2)
            {
                return false;
            }

            int failure = Label();
            var labels = groups.Select(group => (Arity: group.Key, Label: groups.Length > 1 ? Label() : 0)).ToArray();
            if (!separate)
            {
                if (groups.Length == 1)
                {
                    EmitTupleArityGuard(selector, groups[0].Key, failure);
                }
                else
                {
                    owner.EmitTupleArityDispatch(failure, labels.Reverse().ToArray(), selector);
                }
            }

            for (int i = 0; i < groups.Length; i++)
            {
                if (labels[i].Label != 0)
                {
                    Mark(labels[i].Label);
                }

                var group = groups[i];
                int keyRegister = separate ? selector : function.Arity;
                if (!separate && group.First().Key is not null)
                {
                    owner.EmitTuplePart(selector, 0, keyRegister);
                }

                if (!separate && group.First().IncludeKey)
                {
                    for (int index = 1; index < group.Key; index++)
                    {
                        owner.EmitTuplePart(selector, index, keyRegister + index);
                    }
                }

                if (group.Count() == 1)
                {
                    var row = group.First();
                    if (row.Key is not null)
                    {
                        EmitExactInput(keyRegister, row.Key, failure);
                    }

                    EmitBody(row, row.Key);
                    continue;
                }

                // beam_ssa_share retains the first equivalent target in
                // switch order. Layout visits the distinct targets in reverse.
                var ordered = group.OrderBy(row => row.Key!, Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
                var blocks = ordered.GroupBy(row => (row.Target.Module, row.Target.Function, row.Constant, row.IncludeKey))
                    .Select(block => (Rows: block.ToArray(), Label: Label())).ToArray();
                EmitLiteralBranches(keyRegister, failure, blocks.SelectMany(block =>
                    block.Rows.Select(row => ((Term)row.Key!, block.Label))).ToArray());
                foreach (var block in blocks.Reverse())
                {
                    Mark(block.Label);
                    var row = block.Rows[0];
                    EmitBody(row, block.Rows.Length == 1 ? row.Key : null);
                }
            }

            Mark(failure);
            Reject();

            return true;

            void Reject()
            {
                EmitOwnedRecordHeap(separate ? 6 : 3, separate ? function.Arity : selector + 1);
                if (separate)
                {
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 2));
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason);
                owner.Operand(XRegisterTag, separate ? 0 : selector);
                EmitRegisterTailTarget(reject, 1);
            }

            void EmitBody(ProjectedListCall row, Atom? singleton)
            {
                int start = row.Key is null || row.IncludeKey ? 0 : 1;
                int count = row.Width - start;
                int words = count * ConsHeapWords;
                int scratch = separate ? 2 : selector;
                if (separate)
                {
                    EmitOwnedRecordHeap(words, function.Arity);
                }
                else if (row.IncludeKey)
                {
                    // The key and the remaining projections are live at
                    // the switch. The original tuple dies on the chosen edge.
                    EmitOwnedRecordHeap(words, row.Width + function.Arity);
                }
                else
                {
                    EmitOwnedRecordHeap(words, function.Arity);
                    for (int index = 0; index < count; index++)
                    {
                        int destination = index + 1 == count ? selector : function.Arity + index;
                        owner.EmitTuplePart(selector, start + index, destination);
                    }
                }

                int? tail = null;
                for (int index = count - 1; index >= 0; index--)
                {
                    int source = separate ? index + 1
                        : index + 1 == count && !row.IncludeKey ? selector : function.Arity + index;
                    if (index == 0 && row.IncludeKey && singleton is not null)
                    {
                        EmitBranchCons(() => owner.LiteralOperand(singleton), tail, 2);
                    }
                    else
                    {
                        EmitBranchCons(() => owner.Operand(XRegisterTag, source), tail, index == 0 ? 2 : scratch);
                    }

                    tail = scratch;
                }

                if (selector == 0)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                }

                owner.EmitConstant(row.Constant, 1);
                EmitRegisterTailTarget(row.Target, 3);
            }
        }

        private bool TryEmitGuardedListContinuation(FunctionDefinition function, Action reject)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [global::Erlang.Pattern.Variable { }, Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil }],
                    Body: Expr empty
                },
                {
                    Patterns: [Pattern.Variable context, Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest }],
                    Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable tested] } guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            DynamicRemote: false, Module: not (null or ErlangModuleNames.Module),
                            Arguments: [Expr.Variable receiver, Expr literal, Expr.List { Items: [Expr.Variable item], Tail: null }]
                        } effect,
                            Expr.Call { Module: null, DynamicRemote: false } recur
                        ]
                    }
                }, _]
                || !DistinctBindings(context, head, rest) || head.Name != tested.Name || !owner.ResolvesErlangBif(guard)
                || receiver.Name != context.Name || item.Name != head.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, context, rest) || !entries.ContainsKey((recur.Function, function.Arity))
                || !AttributeLiteral.TryNormalizeConstant(literal, out var constant)
                || !AttributeLiteral.TryNormalizeConstant(empty, out var done))
            {
                return false;
            }

            // Match the cons before nil. The failed head guard must retain
            // the whole list for the default clause. Only the call needs Y.
            int nil = Label();
            int failure = Label();
            owner.EmitNonemptyList(1, nil);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            EmitFrameAllocation(4, 2, ConsHeapWords);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            owner.EmitConstant(constant, 1);
            var at = EmitBranchCall(effect, location);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitBranchTail(recur, 2, at);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.EmitConstant(done, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            reject();

            return true;
        }

        private bool TryEmitTupleListTailCall(FunctionDefinition function)
        {
            if (function.Clauses.Count > 1)
            {
                return TryEmitProjectedListDispatch(function);
            }

            if (function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            Expr.Call? call = clause.Body as Expr.Call;
            Expr? constructed = null;
            if (clause.Body is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable binding, Value: var value }, Expr.Call tail]
                } && binding.Name != VariableScopeNames.Wildcard
                && tail.Arguments.LastOrDefault() is Expr.Variable result && result.Name == binding.Name
                && clause.Patterns.Cast<Pattern.Variable>().All(parameter => parameter.Name != binding.Name))
            {
                call = tail;
                constructed = value;
            }

            if (call is not { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false }
                || call.Arguments.Count == 0)
            {
                return false;
            }

            int destination = call.Arguments.Count - 1;
            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if ((constructed ?? call.Arguments[destination]) is not Expr.List
                {
                    Items: [Expr.Tuple tuple], Tail: null
                }
                || tuple.Items.Count < 2 || destination + tuple.Items.Count != parameters.Length
                || parameters.Contains(VariableScopeNames.Wildcard)
                || !call.Arguments.Take(destination).SequenceEqual(parameters.Take(destination).Select(name => new Expr.Variable(name)))
                || !tuple.Items.SequenceEqual(parameters.Skip(destination).Select(name => new Expr.Variable(name))))
            {
                return false;
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1 + ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.EmitTagMatchTuple(destination,
                Enumerable.Range(destination, tuple.Items.Count).Select(register => (XRegisterTag, register)).ToArray());
            owner.Op(PutList, XRegisterTag, destination);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, destination);
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module, call.Function, call.Arguments.Count));

            return true;
        }

        private bool TryEmitListPrefixTailCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [AliasPattern
                    {
                        Left: Pattern.List
                        {
                            Items: [Pattern.Variable first, Pattern.Variable second, Pattern.Variable third],
                            Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                        },
                        Right: Pattern.Variable input
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable initial,
                            Value: Expr.Call
                            {
                                Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                                Arguments: [var key, Expr.Variable collection, var defaultValue]
                            } lookup
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable computed,
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable left, Expr.Variable right, Expr.Variable previous]
                            } local
                        },
                    Expr.Call
                        {
                            Module: not (null or ErlangModuleNames.Module), DynamicRemote: false,
                            Arguments: [
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] },
                            Expr.Literal { Value: Atom module },
                            Expr.List { Items: [Expr.Variable original], Tail: null }
                        ]
                        } tail
                ]
                    }
                }] || !DistinctBindings(
                    first,
                    second,
                    third,
                    input,
                    initial,
                    computed
                )
                || collection.Name != third.Name || left.Name != first.Name || right.Name != second.Name
                || previous.Name != initial.Name || result.Name != computed.Name || original.Name != input.Name
                || !AttributeLiteral.TryNormalizeConstant(key, out Term lookupKey)
                || !AttributeLiteral.TryNormalizeConstant(defaultValue, out Term fallback)
                || !entries.TryGetValue((local.Function, 3), out int entry))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.Op(Allocate, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.MoveRegister(
                XRegisterTag,
                3,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(fallback, 2);
            owner.EmitConstant(lookupKey, 0);
            owner.EmitCallLine(lookup, location);
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(lookup.Module!, lookup.Function, 3));
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitCallLine(local, CallLocation(lookup, location));
            owner.EmitFieldCall(3, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3 + ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(module, 1);
            owner.EmitCallLine(tail, CallLocation(local, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(tail.Module!, tail.Function, 3));
            owner.Operand(BeamWire.UnsignedTag, 1);

            return true;
        }
    }
}
