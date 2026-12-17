using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ColumnApply(Expr.Call Call, Atom Method, IReadOnlyList<Expr> Args);

        private ColumnApply? ReadColumnApply(Expr expression, Pattern.Variable receiver)
        {
            if (expression is not Expr.Call { DynamicRemote: true } call
                || ReadFixedApply(call) is not (Expr.Variable module, Expr.Literal { Value: Atom name }, var args)
                || module.Name != receiver.Name)
            {
                return null;
            }

            return new(call, name, args);
        }

        private void CopyColumnX(int from, int to) => owner.MoveRegister(
            XRegisterTag,
            from,
            XRegisterTag,
            to
        );

        private void ExchangeColumn(int slot)
        {
            owner.Op(Swap, YRegisterTag, slot);
            owner.Operand(XRegisterTag, 0);
        }

        // setup_args appends the module and function after the value operands.
        // Schedule register dependencies before literals, and defer a final
        // independent X0 write until the dead stack prefix has been removed.
        private BeamSourceLocation EmitColumnCall(
            ColumnApply apply,
            BeamSourceLocation previous,
            int? moduleSlot = null,
            Action? registers = null,
            Term? first = null,
            Term? second = null,
            Action? trim = null,
            int? tail = null
        )
        {
            int width = apply.Args.Count;
            if (moduleSlot is int slot && width > 1)
            {
                ReloadOutgoingY(slot, width);
            }
            registers?.Invoke();
            owner.EmitConstant(apply.Method, width + 1);
            if (moduleSlot is int unary && width == 1)
            {
                ReloadOutgoingY(unary, width);
            }
            if (second is not null)
            {
                owner.EmitConstant(second, 1);
            }
            trim?.Invoke();
            if (first is not null)
            {
                owner.EmitConstant(first, 0);
            }

            return EmitPreparedApply(
                apply.Call,
                width,
                tail,
                previous
            );
        }

        private bool TryEmitRemoteColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure)
            {
                return false;
            }
            if (function.IsRecursiveListMapper)
            {
                return TryEmitZippedColumnMapper(function);
            }
            if (function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause])
            {
                return TryEmitRemoteDefault(function);
            }
            if (clause.Patterns is not [var pattern, Pattern.Variable module] || IsWildcard(module))
            {
                return false;
            }

            if (pattern is Pattern.Variable input && DistinctBindings(input, module))
            {
                return TryEmitRemoteProduct(sequence, input, module)
                    || TryEmitRemoteReplacement(sequence, input, module);
            }

            return pattern is AliasPattern alias && TryReadPatternAlias(alias, out var row, out var shape)
                && shape is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                && tuple.Items.Skip(1).All(IsEffectWildcard) && DistinctBindings(row, module)
                && TryEmitZippedColumns(
                    sequence,
                    row,
                    module,
                    tag,
                    tuple.Items.Count,
                    failure
                );
        }

        private bool TryEmitRemoteProduct(Expr.Sequence sequence, Pattern.Variable input, Pattern.Variable module)
        {
            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.List { Tail: null } list, Value: var read } match,
                var output]
                || (output is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : output)
                    is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } result
                || ReadColumnApply(read, module) is not { Args: [var key, Expr.Variable arg] } query
                || arg.Name != input.Name || !TryFoldSourceConstant(key, out var constant)
                || list.Items.Count < 2 || list.Items.Count + 1 != result.Items.Count
                || list.Items.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([input, module, .. list.Items.Cast<Pattern.Variable>()]))
            {
                return false;
            }

            // X0 stays intact on all badmatch edges. The first mapped head
            // can go directly to X1. Only later heads cross the first call.
            var calls = new List<(int Index, Expr.Call Call)>();
            int count = list.Items.Count;
            for (int i = 0; i < count; i++)
            {
                var variable = (Pattern.Variable)list.Items[i];
                Expr field = result.Items[i + 1];
                if (field is Expr.Variable value && value.Name == variable.Name)
                {
                    continue;
                }
                if (field is not Expr.Call { Module: null, DynamicRemote: false } call
                    || !MatchesVariables(call.Arguments, variable) || !HasOrdinaryClosedTryTarget(call))
                {
                    return false;
                }
                calls.Add((i, call));
            }
            if (calls.Count == 0 || calls[0].Index != 0)
            {
                return false;
            }

            int bad = Label();
            int frame = count - 1;
            EmitFrameAllocation(2, frame);
            EmitFrameInitialization(0, frame);
            var at = EmitColumnCall(
                query,
                location,
                registers: () =>
                {
                    CopyColumnX(1, 2);
                    CopyColumnX(0, 1);
                },
                first: constant
            );
            var slots = new int[count];
            for (int i = 0; i < count; i++)
            {
                int cursor = i == 0 ? 0 : 2;
                owner.EmitNonemptyList(cursor, bad);
                slots[i] = count - i - 1;
                owner.EmitListParts(
                    cursor,
                    i == 0 ? XRegisterTag : YRegisterTag,
                    i == 0 ? 1 : slots[i],
                    XRegisterTag,
                    2
                );
            }
            owner.EmitNilTest(XRegisterTag, 2, bad);

            int live = 0;
            owner.MoveToX0(XRegisterTag, 1);
            foreach (var (index, call) in calls)
            {
                if (index != 0)
                {
                    // The old result and the next argument exchange homes.
                    // No extra Y register is needed for a mapped column.
                    ExchangeColumn(slots[index]);
                    slots[live] = slots[index];
                    live = index;
                }
                owner.EmitCallLine(call, at);
                Call(null, call.Function, 1);
                at = CallLocation(call, at);
            }

            EmitOwnedRecordHeap(count + 2, 1);
            owner.EmitTupleHeader(XRegisterTag, count + 1);
            owner.LiteralOperand(tag);
            for (int i = 0; i < count; i++)
            {
                owner.Operand(i == live ? XRegisterTag : YRegisterTag, i == live ? 0 : slots[i]);
            }
            owner.EmitFrameReturn(frame);
            EmitBinaryDetailBadMatch(bad, match, query.Call);

            return true;
        }

        private bool TryEmitRemoteReplacement(Expr.Sequence sequence, Pattern.Variable input, Pattern.Variable module)
        {
            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.Variable name, Value: var lookup },
                Expr.Match { Pattern: Pattern.List { Items: [var head], Tail: Pattern.Variable rest }, Value: var read } match,
                var construct]
                || !IsEffectWildcard(head) || !DistinctBindings(
                    input,
                    module,
                    name,
                    rest
                )
                || ReadColumnApply(lookup, module) is not { Args: [Expr.Literal key] } first
                || ReadColumnApply(read, module) is not { Args: [Expr.Variable arg] } query || arg.Name != input.Name
                || ReadColumnApply(construct, module) is not
                { Args: [Expr.List { Items: [Expr.Variable replacement], Tail: Expr.Variable tail }] } last
                || replacement.Name != name.Name || tail.Name != rest.Name)
            {
                return false;
            }

            int bad = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var at = EmitColumnCall(first, location, first: key.Value);
            ExchangeColumn(1);
            at = EmitColumnCall(query, at, 0);
            owner.EmitNonemptyList(0, bad);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitColumnCall(
                last,
                at,
                0,
                tail: 2
            );
            EmitBinaryDetailBadMatch(bad, match, query.Call);

            return true;
        }

        private bool TryEmitRemoteDefault(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [AliasPattern key, Pattern.Variable list, Pattern.Variable module],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable name, Value: var lookup },
                        Expr.Match { Pattern: Pattern.Variable item, Value: var create },
                        Expr.Match { Pattern: Pattern.Variable value, Value: var read },
                        Expr.Call finish]
                    }
                },
                { Guard: null, Patterns: [var left, Pattern.Variable other, var right], Body: Expr.Variable unchanged }]
                || !IsEffectWildcard(left) || !IsEffectWildcard(right) || IsWildcard(other) || other.Name != unchanged.Name
                || !TryReadPatternAlias(key, out var input, out var pattern)
                || pattern is not Pattern.Literal { Value: Atom tag }
                || !DistinctBindings(
                    input,
                    list,
                    module,
                    name,
                    item,
                    value
                )
                || ReadColumnApply(lookup, module) is not { Args: [Expr.Variable alias] } first || alias.Name != input.Name
                || ReadColumnApply(create, module) is not { Args: [Expr.Variable type, var init] } second
                || type.Name != name.Name || !TryFoldSourceConstant(init, out var seed)
                || ReadColumnApply(read, module) is not { Args: [Expr.Literal field, Expr.Variable record] } third
                || record.Name != item.Name || !MatchesVariables(finish.Arguments, list, value)
                || !HasOrdinaryClosedTryTarget(finish))
            {
                return false;
            }

            int fallback = Label();
            EmitColumnComparison(0, tag, fallback);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            var at = EmitColumnCall(
                first,
                location,
                registers: () => CopyColumnX(2, 1),
                first: tag
            );
            at = EmitColumnCall(
                second,
                at,
                0,
                second: seed
            );
            var live = new Dictionary<string, int> { [list.Name] = 1 };
            EmitColumnCall(
                third,
                at,
                0,
                () => CopyColumnX(0, 1),
                field.Value,
                trim: () => CompactCallSlots(live, 2)
            );
            CopyColumnX(0, 1);
            ReloadOutgoingY(live[list.Name], 0);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 2, entries[(finish.Function, 2)]), 2, live.Count);
            Mark(fallback);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitZippedColumns(
            Expr.Sequence sequence,
            Pattern.Variable row,
            Pattern.Variable module,
            Atom tag,
            int arity,
            int failure
        )
        {
            if (sequence.Items is not [
                Expr.Match { Pattern: Pattern.Variable name, Value: var lookup },
                Expr.Match
                {
                    Pattern: Pattern.Variable values, Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Zip, DynamicRemote: false,
                        Arguments: [var read, Expr.Call
                        {
                            Function: AutoImportNames.Tl, DynamicRemote: false,
                            Arguments: [Expr.Call { Function: AutoImportNames.TupleToList, DynamicRemote: false } convert]
                        } tail]
                    } zip
                },
                var construct]
                || !DistinctBindings(
                    row,
                    module,
                    name,
                    values
                ) || !owner.ResolvesErlangBif(convert)
                || !owner.ResolvesErlangBif(tail) || !MatchesVariables(convert.Arguments, row)
                || ReadColumnApply(lookup, module) is not { Args: [Expr.Literal key] } first
                || ReadColumnApply(read, module) is not { Args: [Expr.Variable type, Expr.Literal field] } query
                || type.Name != name.Name || ReadColumnApply(construct, module) is not
                { Args: [Expr.Variable target, Expr.Call transform] } last
                || target.Name != name.Name || !HasOrdinaryClosedTryTarget(transform)
                || !MatchesVariables(transform.Arguments, values, module))
            {
                return false;
            }

            // The checked tuple has a tag, so tuple_to_list produces a
            // nonempty list. Its tail cannot raise or require a second BIF.
            EmitDetailRecordTest(
                0,
                arity,
                tag,
                failure
            );
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitColumnCall(first, location, first: key.Value);
            SaveOutgoingX(0, 0);
            at = EmitColumnCall(
                query,
                at,
                1,
                second: field.Value
            );
            ExchangeColumn(2);
            owner.EmitCallLine(convert, at);
            Call(ErlangModuleNames.Module, convert.Function, 1);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            var live = new Dictionary<string, int> { [name.Name] = 0, [module.Name] = 1 };
            int frame = CompactCallSlots(live, 3);
            owner.EmitCallLine(zip, CallLocation(convert, at));
            Call(zip.Module, zip.Function, 2);
            ReloadOutgoingY(live[module.Name], 1);
            at = CallLocation(zip, at);
            owner.EmitCallLine(transform, at);
            Call(null, transform.Function, 2);
            EmitColumnCall(
                last,
                CallLocation(transform, at),
                live[module.Name],
                () => CopyColumnX(0, 1),
                trim: () => ReloadOutgoingY(live[name.Name], 0),
                tail: frame
            );

            return true;
        }

        // lists:zip/2 returns a proper list of pairs on every normal edge.
        // Reject escaping helpers and require that every seed is the fresh
        // zip binding, with no path through an arbitrary argument.
        private bool TryEmitZippedColumnMapper(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsStrictRecursiveListMapper || !function.HasProperListResult
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator { Strict: false }] }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable val] }], Tail: Pattern.Variable rest },
                        Pattern.Variable env],
                    Body: Expr.List { Items: [var item], Tail: Expr.Call recur }
                }
                || (item is Expr.Block block ? block.Body : item) is not Expr.Tuple { Items: [Expr.Variable label, Expr.Call call] }
                || !DistinctBindings(
                    key,
                    val,
                    rest,
                    env
                ) || label.Name != key.Name
                || !HasOrdinaryClosedTryTarget(call) || !MatchesVariables(
                    call.Arguments,
                    key,
                    val,
                    env
                )
                || !MatchesVariables(recur.Arguments, rest, env) || recur.Function != function.Name
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, edge) => caller == function
                        ? MatchesVariables(edge.Arguments, rest, env)
                        : IsZipColumnSeed(caller, edge)
                ))
            {
                return false;
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            owner.EmitCallLine(call, location);
            Call(null, call.Function, 3);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            var live = new Dictionary<string, int> { [key.Name] = 0, [val.Name] = 2 };
            int frame = CompactCallSlots(live, 3);
            owner.MoveToX0(XRegisterTag, 2);
            Call(null, function.Name, 2);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, live[key.Name]);
            owner.Operand(YRegisterTag, live[val.Name]);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(frame);
            Mark(end);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool IsZipColumnSeed(FunctionDefinition caller, Expr.Call edge) =>
            caller.Clauses is [
                {
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match
                        {
                            Pattern: Pattern.Variable pairs,
                            Value: Expr.Call { Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Zip, Arguments.Count: 2 }
                        }, Expr.Call final]
                    }
                }]
            && edge.Arguments[0] is Expr.Variable input && input.Name == pairs.Name
            && ReadFixedApply(final) is { } apply && apply.Arguments.Any(arg => ReferenceEquals(arg, edge));

        private CallArgumentConstructions? ReadGuardedThrow(Expr.Call call, Dictionary<string, int> inputs) =>
            call is { DynamicRemote: false, Function: AutoImportNames.Throw, Arguments: [Expr.Tuple] }
            && owner.ResolvesErlangBif(call)
                ? ReadCallArgumentConstructions(
                    call.Arguments,
                    result: -1,
                    saved: new Dictionary<string, int>(),
                    inputs: inputs
                ) : null;

        // Try owns one Y slot. The handler consumes the class and reason
        // in X0 and X1. Do not move the trace out of X2 until all the
        // pattern tests have succeeded, so raise can use the original trace.
        private bool TryEmitGuardedRethrow(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Body: Expr.Call invoke, Clauses: [], After: null,
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom kind }, AliasPattern alias, var trace] }],
                                Body: Expr.Call rethrow
                            }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var reason, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                || !tuple.Items.Skip(1).All(IsEffectWildcard) || !IsEffectWildcard(trace)
                || !DistinctBindings(input, reason) || !MatchesVariables(invoke.Arguments, input)
                || !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadGuardedThrow(rethrow, new() { [reason.Name] = 1 }) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(1, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            EmitBranchCall(invoke, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitMatchedExceptionClass(
                handler,
                0,
                kind,
                propagate
            );
            EmitDetailRecordTest(
                1,
                tuple.Items.Count,
                tag,
                propagate
            );
            EmitCallArgumentConstructions(plan, -1);
            EmitBranchTail(rethrow, 1, location);
            EmitUncaughtException(propagate);

            return true;
        }

        private Action? ReadListCallbackTail(Expr.Call call, Pattern.Variable input, int register)
        {
            if (call.Arguments is not [var value, Expr.Variable list] || list.Name != input.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || IsWildcard(input))
            {
                return null;
            }

            Action create;
            if (value is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
            {
                create = () => owner.EmitDeclaredFunctionReference(reference, entry, 0);
            }
            else if (value is Expr.Fun { SelfName: null } closure && register == 0 && HasClosureInputs(closure, [input]))
            {
                create = () => EmitGeneralClosure(closure, heapChecked: true);
            }
            else
            {
                return null;
            }

            return () =>
            {
                owner.EmitClosureAllocation(0, register + 1, 1);
                if (register == 0)
                {
                    CopyColumnX(0, 1);
                }
                create();
                EmitPreparedTail(call, location);
            };
        }

        private bool TryEmitGuardedListTail(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Patterns: [Pattern.Variable list], Guard: var listGuard, Body: Expr.Call callback },
                {
                    Patterns: [Pattern.Variable row], Guard: var tupleGuard, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.List { Tail: Pattern.Variable tail } pattern, Value: Expr.Call convert } match,
                    Expr.Call finish]
                    }
                }]
                || !IsUnaryEntryTest(listGuard, AutoImportNames.IsList, list)
                || !IsUnaryEntryTest(tupleGuard, AutoImportNames.IsTuple, row)
                || !DistinctBindings(row, tail) || pattern.Items.Count == 0
                || pattern.Items.Any(item => item is not Erlang.Pattern.Variable && !IsEffectWildcard(item))
                || !DistinctBindings([row, tail, .. pattern.Items.OfType<Pattern.Variable>().Where(v => !IsWildcard(v))])
                || convert.Function != AutoImportNames.TupleToList || convert.DynamicRemote || !owner.ResolvesErlangBif(convert)
                || !MatchesVariables(convert.Arguments, row) || !MatchesVariables(finish.Arguments, tail)
                || !TryResolveOrdinaryCallTarget(finish, out _) || ReadListCallbackTail(callback, list, 0) is not { } emit)
            {
                return false;
            }

            int next = Label();
            int bad = Label();
            EmitProjectionTest(IsList, 0, next);
            emit();
            Mark(next);
            EmitProjectionTest(IsTuple, 0, failure);
            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(convert, location);
            for (int i = 0; i < pattern.Items.Count; i++)
            {
                int cursor = i == 0 ? 0 : 1;
                owner.EmitNonemptyList(cursor, bad);
                owner.Op(GetTail, XRegisterTag, cursor);
                owner.Operand(XRegisterTag, i + 1 == pattern.Items.Count ? 0 : 1);
            }
            EmitBranchTail(finish, 0, at);
            EmitBinaryDetailBadMatch(bad, match, convert);

            return true;
        }

        // Group equal guard exits, but keep the list callback's failure edge
        // ahead of the later guard group. No argument survives a tail call.
        private bool TryEmitAtomCallbackGroups(FunctionDefinition function)
        {
            var passthrough = new List<Atom>();
            var wrap = new List<Atom>();
            if (function.Clauses is not [
                { Patterns: [Pattern.Variable key, Pattern.Variable value], Guard: { } first, Body: Expr.Variable same },
                { Patterns: [Pattern.Literal { Value: Atom special }, Pattern.Variable list], Guard: var check, Body: Expr.Call callback },
                { Patterns: [Pattern.Variable name, Pattern.Variable item], Guard: { } second, Body: Expr.List { Items: [Expr.Variable inner], Tail: null } },
                { Patterns: [var ignored, Pattern.Variable other], Guard: var final, Body: Expr.Variable keep },
                { Patterns: [Pattern.Variable left, Pattern.Variable right], Guard: null, Body: Expr.Call reject }]
                || !DistinctBindings(key, value) || same.Name != value.Name || !ReadAtomGuardKeys(first, key.Name, passthrough)
                || !IsUnaryEntryTest(check, AutoImportNames.IsList, list)
                || !DistinctBindings(name, item) || inner.Name != item.Name || !ReadAtomGuardKeys(second, name.Name, wrap)
                || !IsEffectWildcard(ignored) || keep.Name != other.Name || IsWildcard(other)
                || !IsUnaryEntryTest(final, AutoImportNames.IsList, other) || !DistinctBindings(left, right)
                || passthrough.Count < 2 || wrap.Count < 2
                || passthrough.Append(special).Concat(wrap).Distinct().Count() != passthrough.Count + 1 + wrap.Count
                || ReadListCallbackTail(callback, list, 1) is not { } emit
                || ReadGuardedThrow(reject, new() { [left.Name] = 0, [right.Name] = 1 }) is not { } plan)
            {
                return false;
            }

            int next = Label();
            int mapped = Label();
            int identity = Label();
            int otherwise = Label();
            int singleton = Label();
            int invalid = Label();
            var order = Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true));
            var columns = passthrough.Append(special).Order(order).ToArray();
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(next, columns.Select(atom => ((Term)atom, atom.Equals(special) ? mapped : identity)).ToArray());
            if (columns[0].Equals(special))
            {
                EmitIdentity();
                EmitMapped();
            }
            else
            {
                EmitMapped();
                EmitIdentity();
            }

            Mark(next);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(otherwise, wrap.Order(order).Select(atom => ((Term)atom, singleton)).ToArray());
            Mark(singleton);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            owner.instructions.WriteByte(Return);
            Mark(otherwise);
            EmitProjectionTest(IsList, 1, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitCallArgumentConstructions(plan, -1);
            EmitPreparedTail(reject, location);

            return true;

            void EmitIdentity()
            {
                Mark(identity);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
            }

            void EmitMapped()
            {
                Mark(mapped);
                EmitProjectionTest(IsList, 1, next);
                emit();
            }
        }

        // Infer the result on normal exits only. Recursion contributes
        // no additional result shapes until a returning edge is reached.
        private bool HasListColumnResult(Expr expression, HashSet<(string, int)> active)
        {
            switch (expression)
            {
                case Expr.Sequence { Items: [.., var final] }:
                    return HasListColumnResult(final, active);
                case Expr.Case decision:
                    return decision.Clauses.All(arm => ReturnsNil(arm) || HasListColumnResult(arm.Body, active));
                case Expr.Call { Module: null, DynamicRemote: false } call when HasOrdinaryClosedTryTarget(call):
                    var signature = (call.Function, call.Arguments.Count);
                    if (!active.Add(signature))
                    {
                        return true;
                    }

                    bool all = localFunctions[signature].Clauses.All(arm => ReturnsNil(arm) || HasListColumnResult(arm.Body, active));
                    active.Remove(signature);

                    return all;
                default:
                    return ProvesProperListReturn(
                        expression,
                        [],
                        includeCons: true,
                        includeFlatten: true
                    );
            }

            static bool ReturnsNil(Clause clause)
            {
                if (clause.Body is not Expr.Variable result || clause.Guard is not Expr.Binary
                    { Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual } guard)
                {
                    return false;
                }

                return Empty(guard.Left, guard.Right) || Empty(guard.Right, guard.Left);

                bool Empty(Expr left, Expr right) =>
                    left is Expr.Variable read && read.Name == result.Name && TryFoldSourceConstant(right, out var value) && value is Nil;
            }
        }

        private bool TryEmitListColumnSelection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [var empty, var unused, var ignored, Pattern.Variable first, Pattern.Variable receiver],
                    Body: Expr.Call immediate
                },
                {
                    Guard: null,
                    Patterns: [var any, Pattern.Variable left, Pattern.Variable right, Pattern.Variable module, Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [var nil], Body: Expr.Call onEmpty },
                        { Guard: null, Patterns: [AliasPattern single], Body: Expr.Call onItem }]
                    }
                }]
                || !IsEmptyListPattern(empty) || !IsEffectWildcard(unused) || !IsEffectWildcard(ignored) || !IsEffectWildcard(any)
                || !IsEmptyListPattern(nil) || !TryReadPatternAlias(single, out var one, out var shape)
                || shape is not Pattern.List { Items: [var item], Tail: null } || !IsEffectWildcard(item)
                || !DistinctBindings(first, receiver) || !DistinctBindings(
                    left,
                    right,
                    module,
                    input,
                    one
                )
                || !MatchesVariables(query.Arguments, left, right) || !HasOrdinaryClosedTryTarget(query)
                || ReadColumnApply(immediate, first) is not { Args: [var initial, Expr.Variable a] } direct
                || a.Name != receiver.Name || !TryFoldSourceConstant(initial, out var initialValue)
                || ReadColumnApply(onEmpty, module) is not { Args: [var fallback, Expr.Variable b] } other
                || b.Name != input.Name || !TryFoldSourceConstant(fallback, out var defaultValue)
                || ReadColumnApply(onItem, module) is not
                { Args: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call convert] }, Expr.Variable c] } selected
                || c.Name != input.Name || !MatchesVariables(convert.Arguments, one) || !HasOrdinaryClosedTryTarget(convert)
                || !HasListColumnResult(query, []))
            {
                return false;
            }

            int evaluate = Label();
            int none = Label();
            int bad = Label();
            owner.EmitNilTest(XRegisterTag, 0, evaluate);
            EmitFrameAllocation(function.Arity, 0);
            EmitColumnCall(
                direct,
                location,
                registers: () =>
                {
                    CopyColumnX(3, 2);
                    CopyColumnX(4, 1);
                },
                first: initialValue,
                tail: 0
            );
            Mark(evaluate);
            EmitFrameAllocation(function.Arity, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            owner.MoveToX0(XRegisterTag, 1);
            CopyColumnX(2, 1);
            var at = EmitBranchCall(query, location);
            owner.EmitNonemptyList(0, none);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFoldNilTest(1, bad);
            var after = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(3, 1);
            EmitTaggedValue(tag, 0, 0);
            EmitColumnCall(
                selected,
                after,
                1,
                trim: () => ReloadOutgoingY(0, 1),
                tail: 2
            );
            Mark(none);
            ReloadOutgoingY(0, 1);
            EmitColumnCall(
                other,
                at,
                1,
                first: defaultValue,
                tail: 2
            );
            Mark(bad);
            EmitCaseEnd(at);

            return true;
        }

        private bool TryEmitJoinedColumns(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, AliasPattern alias, Pattern.Variable module],
                    Body: Expr.Sequence sequence
                }]
                || !TryReadPatternAlias(alias, out _, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple
                || ReadSelectedRecordAlias(alias, tag.Name, tuple.Items.Count) is not (var row, int index, Pattern.Variable field))
            {
                return false;
            }

            Expr.Call? prepare = null;
            Expr.Call? wrap = null;
            Pattern.Variable? initial = null;
            var items = sequence.Items;
            if (items is [Expr.Match
                {
                    Pattern: Pattern.Variable seed,
                    Value: Expr.Call { Arguments: [Expr.Call first, Expr.Variable receiver] } second
                }, _, _, Expr.Tuple])
            {
                if (receiver.Name != module.Name || !MatchesVariables(first.Arguments, field, module)
                    || !HasOrdinaryClosedTryTarget(first) || !HasOrdinaryClosedTryTarget(second))
                {
                    return false;
                }
                prepare = first;
                wrap = second;
                initial = seed;
                items = items.Skip(1).ToArray();
            }

            if (items is not [
                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call read },
                Expr.Match { Pattern: Pattern.Variable combined, Value: Expr.Call merge },
                ..]
                || !DistinctBindings(
                    input,
                    row,
                    module,
                    field,
                    result,
                    combined
                )
                || !MatchesVariables(read.Arguments, input, module) || !HasOrdinaryClosedTryTarget(read)
                || !MatchesVariables(
                    merge.Arguments,
                    field,
                    result,
                    row
                ) || !HasOrdinaryClosedTryTarget(merge))
            {
                return false;
            }

            var at = location;
            Expr.Call final;
            ColumnApply? update = null;
            Term? constant = null;
            if (initial is null)
            {
                if (items is not [_, _, Expr.Match { Pattern: Pattern.Variable last, Value: Expr.Call project }, Expr.Tuple output]
                    || !DistinctBindings(
                        input,
                        row,
                        module,
                        field,
                        result,
                        combined,
                        last
                    )
                    || !MatchesVariables(
                        output.Items,
                        combined,
                        last,
                        result
                    )
                    || !HasOrdinaryClosedTryTarget(project) || !MatchesVariables(project.Arguments, field, result))
                {
                    return false;
                }

                final = project;
            }
            else
            {
                if (items is not [_, _, Expr.Tuple { Items: [Expr.Variable a, Expr.Variable b, Expr.Call finish] }]
                    || a.Name != combined.Name || b.Name != result.Name || !HasOrdinaryClosedTryTarget(finish)
                    || !DistinctBindings(
                        input,
                        row,
                        module,
                        field,
                        result,
                        combined,
                        initial
                    )
                    || finish.Arguments is not [_, _, _, _, Expr.Call change]
                    || !MatchesVariables(
                        finish.Arguments.Take(4).ToArray(),
                        combined,
                        field,
                        result,
                        module
                    )
                    || ReadColumnApply(change, module) is not { Args: [var key, Expr.Variable previous] } apply
                    || previous.Name != initial.Name || !TryFoldSourceConstant(key, out constant))
                {
                    return false;
                }

                final = finish;
                update = apply;
            }

            EmitDetailRecordTest(
                1,
                tuple.Items.Count,
                tag,
                failure
            );
            bool early = prepare is not null;
            int rowSlot = early ? 2 : 1;
            EmitFrameAllocation(3, early ? 4 : 2);
            if (prepare is not null && wrap is not null)
            {
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, rowSlot);
                SaveOutgoingX(0, 3);
                Project(XRegisterTag, 1);
                CopyColumnX(2, 1);
                ReloadOutgoingY(0, 0);
                at = EmitBranchCall(prepare, at);
                ReloadOutgoingY(1, 1);
                at = EmitBranchCall(wrap, at);
                ExchangeColumn(3);
                ReloadOutgoingY(1, 1);
            }
            else
            {
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, rowSlot);
                CopyColumnX(2, 1);
            }

            at = EmitBranchCall(read, at);
            if (!early)
            {
                // Sink the projection across the call while the owner
                // already has a home. The field is live only from here.
                Project(YRegisterTag, rowSlot);
            }
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(rowSlot, 2);
            SaveOutgoingX(0, rowSlot);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(merge, at);

            if (update is not null)
            {
                ReloadOutgoingY(3, 1);
                SaveOutgoingX(0, 3);
                at = EmitColumnCall(
                    update,
                    at,
                    1,
                    first: constant
                );
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(rowSlot, 2);
                CopyColumnX(0, 4);
                var live = new Dictionary<string, int> { [combined.Name] = 3, [result.Name] = rowSlot };
                CompactCallSlots(live, 4);
                ReloadOutgoingY(live[combined.Name], 0);
                EmitBranchCall(final, at);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(YRegisterTag, live[combined.Name]);
                owner.Operand(YRegisterTag, live[result.Name]);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                ExchangeColumn(0);
                ReloadOutgoingY(rowSlot, 1);
                EmitBranchCall(final, at);
                EmitOwnedRecordHeap(4, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, rowSlot);
            }
            owner.EmitFrameReturn(2);

            return true;

            void Project(int sourceTag, int source)
            {
                owner.Op(GetTupleElement, sourceTag, source);
                owner.Operand(BeamWire.UnsignedTag, index);
                owner.Operand(YRegisterTag, 0);
            }
        }

        // Test the key while both input pairs are still in registers. A
        // failed map lookup must neither allocate a frame nor evaluate the
        // transformation of the value. Move the value projection below it.
        private bool TryEmitCheckedPairStep(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                    Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] },
                    Pattern.Tuple { Items: [Pattern.Variable data, Pattern.Variable map] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [
                        {
                            Guard: null, Patterns: [MapPattern { Fields: [{ Key: Expr.Variable selector, Value: Pattern.Literal literal }] }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Call
                                {
                                    Arguments: [Expr.Variable first, Expr.Literal pos, Expr.Variable records,
                            Expr.Tuple { Items: [Expr.Variable same, Expr.Call { Arguments: [Expr.Variable field, Expr.Call prepare] } convert] }]
                                } replace, Expr.Call remove]
                            }
                        },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Call reject }]
                    }
                }]
                || !DistinctBindings(
                    key,
                    value,
                    data,
                    map
                ) || map.Name != source.Name || key.Name != selector.Name
                || first.Name != key.Name || data.Name != records.Name || same.Name != key.Name || field.Name != key.Name
                || !MatchesVariables(prepare.Arguments, value) || !MatchesVariables(remove.Arguments, key, map)
                || !HasOrdinaryClosedTryTarget(prepare) || !HasOrdinaryClosedTryTarget(convert)
                || !TryResolveOrdinaryCallTarget(replace, out _) || !TryResolveOrdinaryCallTarget(remove, out _)
                || !IsEffectWildcard(ignored) || ReadGuardedThrow(reject, new() { [key.Name] = 2 }) is not { } plan)
            {
                return false;
            }

            int absent = Label();
            EmitTupleArityGuard(0, 2, failure);
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 1);
            EmitProjectionTest(IsMap, 1, absent);
            owner.Op(GetMapElements, LabelTag, absent);
            owner.EmitTypedRegister(1, MapTypeBits);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            EmitColumnComparison(4, literal.Value, absent);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 2);
            owner.EmitTuplePart(0, 1, 0);
            var at = EmitBranchCall(prepare, location);
            CopyColumnX(0, 1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(pos.Value, 1);
            ReloadOutgoingY(0, 2);
            EmitRangeTrim(1, 2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(replace, at);
            ExchangeColumn(1);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            EmitBranchCall(remove, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            EmitCallArgumentConstructions(plan, -1);
            EmitPreparedTail(reject, location);

            return true;
        }

        // A fold preserves a pair if its seed is a pair and every normal
        // return of its callback is a pair. Check even unused callback
        // clauses and reject native replacement before skipping the match.
        private bool TryEmitPairColumnFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable items],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable names, Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Literal mode] } lookup },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable zipped, Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Zip, DynamicRemote: false,
                                Arguments: [Expr.Variable columns, Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Tl,
                                    Arguments: [Expr.Call { DynamicRemote: false, Function: AutoImportNames.TupleToList } convert]
                                } tail]
                            } zip
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable state, Value: Expr.Call
                            {
                                Arguments: [Expr.Call { Arguments: [Expr.Call source] } prepare]
                            } build
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable pairs, var drop] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft, DynamicRemote: false,
                                Arguments: [Expr.FunctionReference { Arity: 2 } callback, Expr.Tuple seed, Expr.Variable list]
                            } fold
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple,
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.ListToTuple,
                                Arguments: [Expr.List { Items: [Expr.Literal head], Tail: Expr.Call projection }]
                            } finish
                        } match]
                    }
                }]
                || !DistinctBindings(
                    input,
                    items,
                    names,
                    zipped,
                    state,
                    pairs
                )
                || !TryResolveOrdinaryCallTarget(lookup, out _) || columns.Name != names.Name || !MatchesVariables(convert.Arguments, input)
                || !owner.ResolvesErlangBif(convert) || !owner.ResolvesErlangBif(tail) || !owner.ResolvesErlangBif(finish)
                || !MatchesVariables(source.Arguments, names) || !TryResolveOrdinaryCallTarget(source, out _)
                || !HasOrdinaryClosedTryTarget(prepare) || !TryResolveOrdinaryCallTarget(build, out _)
                || !IsEffectWildcard(drop) || !MatchesVariables(seed.Items, zipped, state) || list.Name != items.Name
                || !entries.TryGetValue((callback.Name, 2), out int entry) || owner.IsDeclaredNative((callback.Name, 2))
                || !localFunctions.TryGetValue((callback.Name, 2), out var step)
                || !step.Clauses.All(clause => ReturnsTuple(
                    clause.Body,
                    2,
                    [],
                    exact: true
                ))
                || !tuple.Items.Skip(1).All(IsEffectWildcard) || !MatchesVariables(projection.Arguments, pairs)
                || !HasOrdinaryClosedTryTarget(projection))
            {
                return false;
            }

            int bad = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(mode.Value, 1);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(lookup, location);
            ExchangeColumn(1);
            owner.EmitCallLine(convert, at);
            Call(ErlangModuleNames.Module, convert.Function, 1);
            at = CallLocation(convert, at);
            // Unlike a tagged tuple input, the empty tuple is possible.
            // Preserve the failing tl call and only use the list type.
            owner.EmitCallLine(tail, at);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, tail.Function, 1));
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(zip, CallLocation(tail, at));
            ExchangeColumn(1);
            at = EmitBranchCall(source, at);
            at = EmitBranchCall(prepare, at);
            at = EmitBranchCall(build, at);
            owner.EmitClosureAllocation(3, 1, 1);
            owner.EmitDeclaredFunctionReference(callback, entry, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(fold, at);
            owner.EmitTuplePart(0, 0, 0);
            at = EmitBranchCall(projection, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.LiteralOperand(head.Value), 0, 0);
            owner.EmitCallLine(finish, at);
            Call(ErlangModuleNames.Module, finish.Function, 1);
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                bad,
                TupleTypeBits
            );
            owner.EmitFrameReturn(0);
            EmitBinaryDetailBadMatch(bad, match, finish);

            return true;
        }

        private bool TryEmitMemberProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable rows, Pattern.Variable set, Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable flag,
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                                Arguments: [Expr.Literal sentinel, Expr.Variable list]
                            } test
                        },
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } tuple,
                            Value: Expr.Call lookup
                        },
                    Expr.Call { Arguments: [Expr.Binary { Operator: ErlangOperators.OrElse } condition, _, _, _] } finish]
                    }
                }]
                || list.Name != set.Name || !MatchesVariables(lookup.Arguments, key, rows) || !HasOrdinaryClosedTryTarget(lookup)
                || !HasOrdinaryClosedTryTarget(finish) || tuple.Items.Skip(1).Where(p => !IsEffectWildcard(p)).ToArray()
                    is not [Pattern.Variable field] || !DistinctBindings(
                        key,
                        rows,
                        set,
                        acc,
                        flag,
                        field
                    )
                || !MatchesVariables(
                    finish.Arguments.Skip(1).ToArray(),
                    key,
                    field,
                    acc
                )
                || owner.ReadClosedTaggedCallResult(
                    localFunctions[(lookup.Function, 2)],
                    tuple.Items.Count,
                    tag.Name,
                    localFunctions,
                    allowAtom: true
                ) != TupleTypeBits)
            {
                return false;
            }

            var terms = new List<Expr>();
            Collect(condition);
            if (terms is not [
                Expr.Variable decision,
                Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Literal value, Right: Expr.Variable id },
                Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } check]
                || decision.Name != flag.Name || id.Name != key.Name || !MatchesVariables(check.Arguments, key, set))
            {
                return false;
            }

            int compare = Label();
            int search = Label();
            int join = Label();
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            CopyColumnX(2, 1);
            owner.EmitConstant(sentinel.Value, 0);
            var at = EmitBranchCall(test, location);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(lookup, at);
            SaveOutgoingX(0, 0);

            // The first producer is boolean. Its false edge alone reaches
            // the numeric comparison. Keep == distinct from member/2.
            var yes = Term.A(ErlangBooleanAtoms.True);
            EmitColumnComparison(
                3,
                yes,
                compare,
                tag: YRegisterTag
            );
            owner.EmitConstant(yes, 0);
            JumpTo(join);
            Mark(compare);
            EmitColumnComparison(
                4,
                value.Value,
                search,
                NumericEqualTest,
                YRegisterTag
            );
            owner.EmitConstant(yes, 0);
            JumpTo(join);
            Mark(search);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(2, 4);
            ReloadOutgoingY(4, 0);
            EmitBranchCall(check, at);
            Mark(join);
            EmitSavedRecordField(0, tuple.Items.ToList().IndexOf(field), 2);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(4, 1);
            EmitTailLocal(owner.LocalCallTarget(finish.Function, 4, entries[(finish.Function, 4)]), 4, 5);

            return true;

            void Collect(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } branch)
                {
                    Collect(branch.Left);
                    Collect(branch.Right);
                }
                else
                {
                    terms.Add(expression);
                }
            }
        }

        private bool TryEmitCallWrapperPaths(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (CanEmitClosedTryTuple(function) && !function.IsInlineFailure
                && (TryEmitGuardedRethrow(function) || TryEmitGuardedListTail(function, failure) || TryEmitAtomCallbackGroups(function)))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && !function.IsInlineFailure
                && (TryEmitListColumnSelection(function) || TryEmitJoinedColumns(function, failure)))
            {
                return true;
            }

            if (CanEmitClosedTryTuple(function) && !function.IsInlineFailure
                && (TryEmitCheckedPairStep(function, failure) || TryEmitPairColumnFold(function) || TryEmitMemberProjection(function)))
            {
                return true;
            }

            if (TryEmitRemoteColumns(function, failure))
            {
                return true;
            }

            if (function.Clauses is not [{ Guard: null } clause])
            {
                return TryEmitConvertingGenerator(function);
            }

            if (TryEmitSingletonOptionCall(clause, failure) || TryEmitOwnershipProjection(clause, failure))
            {
                return true;
            }

            return HasUnconditionalParameters(clause)
                && (TryEmitCheckedApplyContinuation(clause) || TryEmitProtectedListArgument(clause)
                    || TryEmitProjectedRequest(clause) || TryEmitMembershipAlternatives(clause)
                    || TryEmitCorrelatedStart(clause) || TryEmitOwnershipEnvelope(clause));
        }

        private bool TryEmitCheckedApplyContinuation(Clause clause)
        {
            if (clause.Body is not Expr.Sequence sequence || clause.Patterns.Count == 0
                || clause.Patterns.Count + 2 > FirstReservedXRegister)
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            IReadOnlyList<Expr> body = sequence.Items;
            Pattern.Variable? listName = null;
            if (body is [
                Expr.Match { Pattern: Pattern.Variable alias, Value: Expr.List { Tail: null, Items.Count: > 0 } prepared }, _, _])
            {
                if (prepared.Items.Count != inputs.Length - 1 || !DistinctBindings([alias, .. inputs]))
                {
                    return false;
                }

                for (int index = 0; index < prepared.Items.Count; index++)
                {
                    if (prepared.Items[index] is not Expr.Variable value || value.Name != inputs[index + 1].Name)
                    {
                        return false;
                    }
                }

                listName = alias;
                body = body.Skip(1).ToArray();
            }

            if (body is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable receiver,
                    Value: Expr.RecordAccess { Value: Expr.Variable original } outer
                }, var tail]
                || original.Name != inputs[0].Name || receiver.Name == listName?.Name || !DistinctBindings([receiver, .. inputs]))
            {
                return false;
            }

            var decision = tail as Expr.Case;
            if ((decision is null) != (listName is not null)
                || (decision?.Value ?? tail) is not Expr.Call
                {
                    Arguments: [
                        Expr.RecordAccess { Value: Expr.Variable target } inner,
                        Expr.Literal { Value: Atom method },
                        Expr.List { Items: [Expr.Variable first, ..] } actual]
                } apply
                || !IsApplyBif(apply) || receiver.Name != first.Name || target.Name != receiver.Name)
            {
                return false;
            }

            int arity = inputs.Length;
            (int Frame, Action<int, BeamSourceLocation> Emit)? result = null;
            if (decision is not null)
            {
                var arguments = actual.Items.ToList();
                Expr? rest = actual.Tail;
                while (rest is Expr.List list)
                {
                    arguments.AddRange(list.Items);
                    rest = list.Tail;
                }

                if (arguments.Count != arity || rest is not (null or Expr.Literal { Value: Nil }))
                {
                    return false;
                }

                for (int index = 1; index < arity; index++)
                {
                    if (arguments[index] is not Expr.Variable forwarded || forwarded.Name != inputs[index].Name)
                    {
                        return false;
                    }
                }

                result = ReadAppliedPairConversion(decision, [receiver, .. inputs]);
                if (result is null)
                {
                    return false;
                }
            }
            else if (actual.Items.Count != 1 || actual.Tail is not Expr.Variable saved || saved.Name != listName?.Name)
            {
                return false;
            }

            int other = decision is null ? 0 : Label();
            int badInner = Label();
            int badOuter = Label();
            if (listName is not null)
            {
                // An explicit nonempty list binding is evaluated before either record projection.
                EmitOwnedRecordHeap(2 * (arity - 1), arity);
                for (int index = arity - 1; index > 0; index--)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, index), index == arity - 1 ? null : index + 1, index);
                }
            }

            EmitDetailRecordTest(
                0,
                outer.Arity,
                Term.A(outer.Name),
                badOuter
            );
            owner.EmitTuplePart(0, outer.Index, 0);
            EmitDetailRecordTest(
                0,
                inner.Arity,
                Term.A(inner.Name),
                badInner
            );
            if (result is { } conversion)
            {
                EmitFrameAllocation(arity, conversion.Frame);
                EmitFrameInitialization(0, conversion.Frame);
                owner.EmitTuplePart(0, inner.Index, arity);
                owner.EmitConstant(method, arity + 1);
                owner.EmitCallLine(apply, location);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, arity);
                conversion.Emit(other, CallLocation(apply, location));
                Mark(other);
                owner.EmitFrameReturn(conversion.Frame);
            }
            else
            {
                EmitOwnedRecordHeap(2, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 2);
                owner.EmitTuplePart(0, inner.Index, 0);
                owner.EmitConstant(method, 1);
                EmitPreparedTail(apply, location);
            }

            Mark(badInner);
            var innerLine = new BeamSourceLocation(inner.PreprocessorFile, inner.SourceLine);
            if (innerLine.Line > 0 && (decision is not null || innerLine != CallLocation(apply, location)))
            {
                owner.EmitLine(innerLine);
            }

            owner.Op(BadRecord, XRegisterTag, 0);
            Mark(badOuter);
            if (outer.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(outer.PreprocessorFile, outer.SourceLine));
            }

            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private (int Frame, Action<int, BeamSourceLocation> Emit)? ReadAppliedPairConversion(Expr.Case decision, Pattern.Variable[] bound)
        {
            if (decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var payload] }]
                } success,
                { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable passthrough }]
                || !DistinctBindings([other, .. bound]) || passthrough.Name != other.Name)
            {
                return null;
            }

            Expr body = success.Body;
            if (body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable local, Value: Expr.Call mapped },
                        Expr.Tuple { Items: [var prefix, Expr.Variable used] }]
                }
                && payload is Pattern.Variable element && DistinctBindings([local, element, .. bound]) && used.Name == local.Name)
            {
                body = new Expr.Tuple([prefix, mapped]);
            }

            if (body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, var output] })
            {
                return null;
            }

            if (success.Guard is null && payload is Pattern.Variable item && DistinctBindings([item, .. bound])
                && output is Expr.Call { Arguments: [Expr.Variable source] } transform && source.Name == item.Name
                && TryResolveOrdinaryCallTarget(transform, out _))
            {
                return (0, (fallback, previous) =>
                {
                    owner.EmitRecordTest(
                        fallback,
                        XRegisterTag,
                        0,
                        tag,
                        2
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    EmitBranchCall(transform, previous);
                    EmitOwnedRecordHeap(3, 1);
                    EmitResultWrapper(reply, XRegisterTag, 0);
                    owner.EmitFrameReturn();
                }
                );
            }

            if (payload is not Pattern.Tuple { Items.Count: >= 3 } tuple || tuple.Items.Count >= FirstReservedXRegister
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. tuple.Items.Cast<Pattern.Variable>(), .. bound])
                || success.Guard is not Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Function: AutoImportNames.IsBinary, Arguments: [Expr.Variable tested]
                } test || !owner.ResolvesErlangBif(test)
                || output is not Expr.Tuple rebuilt || rebuilt.Items.Count != tuple.Items.Count
                || rebuilt.Items[^1] is not Expr.Call { Arguments: [Expr.Variable last] } convert
                || tested.Name != ((Pattern.Variable)tuple.Items[^1]).Name || last.Name != tested.Name
                || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return null;
            }

            int width = tuple.Items.Count;
            for (int index = 0; index < width - 1; index++)
            {
                if (rebuilt.Items[index] is not Expr.Variable field || field.Name != ((Pattern.Variable)tuple.Items[index]).Name)
                {
                    return null;
                }
            }

            return (1, (fallback, previous) =>
            {
                owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                EmitTupleShapeTest(
                    YRegisterTag,
                    0,
                    width,
                    fallback
                );
                EmitSavedTuplePart(
                    0,
                    width - 1,
                    XRegisterTag,
                    1
                );
                owner.Op(IsBinary, LabelTag, fallback);
                owner.Operand(XRegisterTag, 1);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(convert, previous);
                EmitOwnedRecordHeap(width + 4, 1);
                for (int index = 0; index < width - 1; index++)
                {
                    EmitSavedTuplePart(
                        0,
                        index,
                        XRegisterTag,
                        index + 1
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, width);
                for (int index = 1; index < width; index++)
                {
                    owner.Operand(XRegisterTag, index);
                }

                owner.Operand(XRegisterTag, 0);
                EmitResultWrapper(reply, XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
            );
        }

        private bool TryEmitSingletonOptionCall(Clause clause, int failure)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable modes, Pattern.List { Tail: null, Items: [Pattern.Literal option] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable original, Expr.List { Items: [Expr.Literal added], Tail: Expr.Variable flags }]
                        } open,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable value] }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                        Expr.Literal { Value: Atom reply },
                                        Expr.Call { Arguments: [Expr.Variable received, Expr.Variable previous] } convert]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable passthrough }]
                    }
                }
                || !DistinctBindings(input, modes, value) || !DistinctBindings(input, modes, other)
                || original.Name != input.Name || flags.Name != modes.Name || received.Name != value.Name
                || previous.Name != modes.Name || passthrough.Name != other.Name
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return false;
            }

            int fallback = Label();
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(Term.List(option.Value));
            EmitFrameAllocation(2, 1, 2);
            SaveOutgoingX(1, 0);
            EmitBranchCons(() => owner.LiteralOperand(added.Value), 1, 1);
            var at = EmitBranchCall(open, location);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                key,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(3, 1);
            EmitResultWrapper(reply, XRegisterTag, 0);
            owner.EmitFrameReturn();
            Mark(fallback);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool IsWrapperConversion(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out _)
            || call is { DynamicRemote: false, Module: ErlangModuleNames.Module, Arguments.Count: 1 }
                && !IsControlTransfer(call.Function, 1);

        private bool TryEmitProtectedListArgument(Clause clause)
        {
            if (clause.Patterns.Count < 2 || clause.Body is not Expr.Try
                {
                    Clauses: [], After: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable converted,
                            Value: Expr.Call { Arguments: [Expr.Variable last] } convert
                        },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable receiver, Expr.List { Tail: null, Items: [Expr.Literal tag, .., Expr.Variable result] } list]
                        } submit]
                    },
                    Catches: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom kind }, Pattern.Literal { Value: Atom reason }, var stack]
                            }], Body: var recovery
                        }]
                }
                || list.Items.Count != clause.Patterns.Count || !IsWildcard(stack)
                || !IsWrapperConversion(convert) || !TryResolveOrdinaryCallTarget(submit, out _)
                || !AttributeLiteral.TryNormalizeConstant(recovery, out Term replacement))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([converted, .. inputs]) || inputs[0].Name != receiver.Name
                || inputs[^1].Name != last.Name || result.Name != converted.Name)
            {
                return false;
            }

            int token = inputs.Length - 1;
            for (int index = 1; index < token; index++)
            {
                if (list.Items[index] is not Expr.Variable value || value.Name != inputs[index].Name)
                {
                    return false;
                }
            }

            int handler = Label();
            int raise = Label();
            // The last argument dies in the conversion. Only the earlier arguments cross the first call.
            EmitFrameAllocation(inputs.Length, inputs.Length);
            for (int slot = 0; slot < token; slot++)
            {
                SaveOutgoingX(token - slot - 1, slot);
            }

            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, token);
            var at = EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(2 * list.Items.Count, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int slot = 0; slot < token - 1; slot++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), 0, 0);
            }

            EmitBranchCons(() => owner.LiteralOperand(tag.Value), 0, 1);
            ReloadOutgoingY(token - 1, 0);
            EmitFrameInitialization(0, token);
            EmitBranchCall(submit, at);
            owner.Op(TryEnd, YRegisterTag, token);
            owner.EmitFrameReturn(inputs.Length);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.EmitAtomTest(
                0,
                kind.Name,
                raise,
                AtomTypeBits
            );
            owner.EmitAtomTest(1, reason.Name, raise);
            owner.EmitConstant(replacement, 0);
            owner.EmitFrameReturn(inputs.Length);
            Mark(raise);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitOwnershipProjection(Clause clause, int failure, bool validateOnly = false)
        {
            if (clause.Patterns is not [Pattern.Tuple record] || !ReadRecordColumns(record, out Atom tag, out var columns)
                || columns is not [(var index, Pattern.Variable pair)]
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable id, Pattern.Variable ignored] }, Value: Expr.Variable inspected
                    } match,
                        Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Self, DynamicRemote: false, Arguments: []
                        } self,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Variable required], Body: Expr.Variable returned },
                        {
                            Guard: null, Patterns: [var any],
                            Body: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Error,
                                DynamicRemote: false, Arguments: [Expr.Literal reason]
                            } error
                        }]
                    }]
                }
                || !DistinctBindings(pair, id) || ignored.Name == id.Name || ignored.Name == pair.Name
                || inspected.Name != pair.Name || returned.Name != pair.Name || required.Name != id.Name || !IsWildcard(any)
                || !owner.ResolvesErlangBif(self) || !owner.ResolvesErlangBif(error))
            {
                return false;
            }

            if (validateOnly)
            {
                return true;
            }

            int other = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                record.Items.Count
            );
            owner.EmitTuplePart(0, index, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                invalid
            );
            owner.EmitTuplePart(0, 0, 1);
            EmitNullaryValue(self, 2);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.EmitTypedRegister(2, PidTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.EmitConstant(reason.Value, 0);
            EmitPreparedTail(error, location);
            Mark(invalid);
            var at = location;
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }


        private bool TryEmitProjectedRequest(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable command],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable ignored, Pattern.Variable endpoint] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable objectInput] } lookup
                        },
                            Expr.Try
                        {
                            Body: Expr.Call { Arguments: [Expr.Variable target, Expr.Variable body, Expr.Literal timeout] } invoke,
                            Clauses: [{ Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable value }],
                            After: null, Catches.Count: >= 2
                        } attempt]
                    }
                }
                || !DistinctBindings(
                    input,
                    command,
                    ignored,
                    endpoint,
                    result
                )
                || objectInput.Name != input.Name || target.Name != endpoint.Name || body.Name != command.Name
                || result.Name != value.Name || !TryResolveOrdinaryCallTarget(invoke, out _)
                || owner.IsDeclaredNative((lookup.Function, 1))
                || !localFunctions.TryGetValue((lookup.Function, 1), out var definition)
                || definition.Clauses is not [{ Guard: null } getter] || !TryEmitOwnershipProjection(getter, 0, validateOnly: true))
            {
                return false;
            }

            var tags = new SortedSet<Atom>(Comparer<Atom>.Create(CompareAtoms));
            Term? common = null;
            foreach (var arm in attempt.Catches)
            {
                if (arm is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Tuple
                        {
                            Items: [
                                Pattern.Literal { Value: Atom { Name: ErlangExceptionClasses.Exit } },
                                Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable unused] }, var trace]
                        }]
                    }
                    || !IsWildcard(trace) || !tags.Add(tag) || !IsWildcard(unused) && !DistinctBindings(
                        input,
                        command,
                        ignored,
                        endpoint,
                        unused
                    )
                    || !AttributeLiteral.TryNormalizeConstant(arm.Body, out Term replacement)
                    || common is not null && !common.Equals(replacement))
                {
                    return false;
                }

                common = replacement;
            }

            int handler = Label();
            int recover = Label();
            int raise = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(lookup, location);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(timeout.Value, 2);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(invoke, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.EmitAtomTest(
                0,
                ErlangExceptionClasses.Exit,
                raise,
                AtomTypeBits
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                raise
            );
            owner.EmitTuplePart(1, 0, 0);
            EmitAtomMatrixSelection(0, raise, tags.Select(tag => (tag, recover)));
            Mark(recover);
            owner.EmitConstant(common!, 0);
            owner.EmitFrameReturn(2);
            Mark(raise);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitMembershipAlternatives(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable a, Pattern.Variable list, Pattern.Variable b],
                    Body: Expr.Sequence
                    {
                        Items: [_, _, _, Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.GuardAlternatives
                                {
                                    Items: [
                                            Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Variable one, Right: Expr.Variable two },
                                            Expr.Variable any]
                                },
                                Body: var denied
                            },
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: Expr.Variable enabled,
                                    Right: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable disabled }
                                },
                                Body: Expr.Call first
                            },
                            { Guard: Expr.Variable last, Body: Expr.Call second }]
                        } choice]
                    } sequence
                }
                || !AttributeLiteral.TryNormalizeConstant(denied, out Term rejection))
            {
                return false;
            }

            var tests = new List<(Pattern.Variable Output, Expr.Call Call, Term Key)>();
            foreach (Expr expression in sequence.Items.Take(3))
            {
                if (expression is not Expr.Match
                    {
                        Pattern: Pattern.Variable result,
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, DynamicRemote: false, Function: ListModuleNames.Member,
                            Arguments: [Expr.Literal key, Expr.Variable source]
                        } member
                    } || source.Name != list.Name)
                {
                    return false;
                }

                tests.Add((result, member, key.Value));
            }

            if (!DistinctBindings([a, list, b, .. tests.Select(test => test.Output)])
                || any.Name != tests[0].Output.Name || one.Name != tests[1].Output.Name || two.Name != tests[2].Output.Name
                || enabled.Name != one.Name || disabled.Name != two.Name || last.Name != two.Name
                || !Valid(first) || !Valid(second))
            {
                return false;
            }

            int alternate = Label();
            int reject = Label();
            int choose = Label();
            int next = Label();
            int accept = Label();
            int failed = Label();
            EmitBranchFrame(3, 2);
            var at = location;
            for (int index = 0; index < tests.Count; index++)
            {
                if (index > 0)
                {
                    SaveOutgoingX(0, 2 - index);
                    ReloadOutgoingY(3, 1);
                }

                owner.EmitConstant(tests[index].Key, 0);
                at = EmitBranchCall(tests[index].Call, at);
            }

            // Only lists:member/2 is known to return exactly true or false on success.
            Test(0, alternate);
            Test(null, reject, true);
            Mark(alternate);
            Test(1, choose);
            Mark(reject);
            owner.EmitConstant(rejection, 0);
            owner.EmitFrameReturn(5);
            Mark(choose);
            Test(0, next);
            Test(null, accept, true);
            Tail(first);
            Mark(next);
            Test(null, failed);
            Mark(accept);
            Tail(second);
            Mark(failed);
            owner.EmitArithmeticLine(choice.SourceLine, ref at);
            owner.instructions.WriteByte(IfEnd);

            return true;

            bool Valid(Expr.Call call) => call is
            {
                Module: null, DynamicRemote: false,
                Arguments: [Expr.Literal, Expr.Variable x, Expr.Variable y, Expr.Variable z]
            } && x.Name == a.Name && y.Name == list.Name && z.Name == b.Name && entries.ContainsKey((call.Function, 4));

            void Test(int? slot, int failure, bool inverse = false)
            {
                owner.Op(inverse ? ExactNotEqualTest : ExactEqualTest, LabelTag, failure);
                owner.Operand(slot.HasValue ? YRegisterTag : XRegisterTag, slot.GetValueOrDefault());
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            }

            void Tail(Expr.Call call)
            {
                ReloadOutgoingY(2, 3);
                ReloadOutgoingY(3, 2);
                ReloadOutgoingY(4, 1);
                owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);
                EmitTailLocal(owner.LocalCallTarget(call.Function, 4, entries[(call.Function, 4)]), 4, 5);
            }
        }

        private bool TryEmitCorrelatedStart(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable module, Pattern.Variable a, Pattern.Variable b, Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable token,
                            Value: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: []
                            } fresh
                        },
                            Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [
                                        Expr.Variable target,
                                        Expr.Tuple
                                {
                                    Items: [
                                                Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, Function: AutoImportNames.Self,
                                        DynamicRemote: false, Arguments: []
                                    } self,
                                                Expr.Variable reference, Expr.Variable input]
                                }, var initial]
                            } start,
                            Clauses: [
                            {
                                Guard: null,
                                Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable result] }],
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments: [Expr.Variable value, Expr.Variable secret, Expr.Variable x, Expr.Variable y]
                                } next
                            },
                            { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable returned }]
                        }]
                    }
                }
                || !DistinctBindings(
                    module,
                    a,
                    b,
                    options,
                    token,
                    result
                ) || !DistinctBindings(
                    module,
                    a,
                    b,
                    options,
                    token,
                    other
                )
                || target.Name != module.Name || reference.Name != token.Name || input.Name != options.Name
                || value.Name != result.Name || secret.Name != token.Name || x.Name != a.Name || y.Name != b.Name
                || returned.Name != other.Name || !owner.ResolvesErlangBif(fresh) || !owner.ResolvesErlangBif(self)
                || !AttributeLiteral.TryNormalizeConstant(initial, out Term seed)
                || !TryResolveOrdinaryCallTarget(start, out _) || !entries.TryGetValue((next.Function, 4), out int entry))
            {
                return false;
            }

            int fallback = Label();
            EmitBranchFrame(4, 0);
            Call(ErlangModuleNames.Module, fresh.Function, 0);
            EmitOwnedRecordHeap(4, 1);
            EmitNullaryValue(self, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(seed, 2);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(start, location);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                ok,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            EmitTailLocal(owner.LocalCallTarget(next.Function, 4, entry), 4, 4);
            Mark(fallback);
            owner.EmitFrameReturn(4);

            return true;
        }

        private bool TryEmitOwnershipEnvelope(Clause clause)
        {
            if (clause.Patterns.Count < 2 || clause.Body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Arguments: [Expr.Variable first, Expr.Tuple { Items: [Expr.Literal tag, ..] } tuple, Expr.Literal timeout]
                    } invoke,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom ok }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.RecordConstruction record },
                                    Expr.Tuple { Items: [Expr.Literal { Value: Atom reply }, Expr.Variable value] }]
                        }
                    },
                    { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable returned }]
                }
                || record.Wildcard is not null || record.Fields.Count != 2 || record.Definition.Fields.Count != 2
                || RecordExpressions.Create(record) is not
                {
                    Items: [
                        Expr.Literal { Value: Atom name }, Expr.Literal kind,
                        Expr.Tuple
                    {
                        Items: [
                                Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Self,
                            Arguments: []
                        } self,
                                Expr.Variable endpoint]
                    }]
                }
                || value.Name != bound.Name || returned.Name != other.Name || !owner.ResolvesErlangBif(self)
                || !TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([bound, .. inputs]) || !DistinctBindings([other, .. inputs])
                || inputs[0].Name != first.Name || first.Name != endpoint.Name || tuple.Items.Count != inputs.Length)
            {
                return false;
            }

            for (int index = 1; index < inputs.Length; index++)
            {
                if (tuple.Items[index] is not Expr.Variable source || source.Name != inputs[index].Name)
                {
                    return false;
                }
            }

            int fallback = Label();
            EmitFrameAllocation(inputs.Length, 1, inputs.Length + 1);
            SaveOutgoingX(0, 0);
            owner.EmitTupleHeader(XRegisterTag, inputs.Length, 1);
            owner.LiteralOperand(tag.Value);
            for (int index = 1; index < inputs.Length; index++)
            {
                owner.Operand(XRegisterTag, index);
            }

            owner.EmitConstant(timeout.Value, 2);
            EmitBranchCall(invoke, location);
            owner.EmitAtomTest(0, ok.Name, fallback);
            EmitOwnedRecordHeap(10, 0);
            EmitNullaryValue(self, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(name);
            owner.LiteralOperand(kind.Value);
            owner.Operand(XRegisterTag, 0);
            EmitResultWrapper(reply, XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(fallback);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitConvertingGenerator(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Arity != 1 || function.Clauses.Count is not (3 or 4)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var head], Tail: Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [var element],
                        Tail: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } recur
                    }
                }
                || recur.Function != function.Name || next.Name != tail.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.Clauses[^2] is not { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Nil } }
                || !IsEmptyListPattern(empty) || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable invalid],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                        Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable bad] }]
                    } error
                }
                || invalid.Name == VariableScopeNames.Wildcard || bad.Name != invalid.Name)
            {
                return false;
            }

            if (element is Expr.Block block)
            {
                element = block.Body;
            }

            if (function.Clauses.Count == 3 && !function.IsStrictRecursiveListMapper
                && head is Pattern.Variable projectedHead && DistinctBindings(projectedHead, tail)
                && (IsDirectStateBif(element, AutoImportNames.Hd, projectedHead.Name)
                    || IsDirectStateBif(element, AutoImportNames.Tl, projectedHead.Name)
                    || IsDirectStateBif(element, AutoImportNames.Get, projectedHead.Name)))
            {
                int finished = Label();
                owner.EmitNonemptyList(0, finished);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.Op(BifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ((Expr.Call)element).Function, 1));
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitFieldCall(1, owner.LocalCallTarget(function.Name, 1, entry));
                EmitOwnedRecordHeap(2, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
                EmitEnd(finished, Label());

                return true;
            }

            if (function.Clauses.Count == 4
                && function.Clauses[1] is
                {
                    Guard: null, Patterns: [Pattern.List { Items: [var ignored], Tail: Pattern.Variable more }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest] } skip
                }
                && IsWildcard(ignored) && more.Name != VariableScopeNames.Wildcard && more.Name == rest.Name && skip.Function == function.Name
                && head is Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable data] } && DistinctBindings(key, data, tail)
                && element is Expr.Tuple { Items: [Expr.Variable preserved, Expr.Call { Arguments: [Expr.Variable input] } convert] }
                && preserved.Name == key.Name && input.Name == data.Name && IsWrapperConversion(convert))
            {
                int mismatch = Label();
                int end = Label();
                int improper = Label();
                owner.EmitNonemptyList(0, end);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                EmitTupleShapeTest(
                    XRegisterTag,
                    1,
                    2,
                    mismatch
                );
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 1);
                owner.Op(GetTupleElement, XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(1, 1, 0);
                EmitBranchCall(convert, location);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                EmitLoopCall();
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(2);
                Mark(mismatch);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, null);
                EmitEnd(end, improper);

                return true;
            }

            if (function.Clauses.Count != 3 || head is not Pattern.Variable item || !DistinctBindings(item, tail)
                || element is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Guard: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, Function: AutoImportNames.IsBinary,
                            DynamicRemote: false, Arguments: [Expr.Variable guarded]
                        } test,
                        Patterns: [Pattern.Variable same], Body: Expr.Call { Arguments: [Expr.Variable source] } transform
                    },
                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }], Body: Expr.Literal alternative }]
                } decision
                || selector.Name != item.Name || same.Name != item.Name || guarded.Name != item.Name || source.Name != item.Name
                || !owner.ResolvesErlangBif(test) || !IsWrapperConversion(transform) || !atom.Equals(alternative.Value))
            {
                return false;
            }

            int literal = Label();
            int join = Label();
            int emptyList = Label();
            int rejected = Label();
            int badCase = Label();
            owner.EmitNonemptyList(0, emptyList);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            owner.Op(IsBinary, LabelTag, literal);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(transform, location);
            SaveOutgoingX(0, 0);
            JumpTo(join);
            Mark(literal);
            owner.EmitAtomTest(0, atom.Name, badCase);
            owner.Op(Move, AtomTag, owner.Intern(atom.Name));
            owner.Operand(YRegisterTag, 0);
            Mark(join);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitLoopCall();
            EmitOwnedRecordHeap(2, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            EmitEnd(emptyList, rejected);
            Mark(badCase);
            EmitCaseEnd(new BeamSourceLocation(decision.PreprocessorFile, decision.SourceLine));

            return true;

            void EmitLoopCall()
            {
                owner.EmitLine(location);
                owner.EmitFieldCall(1, owner.LocalCallTarget(function.Name, 1, entry));
            }

            void EmitEnd(int done, int invalidInput)
            {
                Mark(done);
                owner.EmitNilTest(XRegisterTag, 0, invalidInput);
                owner.instructions.WriteByte(Return);
                Mark(invalidInput);
                EmitOwnedRecordHeap(3, 1);
                EmitResultWrapper(Term.A(ErlangErrorReasons.BadGenerator), XRegisterTag, 0);
                owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, error.Function, 1));
            }
        }

        // Extract only the nested carrier that the head must check. Keep
        // both tuples live until a field is actually needed across calls.
        private bool TryEmitProjectedApplyTail(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable suffix, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } row],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable combined, Value: Expr.Binary
                                { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable tail }
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable module, Value: Expr.Call create },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable appended, Value: Expr.Binary
                                { Operator: ErlangOperators.Append, Left: Expr.Variable start, Right: var ending } append
                            },
                        Expr.Call { Arguments: [Expr.Variable selected, Expr.Call nested] } consume,
                        Expr.Call repeat,
                        Expr.Call finish]
                        }
                    }]
                || !DistinctBindings(
                    suffix,
                    combined,
                    module,
                    appended
                )
                || suffix.Name != tail.Name || !MatchesVariables(create.Arguments, combined)
                || start.Name != combined.Name || !MatchesVariables(nested.Arguments, appended)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(nested, out _)
                || !TryResolveOrdinaryCallTarget(consume, out _) || !TryResolveOrdinaryCallTarget(repeat, out _)
                || !AttributeLiteral.TryNormalizeConstant(ending, out var end)
                || AttributeLiteral.TryNormalizeConstant(prefix, out var list) is false || list is not Cons
                || ReadFixedApply(finish) is not
                {
                    Module: Expr.Variable receiver, Function: Expr.Literal { Value: Atom member },
                    Arguments: [Expr.List { Tail: null, Items: var properties }]
                }
                || receiver.Name != module.Name || properties.Count < 3 || properties.Count + 1 >= FirstReservedXRegister)
            {
                return false;
            }

            var heads = new List<Term>();
            while (list is Cons cell)
            {
                heads.Add(cell.Head);
                list = cell.Tail;
            }

            var fields = row.Items.ToArray();
            int carrier = Array.FindIndex(fields, field => field is Erlang.Pattern.Tuple);
            int shared = Array.FindIndex(fields, field => field is Erlang.Pattern.Variable v && v.Name == selected.Name);
            if (list is not Nil || shared < 1 || carrier < 1 || fields[carrier] is not Erlang.Pattern.Tuple product
                || product.Items.Count < 2 || product.Items.Count >= properties.Count
                || product.Items.Any(item => item is not Erlang.Pattern.Variable { })
                || fields[shared] is not Erlang.Pattern.Variable value || !MatchesVariables(repeat.Arguments, value))
            {
                return false;
            }

            var projected = new List<(Erlang.Pattern.Variable Name, int Slot, int Index)>();
            for (int i = 0; i < product.Items.Count; i++)
            {
                projected.Add(((Erlang.Pattern.Variable)product.Items[i], 1, i));
            }

            for (int i = 1; i < fields.Length; i++)
            {
                if (i == carrier || i == shared || IsWildcard(fields[i]))
                {
                    continue;
                }

                if (fields[i] is not Erlang.Pattern.Variable bound)
                {
                    return false;
                }

                projected.Add((bound, 2, i));
            }

            if (properties.Count != projected.Count
                || !DistinctBindings([suffix, combined, module, appended, value, .. projected.Select(p => p.Name)]))
            {
                return false;
            }

            var keys = new List<Atom>();
            for (int i = 0; i < properties.Count; i++)
            {
                if (properties[i] is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, Expr.Variable field] }
                    || field.Name != projected[i].Name.Name)
                {
                    return false;
                }

                keys.Add(key);
            }

            if (!HasProvenRecordInput(
                function,
                1,
                tag.Name,
                fields.Length
            ))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            owner.EmitTuplePart(1, carrier, 2);
            owner.EmitTupleCheck(2, product.Items.Count, failure);
            EmitFrameAllocation(3, 4, heads.Count * ConsHeapWords);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            for (int i = heads.Count - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(heads[i]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(i == 0 ? YRegisterTag : XRegisterTag, i == 0 ? 1 : 0);
            }

            owner.MoveToX0(YRegisterTag, 1);
            var previous = EmitBranchCall(create, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(end, 1);
            var concatenate = new Expr.Call(ErlangModuleNames.Module, ErlangOperators.Append, [start, ending]) { SourceLine = append.SourceLine };
            previous = EmitBranchCall(concatenate, previous);
            previous = EmitBranchCall(nested, previous);
            owner.EmitTuplePart(
                3,
                shared,
                0,
                YRegisterTag,
                YRegisterTag
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 0);
            previous = EmitBranchCall(consume, previous);
            owner.MoveToX0(YRegisterTag, 0);
            EmitRangeTrim(1, 3);
            previous = EmitBranchCall(repeat, previous);

            EmitOwnedRecordHeap(keys.Count * (3 + ConsHeapWords), 0);
            for (int i = 0; i < projected.Count; i++)
            {
                owner.EmitTuplePart(
                    projected[i].Slot,
                    projected[i].Index,
                    i,
                    YRegisterTag
                );
            }

            int? rest = null;
            for (int i = keys.Count - 1; i >= 0; i--)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, i);
                owner.LiteralOperand(keys[i]);
                owner.Operand(XRegisterTag, i);
                EmitBranchCons(() => owner.Operand(XRegisterTag, i), rest, i);
                rest = i;
            }

            owner.EmitConstant(member, 2);
            ReloadOutgoingY(0, 1);
            owner.EmitCallLine(finish, previous);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 3);

            return true;
        }

        private bool TryEmitGuardedDynamicTail(FunctionDefinition function)
        {
            if (TryEmitProjectedApplyTail(function))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                { Guard: Expr.GuardAlternatives { Items: [Expr.Binary first, Expr.Binary second] }, Body: var body } match,
                { Guard: null, Body: Expr.Call tail } fallback]
                || !HasUnconditionalParameters(match) || !HasUnconditionalParameters(fallback)
                || !AttributeLiteral.TryNormalizeConstant(body, out var result)
                || ReadFixedApply(tail) is not { } apply)
            {
                return false;
            }

            // Equality with [] is exact even under ==. Its failure removes
            // nil from the input type on the next guard alternative.
            int tested = ReadEquality(first, out var empty);
            if (tested < 0 || empty is not Nil || ReadEquality(second, out var other) != tested
                || other is not (BitString or Atom))
            {
                return false;
            }

            string[] parameters = fallback.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            Expr[] operands = [.. apply.Arguments, apply.Module, apply.Function];
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int live = 0;
            for (int destination = 0; destination < operands.Length; destination++)
            {
                if (operands[destination] is Expr.Variable variable
                    && Array.IndexOf(parameters, variable.Name) is >= 0 and var source)
                {
                    live = Math.Max(live, source + 1);
                    if (source != destination)
                    {
                        moves.Add((destination, source));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(operands[destination], out var constant))
                {
                    constants.Add((destination, constant));
                }
                else
                {
                    return false;
                }
            }

            int success = Label();
            int retry = Label();
            owner.Op(ExactNotEqualTest, LabelTag, success);
            owner.Operand(XRegisterTag, tested);
            owner.LiteralOperand(empty);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.EmitTypedRegister(tested, NonNilTypeBits);
            owner.LiteralOperand(other);
            Mark(success);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            Mark(retry);
            EmitFrameAllocation(live, 0);
            owner.EmitOrderedTailMoves(moves, constants);
            owner.EmitCallLine(tail, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, apply.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, 0);

            return true;

            int ReadEquality(Expr.Binary comparison, out Term? value)
            {
                value = null;
                if (comparison.Operator is not (ErlangOperators.ExactEqual or ErlangOperators.NumericEqual)
                    || comparison.Left is not Expr.Variable input
                    || !AttributeLiteral.TryNormalizeConstant(comparison.Right, out var literal))
                {
                    return -1;
                }

                value = literal;

                return Array.FindIndex(match.Patterns.ToArray(), p => p is Pattern.Variable variable && variable.Name == input.Name);
            }
        }

        private bool TryEmitEntryDynamicApplyTail(Clause clause)
        {
            if (TryEmitCheckedRecordApplyTail(clause))
            {
                return true;
            }

            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding, Value: Expr.Call prefix },
                        .., Expr.Call tail
                    ]
                } chain)
            {
                return false;
            }

            var apply = ReadFixedApply(tail);
            if (apply is null && !(IsApplyBif(tail) && tail.Arguments[2] is Expr.Variable))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(binding.Name, StringComparer.Ordinal)
                || ReadEntryCall(prefix, parameters) is not { } first)
            {
                return false;
            }

            // Only X0 survives as the result of each call. Earlier bindings
            // may not be read again, including as selectors of the apply.
            var bound = new HashSet<string>(parameters, StringComparer.Ordinal) { binding.Name };
            var intermediates = new List<EntryCall>();
            string result = binding.Name;
            for (int index = 1; index < chain.Items.Count - 1; index++)
            {
                if (chain.Items[index] is not Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } next,
                        Value: Expr.Call operation
                    }
                    || !bound.Add(next.Name) || ReadEntryCall(operation, [result]) is not { } entry)
                {
                    return false;
                }

                intermediates.Add(entry);
                result = next.Name;
            }

            IReadOnlyList<Expr> operands = apply is { } dynamic
                ? [.. dynamic.Arguments, dynamic.Module, dynamic.Function] : tail.Arguments;
            var registerMoves = new List<(int Destination, int Source)>();
            var stackMoves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            for (int destination = 0; destination < operands.Count; destination++)
            {
                switch (operands[destination])
                {
                    case Expr.Variable variable when variable.Name == result:
                        if (destination != 0)
                        {
                            registerMoves.Add((destination, 0));
                        }
                        break;
                    case Expr.Variable { Name: not VariableScopeNames.Wildcard } variable
                        when Array.IndexOf(parameters, variable.Name) is >= 0 and var source:
                        stackMoves.Add((destination, source));
                        break;
                    default:
                        if (!AttributeLiteral.TryNormalizeConstant(operands[destination], out Term constant))
                        {
                            return false;
                        }

                        constants.Add((destination, constant));
                        break;
                }
            }

            int[] saved = stackMoves.Select(move => move.Source).Distinct().OrderDescending().ToArray();
            int live = Math.Max(EntryCallLiveCount(first, parameters), saved.DefaultIfEmpty(-1).Max() + 1);
            EmitFrameAllocation(live, saved.Length);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved[slot],
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(first);
            var previous = CallLocation(prefix, location);
            foreach (var entry in intermediates)
            {
                EmitEntryCall(entry, previous);
                previous = CallLocation(entry.Call, previous);
            }

            owner.EmitOrderedTailMoves(
                registerMoves,
                constants,
                stackMoves.Select(move => (move.Destination, Array.IndexOf(saved, move.Source))).ToList()
            );
            if (apply is { } fixedApply)
            {
                owner.EmitCallLine(tail, previous);
                owner.Op(TailDynamicApply, BeamWire.UnsignedTag, fixedApply.Arguments.Count);
                owner.Operand(BeamWire.UnsignedTag, saved.Length);
            }
            else
            {
                EmitPreparedFrameTail(new EntryCall(
                    tail,
                    ErlangModuleNames.Module,
                    registerMoves,
                    constants
                ), previous, saved.Length);
            }

            return true;
        }

        private bool TryEmitCheckedRecordApplyTail(Clause clause)
        {
            if (owner.ModuleOptimizationDisabled || clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Patterns.Count == 0 || clause.Patterns.Count + 2 > FirstReservedXRegister
                || clause.Body is not Expr.Sequence sequence)
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            IReadOnlyList<Expr> body = sequence.Items;
            string? emptyTail = null;
            if (body.Count == 3 && body[0] is Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } alias,
                    Value: Expr.List { Items.Count: 0, Tail: null } or Expr.Literal { Value: Nil }
                } && !parameters.Contains(alias.Name, StringComparer.Ordinal))
            {
                emptyTail = alias.Name;
                body = body.Skip(1).ToArray();
            }

            if (body is not [
                Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } receiver,
                    Value: Expr.RecordAccess { Value: Expr.Variable { Name: not VariableScopeNames.Wildcard } original } outer
                },
                Expr.Call
                {
                    Arguments: [
                        Expr.RecordAccess { Value: Expr.Variable fieldReceiver } inner,
                        Expr.Literal { Value: Atom method },
                        Expr.List arguments
                    ]
                } call
                ] || original.Name != parameters[0] || receiver.Name != fieldReceiver.Name
                || receiver.Name == emptyTail || parameters.Contains(receiver.Name, StringComparer.Ordinal)
                || !IsApplyBif(call))
            {
                return false;
            }

            var forwarded = new List<Expr>();
            Expr? tail = arguments;
            while (tail is Expr.List list)
            {
                forwarded.AddRange(list.Items);
                tail = list.Tail;
            }

            // Keep an evaluated nonempty list binding on the original apply path.
            if (tail is not null and not Expr.Literal { Value: Nil }
                && !(tail is Expr.Variable name && name.Name == emptyTail)
                || forwarded.Count != parameters.Length
                || forwarded[0] is not Expr.Variable first || first.Name != receiver.Name)
            {
                return false;
            }

            for (int index = 1; index < forwarded.Count; index++)
            {
                if (forwarded[index] is not Expr.Variable { Name: not VariableScopeNames.Wildcard } argument || argument.Name != parameters[index])
                {
                    return false;
                }
            }

            var callLocation = CallLocation(call, location);
            var outerFailureLocation = new BeamSourceLocation(outer.PreprocessorFile, outer.SourceLine);
            var innerFailureLocation = new BeamSourceLocation(inner.PreprocessorFile, inner.SourceLine);
            int innerFailure = Label();
            int outerFailure = Label();
            EmitDetailRecordTest(
                0,
                outer.Arity,
                Term.A(outer.Name),
                outerFailure
            );
            owner.EmitTuplePart(0, outer.Index, 0);
            EmitDetailRecordTest(
                0,
                inner.Arity,
                Term.A(inner.Name),
                innerFailure
            );

            EmitFrameAllocation(parameters.Length, 0);
            owner.EmitTuplePart(0, inner.Index, parameters.Length);
            owner.EmitConstant(method, parameters.Length + 1);
            owner.EmitCallLine(call, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, parameters.Length);
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(innerFailure);
            if (innerFailureLocation.Line > 0 && innerFailureLocation != callLocation)
            {
                owner.EmitLine(innerFailureLocation);
            }

            owner.Op(BadRecord, XRegisterTag, 0);
            Mark(outerFailure);
            if (outerFailureLocation.Line > 0)
            {
                owner.EmitLine(outerFailureLocation);
            }

            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private (Expr Module, Expr Function, IReadOnlyList<Expr> Arguments)? ReadFixedApply(Expr.Call call)
        {
            if (call.Arguments is not [
                var module,
                var function,
                Expr.List { Tail: null } arguments
            ] || module is not (Expr.Variable or Expr.Literal { Value: Atom })
                || function is not (Expr.Variable or Expr.Literal { Value: Atom })
                || arguments.Items.Count + 2 > FirstReservedXRegister
                || module is Expr.Literal && function is Expr.Literal)
            {
                return null;
            }

            if (!call.DynamicRemote && !IsApplyBif(call))
            {
                return null;
            }

            return (module, function, arguments.Items);
        }

        private bool IsApplyBif(Expr.Call call) =>
            !call.DynamicRemote && call.Function == AutoImportNames.Apply && call.Arguments.Count == 3
            && (call.Module == ErlangModuleNames.Module
                || call.Module is null && !entries.ContainsKey((call.Function, call.Arguments.Count))
                    && owner.ResolveExternalModule(call.Function, call.Arguments.Count) == ErlangModuleNames.Module);
    }
}
