using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedCallResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            return TryEmitSavedSelectorFallback(function)
                || TryEmitNestedMapArgument(function)
                || TryEmitOptionalMapAppend(function)
                || TryEmitSharedNestedListChoice(function);
        }

        private bool TryEmitSavedSelectorFallback(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal key], Body: Expr.Call tail },
                        {
                            Guard: null, Patterns: [Pattern.Variable saved],
                            Body: Expr.Case
                            {
                                Value: Expr.Call probe,
                                Clauses: [
                                {
                                    Patterns: [Pattern.Variable item],
                                    Guard: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable checkedItem] } test,
                                    Body: var result
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable other],
                                    Body: Expr.Variable fallback
                                }]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(saved, item) || saved.Name != fallback.Name || item.Name != checkedItem.Name
                || other.Name == saved.Name || !owner.ResolvesErlangBif(test) || TypeGuardOpcode(test) == 0
                || !TryFoldSourceConstant(result, out var literal)
                || ReadEntryCall(read, []) is not { } initial || ReadEntryCall(tail, []) is not { } success
                || ReadEntryCall(probe, []) is not { } check)
            {
                return false;
            }

            int failed = Label();
            int restore = Label();
            EmitBranchFrame(0, 1);
            EmitEntryCall(initial);
            var at = CallLocation(read, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            EmitEntryCallArguments(success);
            EmitPreparedFrameTail(success, at, 1);
            Mark(failed);
            EmitEntryCall(check, at);
            owner.Op(TypeGuardOpcode(test), LabelTag, restore);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(literal, 0);
            owner.EmitFrameReturn(1);
            Mark(restore);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitNestedMapArgument(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Map { Base: null } map },
                            Expr.Call tail]
                    }
                }]
                || !DistinctBindings(input, binding) || !TryResolveOrdinaryCallTarget(tail, out var module)
                || module is null or ErlangModuleNames.Module || tail.Arguments.Count >= FirstReservedXRegister
                || LocalFunctionEntries.Walk(map).OfType<Expr.Map>().Where(item => item.Base is not null).ToArray()
                    is not [{ Base: Expr.Variable source, Fields.Count: > 0, FailureSourceLine: > 0 } update]
                || source.Name != input.Name || LocalFunctionEntries.Walk(map).OfType<Expr.Variable>().Count() != 1
                || update.Fields.Any(field => field.Exact || !TryFoldSourceConstant(field.Value, out _))
                || ReadDirectMapFields(update) is not { } fields || fields.Count != update.Fields.Count
                || tail.Arguments.OfType<Expr.Variable>().ToArray() is not [var passed] || passed.Name != binding.Name
                || tail.Arguments.Any(argument => argument is not Expr.Variable && !TryFoldSourceConstant(argument, out _)))
            {
                return false;
            }

            // Extract the only throwing subexpression. Everything else is a
            // literal or an ordinary tuple/list/map constructor. Its result
            // can replace X0 once the badmap edge has been separated.
            var arguments = tail.Arguments.Select(argument => ReferenceEquals(argument, passed) ? Replace(map) : argument).ToArray();
            if (ReadCallArgumentConstructions(
                arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [input.Name] = 0 },
                allowMap: true
            ) is not { } plan)
            {
                return false;
            }

            int bad = Label();
            EmitMapTest(0, bad);
            EmitMapInstruction(
                false,
                0,
                0,
                1,
                fields.Count
            );
            foreach (var (key, value) in fields)
            {
                owner.LiteralOperand(key);
                TryFoldSourceConstant(value, out var constant);
                owner.LiteralOperand(constant);
            }

            EmitCallArgumentConstructions(plan, -1);
            EmitRegisterTailTarget(tail with { Module = module }, arguments.Length);
            Mark(bad);
            EmitBadMapTuple(0);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));

            return true;

            Expr Replace(Expr expression) => expression switch
            {
                Expr.Map nested when ReferenceEquals(nested, update) => source,
                Expr.Map outer => outer with
                {
                    Fields = outer.Fields.Select(field => field with { Value = Replace(field.Value) }).ToArray()
                },
                Expr.Tuple tuple => new Expr.Tuple(tuple.Items.Select(Replace).ToArray()),
                Expr.List list => new Expr.List(list.Items.Select(Replace).ToArray(), list.Tail is null ? null : Replace(list.Tail)),
                _ => expression
            };
        }

        private bool TryEmitOptionalMapAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable optional, Value: Expr.Case
                            {
                                Value: Expr.Call read, Clauses: [
                                { Guard: null, Patterns: [Pattern.Tuple expected], Body: var none },
                                {
                                    Guard: null, Patterns: [var other],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                            Expr.Match { Pattern: Pattern.Variable value, Value: Expr.Call { Arguments: [] } query },
                                            Expr.List { Tail: null, Items: [Expr.Map { Base: null } present] }]
                                    }
                                }]
                            }
                        },
                        Expr.Match { Pattern: Pattern.Variable fixedItem, Value: var fixedValue },
                        Expr.Match { Pattern: Pattern.Variable dynamicItem, Value: Expr.Map { Base: null } dynamicMap },
                        Expr.Match { Pattern: Pattern.Variable prefix, Value: Expr.Call { Arguments: [] } load },
                        Expr.Match { Pattern: Pattern.Variable settings, Value: var configuration },
                        Expr.Tuple
                        {
                            Items: [var tag, Expr.Tuple
                            {
                                Items: [
                            Expr.Variable flags,
                            Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable start,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable middle,
                                        Right: Expr.List { Tail: null, Items: [Expr.Variable head, Expr.Variable last] }
                                    } inner
                                } outer]
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    optional,
                    value,
                    fixedItem,
                    dynamicItem,
                    prefix,
                    settings
                )
                || !IsWildcard(other) || !TryFoldSourceConstant(none, out var empty) || empty is not Nil
                || !TryFoldSourceConstant(fixedValue, out var fixedTerm) || !TryFoldSourceConstant(configuration, out var options)
                || !TryFoldSourceConstant(tag, out var label) || flags.Name != settings.Name || start.Name != prefix.Name
                || middle.Name != optional.Name || head.Name != fixedItem.Name || last.Name != dynamicItem.Name
                || ReadEntryCall(read, []) is not { } initial || !TryResolveOrdinaryCallTarget(query, out _)
                || !TryResolveOrdinaryCallTarget(load, out _))
            {
                return false;
            }

            var elements = new List<Term>();
            foreach (var member in expected.Items)
            {
                if (ReadClosedListPattern(member) is not { } element)
                {
                    return false;
                }

                elements.Add(element);
            }

            // The first producer supplies X0. The second map overwrites the
            // saved input only after all of its field expressions are built.
            if (ReadCallArgumentConstructions(
                [present],
                -1,
                new Dictionary<string, int>(),
                inputs: new Dictionary<string, int> { [value.Name] = 0 },
                allowMap: true
            ) is not { Moves.Count: 0 } first
                || ReadCallArgumentConstructions(
                    [dynamicMap],
                    -1,
                    new Dictionary<string, int> { [input.Name] = 1 },
                    inputs: new Dictionary<string, int>(),
                    allowMap: true
                ) is not { Moves.Count: 0 } second
                || second.Constructions is not [.., { MapLive: not null }])
            {
                return false;
            }

            int create = Label();
            int ready = Label();
            EmitBranchFrame(1, 1);
            EmitEntryCall(initial);
            owner.Op(ExactEqualTest, LabelTag, create);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.Tuple(elements.ToArray()));
            owner.EmitConstant(empty, 0, YRegisterTag);
            JumpTo(ready);
            Mark(create);
            var at = EmitBranchCall(query, CallLocation(read, location));
            EmitCallArgumentConstructions(first, -1);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            SaveOutgoingX(0, 0);
            Mark(ready);
            EmitCallArgumentConstructions(second, -1, finalMapSlot: 1);
            at = EmitBranchCall(load, at);

            // ++ associates to the right. Keep the outer prefix in the
            // vacated map slot until the inner append has returned.
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.LiteralOperand(fixedTerm), 1, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(options);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private sealed record ConvertedMapTail(Expr.Call Conversion, CallArgumentConstructions Fields, Expr.Call Tail);

        private ConvertedMapTail? ReadConvertedMapTail(Expr expression, Pattern.Variable value, Pattern.Variable saved)
        {
            if (expression is not Expr.Call { Arguments: [Expr.Map { Base: null } map] } tail
                || !TryResolveOrdinaryCallTarget(tail, out _)
                || map.Fields.Select(field => field.Value).OfType<Expr.Call>().ToArray()
                    is not [{ Arguments: [Expr.Variable source] } conversion]
                || source.Name != value.Name || !TryResolveOrdinaryCallTarget(conversion, out _)
                || LocalFunctionEntries.Walk(map).OfType<Expr.Variable>().Count(item => item.Name == source.Name) != 1
                || !map.Fields.Any(field => field.Value is Expr.Variable read && read.Name == saved.Name))
            {
                return null;
            }

            var prepared = map with
            {
                Fields = map.Fields.Select(field => ReferenceEquals(field.Value, conversion)
                    ? field with { Value = source } : field).ToArray()
            };
            if (ReadCallArgumentConstructions(
                [prepared],
                -1,
                new Dictionary<string, int> { [saved.Name] = 0 },
                inputs: new Dictionary<string, int> { [source.Name] = 0 },
                allowMap: true
            ) is not { Moves.Count: 0 } fields)
            {
                return null;
            }

            return new(conversion, fields, tail);
        }

        private sealed record EnabledPairCall(
            Expr.Case Decision,
            Expr.Call Allow,
            Expr.Call Invoke,
            Term Metadata,
            Term Level,
            Term Message,
            Expr.Call? Prepare,
            Term? Constant
        );

        private EnabledPairCall? ReadEnabledPairCall(
            Expr expression,
            Pattern.Variable key,
            Pattern.Variable value,
            bool prepare
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal] } allow,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                        Body: Expr.Call
                        {
                            Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom method }, Expr.List list]
                        } apply
                    },
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                        Body: Expr.Literal
                    }]
                } decision || !TryResolveOrdinaryCallTarget(allow, out _))
            {
                return null;
            }

            // Static apply/3 may become a direct call only for a complete
            // proper argument list. Preserve the apply site and its line.
            var arguments = list.Items.ToList();
            var tail = list.Tail;
            while (tail is Expr.List rest)
            {
                arguments.AddRange(rest.Items);
                tail = rest.Tail;
            }

            if (tail is not null || arguments is not [
                var metadata, var level, var message,
                Expr.List { Tail: null, Items: [Expr.Variable name, var operand] }]
                || name.Name != key.Name || !TryFoldSourceConstant(metadata, out var origin)
                || !TryFoldSourceConstant(level, out var severity) || !TryFoldSourceConstant(message, out var format))
            {
                return null;
            }

            var invoke = apply with { Module = module.Name, Function = method.Name, Arguments = arguments };
            if (!TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return null;
            }

            Expr.Call? conversion = null;
            Term? constant = null;
            if (prepare)
            {
                if (operand is not Expr.Call { Arguments: [var literal, Expr.Variable input] } call
                    || input.Name != value.Name || !TryFoldSourceConstant(literal, out var first)
                    || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                conversion = call;
                constant = first;
            }
            else if (operand is not Expr.Variable supplied || supplied.Name != value.Name)
            {
                return null;
            }

            return new(
                decision,
                allow,
                invoke,
                origin,
                severity,
                format,
                conversion,
                constant
            );
        }

        private bool TryEmitSharedNestedListChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List
                    {
                        Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable flag] }],
                        Tail: Pattern.Variable rest
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom tag },
                                Pattern.List { Tail: null, Items: [Pattern.List { Tail: null, Items: [Pattern.Variable single] }] }]
                            }],
                            Body: var one
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom same },
                                Pattern.List
                                {
                                    Tail: Pattern.Variable others, Items: [Pattern.List { Tail: null, Items: [Pattern.Variable name] }]
                                }]
                            }],
                            Body: Expr.Sequence { Items: [var notice, var many] }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom again },
                                Pattern.List { Tail: Pattern.Variable unused, Items: [Pattern.Variable malformed] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                var report,
                                Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable retry] } retryCall]
                            }
                        },
                        {
                            Guard: null, Patterns: [var fallback],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } advance
                        }]
                    }
                },
                { Guard: null, Patterns: [var nil], Body: var end }]
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    single
                )
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    name
                )
                || !DistinctBindings(
                    key,
                    flag,
                    rest,
                    malformed
                )
                || !IsWildcard(others) && !DistinctBindings(
                    key,
                    flag,
                    rest,
                    name,
                    others
                )
                || !IsWildcard(unused) && !DistinctBindings(
                    key,
                    flag,
                    rest,
                    malformed,
                    unused
                )
                || !tag.Equals(same) || !tag.Equals(again) || argument.Name != key.Name || !IsWildcard(fallback)
                || retry.Name != rest.Name || next.Name != rest.Name || retryCall.Function != function.Name
                || advance.Function != function.Name || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(end, out var empty)
                || !entries.TryGetValue((function.Name, 1), out int entry)
                || !TryResolveOrdinaryCallTarget(read, out _)
                || ReadConvertedMapTail(one, single, flag) is not { } direct
                || ReadConvertedMapTail(many, name, flag) is not { } multiple
                || ReadEnabledPairCall(
                    notice,
                    key,
                    name,
                    false
                ) is not { } warning
                || ReadEnabledPairCall(
                    report,
                    key,
                    malformed,
                    true
                ) is not { } error)
            {
                return false;
            }

            // Prove the list is proper and its head is always a pair.
            // Only the two validated tail calls can forward a variable.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (_, call) =>
            {
                if (ReferenceEquals(call, retryCall) || ReferenceEquals(call, advance))
                {
                    return true;
                }

                if (!TryFoldSourceConstant(call.Arguments[0], out var input))
                {
                    return false;
                }

                while (input is Cons { Head: TupleTerm { Items.Count: 2 } } pair)
                {
                    seeded = true;
                    input = pair.Tail;
                }

                return input is Nil;
            }
            ) || !seeded)
            {
                return false;
            }

            int extra = Label();
            int warn = Label();
            int convert = Label();
            int invalid = Label();
            int describe = Label();
            int resume = Label();
            int done = Label();
            int warningFailure = Label();
            int errorFailure = Label();
            const int slots = 5;
            const int singleton = 0;
            const int group = 1;
            const int savedFlag = 2;
            const int savedKey = 3;
            const int tail = 4;
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, slots);
            EmitFrameInitialization(0, savedFlag);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                tail
            );
            Project(0, savedKey);
            Project(1, savedFlag);
            ReloadOutgoingY(savedKey, 0);
            var at = EmitBranchCall(read, location);
            owner.EmitRecordTest(
                resume,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitNonemptyList(0, resume);
            owner.EmitListParts(
                0,
                YRegisterTag,
                group,
                XRegisterTag,
                0
            );
            owner.Op(IsNonemptyList, LabelTag, invalid);
            owner.Operand(YRegisterTag, group);
            owner.Op(GetList, YRegisterTag, group);
            owner.Operand(YRegisterTag, singleton);
            owner.Operand(XRegisterTag, 1);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
            owner.EmitNilTest(XRegisterTag, 0, extra);

            // Straight-line success can move the flag into the highest
            // dead slot. After a conditional effect, trim only the dead prefix.
            ReloadOutgoingY(singleton, 0);
            owner.MoveRegister(
                YRegisterTag,
                savedFlag,
                YRegisterTag,
                tail
            );
            EmitTail(direct, tail, at);
            Mark(extra);
            EmitEnabled(
                warning,
                warn,
                convert,
                warningFailure
            );
            Mark(convert);
            ReloadOutgoingY(singleton, 0);
            EmitTail(multiple, savedFlag, CallLocation(warning.Allow, at));
            Mark(invalid);
            EmitEnabled(
                error,
                describe,
                resume,
                errorFailure
            );
            Mark(resume);
            ReloadOutgoingY(tail, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, slots);
            Mark(done);
            owner.EmitLiteralReturn(empty);
            EmitBooleanCaseFailure(warningFailure, CaseSourceLocation(warning.Decision));
            EmitBooleanCaseFailure(errorFailure, CaseSourceLocation(error.Decision));

            return true;

            void Project(int index, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, slot);
            }

            void EmitTail(ConvertedMapTail result, int removed, BeamSourceLocation previous)
            {
                owner.Op(TrimFrame, BeamWire.UnsignedTag, removed);
                owner.Operand(BeamWire.UnsignedTag, slots - removed);
                var line = EmitBranchCall(result.Conversion, previous);
                EmitCallArgumentConstructions(result.Fields, -1);
                EmitBranchTail(result.Tail, slots - removed, line);
            }

            void EmitEnabled(
                EnabledPairCall branch,
                int enabled,
                int disabled,
                int bad
            )
            {
                bool prepare = branch.Prepare is not null;
                owner.EmitConstant(branch.Allow.Arguments[1], 1);
                owner.InitStackSlot(prepare ? savedFlag : tail);
                owner.EmitConstant(branch.Allow.Arguments[0], 0);
                var line = EmitBranchCall(branch.Allow, at);
                owner.EmitAtomSelection(
                    0,
                    bad,
                    ErlangBooleanAtoms.False,
                    disabled,
                    ErlangBooleanAtoms.True,
                    enabled
                );
                Mark(enabled);
                if (branch.Prepare is { } operation)
                {
                    ReloadOutgoingY(group, 1);
                    owner.InitStackSlot(group);
                    owner.EmitConstant(branch.Constant!, 0);
                    line = EmitBranchCall(operation, line);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, savedKey), 0, 3);
                }
                else
                {
                    // The earlier singleton test proves [Name] is already
                    // available as the original first group.
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    owner.Op(PutList, YRegisterTag, savedKey);
                    owner.Operand(YRegisterTag, group);
                    owner.Operand(XRegisterTag, 3);
                }

                owner.EmitConstant(branch.Level, 1);
                owner.EmitConstant(branch.Message, 2);
                if (prepare)
                {
                    owner.InitStackSlot(savedKey);
                }
                else
                {
                    EmitFrameInitialization(savedKey, savedKey + 1, group);
                }

                owner.EmitConstant(branch.Metadata, 0);
                EmitBranchCall(branch.Invoke, line);
            }
        }

        private readonly record struct ConstructionOperand(int Tag, int Register, Term? Literal = null);

        private sealed record ArgumentConstruction(
            int Register,
            bool IsTuple,
            ConstructionOperand[] Operands,
            int? MapLive
        )
        {
            internal int HeapWords => MapLive.HasValue ? 0 : IsTuple ? Operands.Length + 1 : ConsHeapWords;
        }

        private sealed record CallArgumentConstructions(
            List<ArgumentConstruction> Constructions,
            List<(int Destination, int Source)> Loads,
            List<(int Destination, Term Value)> Constants,
            List<(int Destination, int Source)> Moves,
            int Live
        )
        {
            internal int? SelfRegister { get; init; }
            internal int? MapSourceSlot { get; init; }
        }

        private (EntryCall Call, CallArgumentConstructions Arguments)? ReadConstructedSelectorCall(
            Expr.Call selector,
            string[] parameters
        )
        {
            if (owner.ResolvesErlangBif(selector) || !TryResolveOrdinaryCallTarget(selector, out string? module)
                || !selector.Arguments.Where((argument, index) => index < parameters.Length
                    && argument is Expr.Variable { Name: not VariableScopeNames.Wildcard } input
                    && input.Name == parameters[index]).Any())
            {
                return null;
            }

            var inputs = parameters.Select((name, register) => (name, register))
                .Where(input => input.name != VariableScopeNames.Wildcard)
                .ToDictionary(input => input.name, input => input.register, StringComparer.Ordinal);
            if (ReadCallArgumentConstructions(
                selector.Arguments,
                -1,
                new Dictionary<string, int>(),
                inputs: inputs
            ) is not { Moves.Count: 0, Loads.Count: 0, Constructions.Count: >= 2 } plan)
            {
                return null;
            }

            return (new EntryCall(
                selector,
                module,
                [],
                []
            ), plan);
        }

        private static CallArgumentConstructions? ReadCallArgumentConstructions(
            IReadOnlyList<Expr> arguments,
            int result,
            IReadOnlyDictionary<string, int> saved,
            string? registerValue = null,
            IReadOnlyDictionary<string, int>? inputs = null,
            IReadOnlyList<(string Name, Expr Value)>? bindings = null,
            bool allowMap = false,
            bool preserveX0 = false,
            bool stageConsOperands = false,
            Func<Expr.Call, bool>? isSelf = null,
            Expr.Map? savedMapUpdate = null
        )
        {
            var namedReads = inputs is null ? null : (bindings?.Select(binding => binding.Value) ?? []).Concat(arguments)
                .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>()
                .GroupBy(variable => variable.Name).ToDictionary(group => group.Key, group => group.Count());
            var inputReads = inputs?.Where(input => namedReads!.ContainsKey(input.Key)).GroupBy(input => input.Value)
                .ToDictionary(group => group.Key, group => group.Sum(input => namedReads![input.Key]));
            if (preserveX0 && inputReads is not null)
            {
                // Keep the previous result live through the heap check and every constructor.
                inputReads[0] = inputReads.GetValueOrDefault(0) + 1;
            }

            var locals = bindings is null ? null : new Dictionary<string, ConstructionOperand>(StringComparer.Ordinal);
            var occupied = inputReads is null ? new HashSet<int> { 0 } : inputReads.Keys.ToHashSet();
            var plan = new CallArgumentConstructions(
                [],
                [],
                [],
                [],
                inputReads is null ? 1 : occupied.DefaultIfEmpty(-1).Max() + 1
            );
            foreach (var (name, value) in bindings ?? [])
            {
                if (!namedReads!.TryGetValue(name, out int reads))
                {
                    continue;
                }

                if (Read(value, -1) is not { Tag: XRegisterTag } operand)
                {
                    return null;
                }

                locals!.Add(name, operand);
                inputReads![operand.Register] = reads;
            }

            for (int index = 0; index < arguments.Count; index++)
            {
                if (index == result)
                {
                    continue;
                }

                if (Read(arguments[index], index) is not { } operand)
                {
                    return null;
                }

                if (operand.Literal is { } literal)
                {
                    plan.Constants.Add((index, literal));
                }
                else if (operand.Tag == YRegisterTag)
                {
                    plan.Loads.Add((index, operand.Register));
                }
                else if (operand.Register != index)
                {
                    plan.Moves.Add((index, operand.Register));
                }
            }

            int mapIndex = plan.Constructions.FindIndex(construction => construction.MapLive.HasValue);
            if (mapIndex >= 0)
            {
                // The map runs its own heap check. Allocate preceding tuples and cons cells before it.
                if (mapIndex != plan.Constructions.Count - 1)
                {
                    return null;
                }

                int live = plan.Constructions[mapIndex].MapLive!.Value;
                var initialized = plan.Constructions.Take(mapIndex).Select(construction => construction.Register).ToHashSet();
                for (int register = plan.Live; register < live; register++)
                {
                    if (!initialized.Contains(register))
                    {
                        return null;
                    }
                }
            }

            return plan.Constructions.Count == 0 ? null : plan;

            ConstructionOperand? Read(Expr expression, int destination)
            {
                if (expression is Expr.RecordConstruction record)
                {
                    expression = RecordExpressions.Create(record);
                }

                if (AttributeLiteral.TryNormalizeConstant(expression, out Term literal))
                {
                    return new ConstructionOperand(0, 0, literal);
                }

                if (expression is Expr.Variable variable && saved.TryGetValue(variable.Name, out int slot))
                {
                    return new ConstructionOperand(YRegisterTag, slot);
                }

                if (expression is Expr.Variable input && input.Name == registerValue)
                {
                    return new ConstructionOperand(XRegisterTag, 0);
                }

                if (expression is Expr.Variable register && inputs?.TryGetValue(register.Name, out int source) == true)
                {
                    return new ConstructionOperand(XRegisterTag, source);
                }

                if (expression is Expr.Variable bound && locals?.TryGetValue(bound.Name, out var operand) == true)
                {
                    return operand;
                }

                if (expression is Expr.Call bif && isSelf?.Invoke(bif) == true)
                {
                    // Only the first non-constant producer may be staged. Its result
                    // is defined after the heap check and is not an incoming GC root.
                    if (inputs is null || plan.SelfRegister.HasValue || plan.Constructions.Count != 0)
                    {
                        return null;
                    }

                    int selfRegister = 0;
                    while (occupied.Contains(selfRegister))
                    {
                        selfRegister++;
                    }

                    if (selfRegister >= FirstReservedXRegister)
                    {
                        return null;
                    }

                    occupied.Add(selfRegister);
                    plan = plan with { SelfRegister = selfRegister };

                    return new ConstructionOperand(XRegisterTag, selfRegister);
                }

                if (savedMapUpdate is not null && ReadExternalFunctionLiteral(expression) is { } external)
                {
                    return new ConstructionOperand(0, 0, external);
                }

                if (expression is Expr.Map map
                    && (allowMap && map.Base is null || ReferenceEquals(map, savedMapUpdate)))
                {
                    if (map.Base is not null)
                    {
                        if (map.Base is not Expr.Variable mapInput || !saved.TryGetValue(mapInput.Name, out int sourceSlot))
                        {
                            return null;
                        }

                        plan = plan with { MapSourceSlot = sourceSlot };
                    }

                    var fields = new SortedDictionary<Term, ConstructionOperand>(
                        Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right, exact: true)));
                    foreach (MapField field in map.Fields)
                    {
                        if (field.Exact || !AttributeLiteral.TryNormalizeConstant(field.Key, out Term key)
                            || Read(field.Value, -1) is not { } value || !fields.TryAdd(key, value))
                        {
                            return null;
                        }
                    }

                    int live = occupied.DefaultIfEmpty(-1).Max() + 1;

                    return Add(
                        destination,
                        false,
                        fields.SelectMany(field => new[] { new ConstructionOperand(0, 0, field.Key), field.Value }).ToArray(),
                        live
                    );
                }

                if (expression is not (Expr.Tuple or Expr.List))
                {
                    return null;
                }

                if (expression is Expr.Tuple tuple)
                {
                    return ReadTupleFields(tuple) is { } fields ? Add(destination, true, fields) : null;
                }

                var list = (Expr.List)expression;
                if (stageConsOperands)
                {
                    return ReadStagedList(list, 0, destination);
                }

                if (Read(list.Tail ?? new Expr.Literal(Nil.Value), list.Items.Count == 0 ? destination : -1) is not { } tail)
                {
                    return null;
                }

                for (int head = list.Items.Count - 1; head >= 0; head--)
                {
                    if (Read(list.Items[head], -1) is not { } item)
                    {
                        return null;
                    }

                    if (item.Literal is { } value && tail.Literal is { } suffix)
                    {
                        tail = new ConstructionOperand(0, 0, new Cons(value, suffix));
                    }
                    else if (Add(head == 0 ? destination : -1, false, [item, tail]) is { } cons)
                    {
                        tail = cons;
                    }
                    else
                    {
                        return null;
                    }
                }

                return tail;
            }

            ConstructionOperand[]? ReadTupleFields(Expr.Tuple tuple)
            {
                var fields = new ConstructionOperand[tuple.Items.Count];
                for (int field = 0; field < fields.Length; field++)
                {
                    if (Read(tuple.Items[field], -1) is not { } value)
                    {
                        return null;
                    }

                    fields[field] = value;
                }

                return fields;
            }

            ConstructionOperand? ReadStagedList(Expr.List list, int index, int destination)
            {
                if (index == list.Items.Count)
                {
                    return Read(list.Tail ?? new Expr.Literal(Nil.Value), destination);
                }

                // Core evaluates tuple fields before the suffix, then materializes
                // the cons operands in reverse. Only tuple heads are admitted here.
                if (list.Items[index] is not Expr.Tuple head)
                {
                    return null;
                }

                ConstructionOperand[]? fields = null;
                ConstructionOperand? operand = null;
                if (AttributeLiteral.TryNormalizeConstant(head, out Term literal))
                {
                    operand = new ConstructionOperand(0, 0, literal);
                }
                else if (ReadTupleFields(head) is not { } prepared)
                {
                    return null;
                }
                else
                {
                    fields = prepared;
                }

                if (ReadStagedList(list, index + 1, -1) is not { } tail)
                {
                    return null;
                }

                operand ??= Add(-1, true, fields!);
                if (operand is not { } item)
                {
                    return null;
                }

                return item.Literal is { } value && tail.Literal is { } suffix
                    ? new ConstructionOperand(0, 0, new Cons(value, suffix))
                    : Add(destination, false, [item, tail]);
            }

            ConstructionOperand? Add(
                int destination,
                bool tuple,
                ConstructionOperand[] operands,
                int? mapLive = null
            )
            {
                foreach (var operand in operands)
                {
                    if (operand.Tag == XRegisterTag)
                    {
                        if (inputReads?.TryGetValue(operand.Register, out int reads) == true && reads > 0)
                        {
                            inputReads[operand.Register] = --reads;
                            if (reads > 0)
                            {
                                continue;
                            }
                        }

                        occupied.Remove(operand.Register);
                    }
                }

                if (destination < 0 || inputs is not null && occupied.Contains(destination))
                {
                    destination = registerValue is null && inputs is null ? 1 : 0;
                    while (occupied.Contains(destination))
                    {
                        destination++;
                    }
                }

                if (destination >= FirstReservedXRegister || !occupied.Add(destination))
                {
                    return null;
                }

                plan.Constructions.Add(new ArgumentConstruction(
                    destination,
                    tuple,
                    operands,
                    mapLive
                ));

                return new ConstructionOperand(XRegisterTag, destination);
            }
        }

        private void EmitCallArgumentConstructions(
            CallArgumentConstructions plan,
            int result,
            int[]? stackSlots = null,
            bool heapChecked = false,
            int? spillSlot = null,
            Action? afterConstruction = null,
            int? finalMapSlot = null
        )
        {
            int heapWords = plan.Constructions.Sum(item => item.HeapWords);
            if (!heapChecked && heapWords > 0)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, heapWords);
                owner.Operand(BeamWire.UnsignedTag, plan.Live);
            }

            if (plan.SelfRegister is int selfRegister)
            {
                EmitReceiverSelf(selfRegister);
            }

            foreach (var construction in plan.Constructions)
            {
                if (construction.MapLive is int live)
                {
                    int? destination = ReferenceEquals(construction, plan.Constructions[^1]) ? finalMapSlot : null;
                    EmitMapInstruction(
                        exact: false,
                        failure: 0,
                        source: plan.MapSourceSlot is int saved ? StackSlot(saved) : null,
                        live: live,
                        count: construction.Operands.Length / 2,
                        destination: destination ?? construction.Register,
                        destinationTag: destination.HasValue ? YRegisterTag : XRegisterTag,
                        sourceTag: plan.MapSourceSlot.HasValue ? YRegisterTag : XRegisterTag
                    );
                }
                else if (construction.IsTuple)
                {
                    owner.EmitTupleHeader(XRegisterTag, construction.Operands.Length, construction.Register);
                }
                else
                {
                    owner.instructions.WriteByte(PutList);
                }

                foreach (var operand in construction.Operands)
                {
                    if (operand.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(operand.Tag, operand.Tag == YRegisterTag ? StackSlot(operand.Register) : operand.Register);
                    }
                }

                if (!construction.IsTuple && !construction.MapLive.HasValue)
                {
                    owner.Operand(XRegisterTag, construction.Register);
                }
            }

            afterConstruction?.Invoke();

            if (spillSlot is int slot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    slot
                );
            }

            if (result > 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    result
                );
            }

            var loads = stackSlots is null ? plan.Loads
                : plan.Loads.Select(move => (move.Destination, StackSlot(move.Source))).ToList();
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants, loads);

            int StackSlot(int slot) => stackSlots is null ? slot : stackSlots[slot];
        }
    }
}
