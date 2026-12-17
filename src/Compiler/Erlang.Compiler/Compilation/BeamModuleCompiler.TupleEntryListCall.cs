using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitConsumedTupleArguments(int first, int[] fields)
        {
            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < fields.Length; i++)
            {
                int register = first + (i + 1) % fields.Length;
                owner.EmitTuplePart(first, fields[i], register);
                if (first + i != register)
                {
                    moves.Add((first + i, register));
                }
            }

            owner.EmitOrderedTailMoves(moves, []);
        }

        private bool TryEmitTupleExpansionTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Variable context, Pattern.Tuple items], Body: Expr.Call expand },
                {
                    Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right],
                    Body: Expr.Call { Arguments: [var literal, Expr.List { Tail: null, Items: var fields }] } pair
                }
            ] || items.Items.Count < 2 || items.Items.Count + 1 >= FirstReservedXRegister
                || items.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(left, right) || !MatchesVariables(fields, left, right)
                || !TryFoldSourceConstant(literal, out var prefix)
                || !TryResolveOrdinaryCallTarget(expand, out var target) || !TryResolveOrdinaryCallTarget(pair, out var fallback))
            {
                return false;
            }

            Pattern.Variable[] arguments = [context, .. items.Items.Cast<Pattern.Variable>()];
            if (!DistinctBindings(arguments) || !MatchesVariables(expand.Arguments, arguments))
            {
                return false;
            }

            int retry = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                items.Items.Count,
                retry
            );
            EmitConsumedTupleArguments(1, Enumerable.Range(0, items.Items.Count).ToArray());
            EmitRegisterTailTarget(expand with { Module = target }, arguments.Length);

            Mark(retry);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(prefix, 0);
            EmitRegisterTailTarget(pair with { Module = fallback }, 2);

            return true;
        }

        private bool TryEmitTaggedPrefixCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister || function.Clauses.Count < 3)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, (Term Prefix, Expr.Call Call)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }, ..],
                        Body: Expr.Binary { Operator: ErlangOperators.Append, Left: var head, Right: Expr.Call call }
                    }
                    || !HasOrdinaryClosedTryTarget(call) || !TryFoldSourceConstant(head, out var prefix)
                    || prefix is not Cons || !arms.TryAdd(tag, (prefix, call)))
                {
                    return false;
                }

                var rest = prefix;
                while (rest is Cons cell)
                {
                    rest = cell.Tail;
                }
                if (rest is not Nil)
                {
                    return false;
                }

                var inputs = row.Patterns.Skip(1).OfType<Pattern.Variable>().ToArray();
                if (inputs.Length != function.Arity - 1 || !DistinctBindings(inputs) || !MatchesVariables(call.Arguments, inputs))
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            var labels = arms.Keys.Reverse().ToDictionary(key => key, _ => Label());
            EmitAtomMatrixSelection(0, failure, arms.Keys.Select(key => (key, labels[key])));
            var previous = location;
            foreach (var (tag, arm) in arms.Reverse())
            {
                Mark(labels[tag]);
                EmitFrameAllocation(function.Arity, 0);
                for (int i = 1; i < function.Arity; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i,
                        XRegisterTag,
                        i - 1
                    );
                }

                previous = EmitBranchCall(arm.Call, previous);
                if (AppendPrefix(new Expr.Literal(arm.Prefix)) is { } items)
                {
                    EmitOwnedRecordHeap(items.Count * ConsHeapWords, 1);
                    for (int i = items.Count - 1; i >= 0; i--)
                    {
                        var item = (Expr.Literal)items[i];
                        EmitBranchCons(() => owner.LiteralOperand(item.Value), 0, 0);
                    }
                    owner.EmitFrameReturn(0);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(arm.Prefix, 0);
                    EmitAppendTail(0);
                }
            }

            return true;
        }

        private bool TryEmitTupleFieldListTail(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || recursiveClosure is not (null or { SelfName: null, CaptureCount: 0, GuardFailure: null }
                    or { SelfName: null, CaptureCount: 0, EntryPatternFailure: true })
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Tuple first, Pattern.Tuple second],
                        Body: Expr.Call { Arguments: [var constant, Expr.List { Tail: null, Items: [var head, ..] } list] } tail
                    }] || list.Items.Count < 2 || list.Items.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(tail, out var module) || !TryFoldSourceConstant(constant, out var prefix))
            {
                return false;
            }

            // An alias shared between fields adds an equality edge. Leave
            // those patterns and any nested tests to the full matcher.
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!ReadFields(first, out var left) || !ReadFields(second, out var right))
            {
                return false;
            }

            var inputs = head is Expr.Call nested ? nested.Arguments : new[] { head };
            if (inputs.Count == 0 || inputs.Count >= FirstReservedXRegister
                || head is Expr.Call invoke && !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadIndices(inputs, left) is not { } arguments || ReadIndices(list.Items.Skip(1), right) is not { } fields)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                first.Items.Count,
                failure
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                second.Items.Count,
                failure
            );

            // Save only the tuple whose fields are needed after the call.
            // The final field consumes the original X root. Schedule cycles
            // with the same parallel move planner as ordinary arguments.
            var at = location;
            if (head is Expr.Call call)
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitConsumedTupleArguments(0, arguments);
                at = EmitBranchCall(call, at);
            }

            bool stacked = head is Expr.Call;
            EmitOwnedRecordHeap(list.Items.Count * ConsHeapWords, stacked ? 1 : 2);
            if (!stacked)
            {
                owner.EmitTuplePart(0, arguments[0], 0);
            }

            var sources = new int[list.Items.Count];
            for (int i = 0; i < fields.Length; i++)
            {
                int destination = stacked ? i + 1 : i + 1 == fields.Length ? 1 : i + 2;
                sources[i + 1] = destination;
                owner.EmitTuplePart(
                    stacked ? 0 : 1,
                    fields[i],
                    destination,
                    stacked ? YRegisterTag : XRegisterTag
                );
            }

            int? partial = null;
            for (int i = sources.Length - 1; i >= 0; i--)
            {
                int destination = stacked ? Math.Max(i, 1) : 1;
                EmitBranchCons(() => owner.Operand(XRegisterTag, sources[i]), partial, destination);
                partial = destination;
            }
            owner.EmitConstant(prefix, 0);
            if (stacked)
            {
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    module,
                    [],
                    []
                ), at, 1);
            }
            else
            {
                EmitRegisterTailTarget(tail with { Module = module }, tail.Arguments.Count);
            }

            return true;

            bool ReadFields(Pattern.Tuple tuple, out Dictionary<string, int> indices)
            {
                indices = new(StringComparer.Ordinal);
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        continue;
                    }

                    if (tuple.Items[i] is not Pattern.Variable field || !names.Add(field.Name))
                    {
                        return false;
                    }

                    indices.Add(field.Name, i);
                }

                return true;
            }

            static int[]? ReadIndices(IEnumerable<Expr> values, Dictionary<string, int> fields)
            {
                var indices = new List<int>();
                foreach (var value in values)
                {
                    if (value is not Expr.Variable field || !fields.TryGetValue(field.Name, out int index))
                    {
                        return null;
                    }

                    indices.Add(index);
                }

                return indices.ToArray();
            }
        }

        private bool TryEmitTupleEntryListCall(Clause clause, int failure)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Tuple tuple],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Pattern.Variable list, Value: Expr.List { Tail: null } value },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable result,
                            Value: Expr.Call { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false } call
                        },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                        ]
                    }
                }
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || returned.Name != result.Name)
            {
                return false;
            }

            var fields = tuple.Items.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. fields, list, result]))
            {
                return false;
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < fields.Length; index++)
            {
                // The final projection may overwrite the tuple after all other fields are read.
                inputs.Add(fields[index].Name, index + 1 == fields.Length ? 0 : index + 1);
            }

            const string produced = "\0tuple-entry-list-bif";
            Expr.Call? producer = null;
            var items = new Expr[value.Items.Count];
            var readFields = new HashSet<string>(StringComparer.Ordinal);
            for (int index = 0; index < items.Length; index++)
            {
                Expr item = value.Items[index];
                if (item is Expr.Variable field && inputs.ContainsKey(field.Name))
                {
                    items[index] = field;
                    readFields.Add(field.Name);
                }
                else if (producer is null && item is Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Function: AutoImportNames.Self or AutoImportNames.Node, Arguments.Count: 0
                } bif && owner.ResolvesErlangBif(bif))
                {
                    producer = bif;
                    items[index] = new Expr.Variable(produced);
                }
                else
                {
                    return false;
                }
            }

            if (producer is null || readFields.Count != fields.Length)
            {
                return false;
            }

            var arguments = new Expr[call.Arguments.Count];
            int listUses = 0;
            for (int index = 0; index < arguments.Length; index++)
            {
                Expr argument = call.Arguments[index];
                if (argument is Expr.Variable operand && operand.Name == list.Name)
                {
                    arguments[index] = value with { Items = items };
                    listUses++;
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out Term constant))
                {
                    arguments[index] = new Expr.Literal(constant);
                }
                else
                {
                    return false;
                }
            }

            inputs.Add(produced, fields.Length);
            if (listUses != 1 || ReadCallArgumentConstructions(
                arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs
            ) is not { Moves.Count: 0, Loads.Count: 0 } plan)
            {
                return false;
            }

            owner.EmitTupleCheck(0, fields.Length, failure);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, plan.Constructions.Sum(construction => construction.HeapWords));
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = 0; index < fields.Length; index++)
            {
                owner.EmitTuplePart(0, index, inputs[fields[index].Name]);
            }

            // self/0 and node/0 preserve X registers and do not need a line or a heap check.
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, producer.Function, 0));
            owner.Operand(XRegisterTag, fields.Length);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            owner.EmitCallLine(call, location);
            owner.EmitStaticRemoteCall(call);

            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn();

            return true;
        }
    }
}
