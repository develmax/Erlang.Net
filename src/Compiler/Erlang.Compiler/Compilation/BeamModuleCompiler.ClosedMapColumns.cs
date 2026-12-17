using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDisjointCollectionRows(FunctionDefinition function)
        {
            if (variables.Count != 0 || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable field }] }],
                    Body: Expr.Call mapCall
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head, var last], Tail: null }],
                    Body: Expr.Call listCall
                },
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Case decision },
                { Guard: null, Patterns: [Erlang.Pattern.Variable rest], Body: Expr.Call fallback }]
                || !TryReadPatternAlias(alias, out var list, out var shape)
                || shape is not Erlang.Pattern.List { Items: [var first], Tail: { } tail }
                || !IsWildcard(first) || !IsWildcard(tail) || IsWildcard(list) || IsWildcard(rest)
                || !IsEmptyListPattern(last) || !IsProjectionCall(mapCall, field) || !IsProjectionCall(listCall, head)
                || !IsProjectionCall(fallback, rest)
                || decision.Value is not Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.All, DynamicRemote: false,
                    Arguments: [Expr.Fun { SelfName: null } predicate, Expr.Variable source]
                } test || source.Name != list.Name || !HasClosureInputs(predicate, [list])
                || !ReadBooleanBranches(decision, out var positive, out var negative)
                || negative is not Expr.Call { Module: { } module } reject || !IsProjectionCall(reject, list)
                || positive is not Expr.Sequence
                {
                    Items: [Expr.Call { DynamicRemote: false, Module: not null } effect,
                        Expr.Call
                    {
                        DynamicRemote: false, Module: not null,
                        Arguments: [Expr.Fun { SelfName: null } action, Expr.Variable items]
                    } consume]
                }
                || items.Name != list.Name || !HasClosureInputs(action, [list]))
            {
                return false;
            }

            var constants = new Term[effect.Arguments.Count];
            for (int i = 0; i < constants.Length; i++)
            {
                if (!TryFoldSourceConstant(effect.Arguments[i], out var value))
                {
                    return false;
                }
                constants[i] = value;
            }

            // Cons and map constructors cannot overlap. Preserve X0 for a
            // failed suffix test and for the default row on a missing key.
            int maps = Label();
            int general = Label();
            int alternate = Label();
            int other = Label();
            owner.EmitNonemptyList(0, maps);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitColumnComparison(2, Term.List(Nil.Value), general);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(listCall, location);

            // Only the predicate path needs a frame. Its input is the only
            // value live across the predicate and the successful effect.
            Mark(general);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 1, 1);
            SaveOutgoingX(0, 0);
            EmitGeneralClosure(predicate, heapChecked: true);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(test, location);
            EmitColumnComparison(0, Term.A(ErlangBooleanAtoms.True), alternate);
            for (int i = constants.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(constants[i], i);
            }
            var after = EmitBranchCall(effect, at);
            owner.EmitClosureAllocation(0, 0, 1);
            EmitGeneralClosure(action, heapChecked: true);
            ReloadOutgoingY(0, 1);
            EmitClosedAtomTail(consume, 1, after);

            Mark(alternate);
            ReloadOutgoingY(0, 0);
            owner.EmitCallLine(reject, at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, reject.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, 1);

            Mark(maps);
            EmitCheckedMapRead(
                0,
                key,
                1,
                other
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(mapCall, location);
            Mark(other);
            EmitPreparedTail(fallback, location);

            return true;

            bool IsProjectionCall(Expr.Call call, Erlang.Pattern.Variable binding) =>
                !call.DynamicRemote && !IsWildcard(binding) && MatchesVariables(call.Arguments, binding)
                && (call.Module is not null || entries.ContainsKey((call.Function, 1)));
        }

        private bool TryEmitMapPrefixChoice(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [MapPattern { Fields.Count: 2 } specific],
                    Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call result] }
                },
                {
                    Guard: null, Patterns: [MapPattern { Fields.Count: 2 } common],
                    Body: Expr.Sequence { Items: [Expr.Call other, Expr.Call fallback] }
                }]
                || !HasClosedMapSource(function) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(other, out _)
                || result.DynamicRemote || result.Module is not null || fallback.DynamicRemote || fallback.Module is not null
                || !entries.TryGetValue((result.Function, 2), out int yes) || !entries.TryGetValue((fallback.Function, 1), out int no))
            {
                return false;
            }

            if (common.Fields.FirstOrDefault(field => field.Value is MapPattern) is not
                {
                    Key: Expr.Literal { Value: Atom mapKey }, Value: MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom shared }, Value: Erlang.Pattern.Variable id }]
                    }
                }
                || common.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Variable) is not
                { Key: Expr.Literal { Value: Atom valueKey }, Value: Erlang.Pattern.Variable item }
                || mapKey.Equals(valueKey) || MapKeyOrder.Compare(mapKey, valueKey) >= 0
                || specific.Fields.FirstOrDefault(field => field.Key is Expr.Literal key && key.Value.Equals(mapKey))?.Value is not
                    MapPattern { Fields.Count: 2 } child
                || specific.Fields.FirstOrDefault(field => field.Key is Expr.Literal key && key.Value.Equals(valueKey))?.Value is not
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload] }
                || child.Fields.FirstOrDefault(field => field.Key is Expr.Literal key && key.Value.Equals(shared))?.Value is not Erlang.Pattern.Variable same
                || child.Fields.FirstOrDefault(field => field.Value is MapPattern) is not
                {
                    Key: Expr.Literal { Value: Atom extra }, Value: MapPattern
                    {
                        Fields: [
                            { Key: Expr.Literal { Value: Atom inner }, Value: Erlang.Pattern.Variable code }]
                    }
                }
                || shared.Equals(extra) || !DistinctBindings(id, item) || !DistinctBindings(same, payload, code)
                || !MatchesVariables(effect.Arguments, same) || !MatchesVariables(other.Arguments, id)
                || !MatchesVariables(result.Arguments, code, payload) || !MatchesVariables(fallback.Arguments, item))
            {
                return false;
            }

            // The mandatory projections fail to function_clause. Once both
            // are available only the specific row can reject the optional
            // path. Keep the original payload in X2 for that continuation.
            int alternate = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (mapKey, XRegisterTag, 1),
                (valueKey, XRegisterTag, 2)
            );
            EmitCheckedMapRead(
                1,
                shared,
                3,
                failure
            );
            EmitKnownMapFields(
                XRegisterTag,
                1,
                alternate,
                (extra, XRegisterTag, 0)
            );
            EmitCheckedMapRead(
                0,
                inner,
                0,
                alternate
            );
            EmitDetailRecordTest(
                2,
                2,
                tag,
                alternate
            );
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(effect, location);
            EmitSavedTuplePart(
                1,
                1,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(result.Function, 2, yes), 2, 2);
            Mark(alternate);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(2, 0);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(other, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(fallback.Function, 1, no), 1, 1);

            return true;
        }

        private sealed record MapGuardPair(
            Atom TagKey,
            Term Tag,
            Atom ValueKey,
            Term Excluded
        );

        private static MapGuardPair? ReadMapGuardPair(
            MapPattern current,
            Expr.Variable tested,
            Term excluded,
            params Erlang.Pattern.Variable[] prior
        )
        {
            if (current.Fields.Count != 2
                || current.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Literal) is not
                { Key: Expr.Literal { Value: Atom tagKey }, Value: Erlang.Pattern.Literal tag }
                || current.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Variable) is not
                { Key: Expr.Literal { Value: Atom keyName }, Value: Erlang.Pattern.Variable value }
                || tested.Name != value.Name || IsWildcard(value) || !IndependentVariables(prior, value) || tagKey.Equals(keyName))
            {
                return null;
            }

            return new(
                tagKey,
                tag.Value,
                keyName,
                excluded
            );
        }

        private void EmitMapGuardPair(MapGuardPair pair, int source, int failure)
        {
            EmitMapTypeTest(source, failure);
            EmitKnownMapFields(
                XRegisterTag,
                source,
                failure,
                (pair.TagKey, XRegisterTag, source + 1),
                (pair.ValueKey, XRegisterTag, source)
            );
            EmitColumnComparison(source + 1, pair.Tag, failure);
            EmitColumnComparison(
                source,
                pair.Excluded,
                failure,
                ExactNotEqualTest
            );
        }

        private bool TryEmitMapMailbox(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable mode, Erlang.Pattern.Variable state],
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [var option] } get, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable detail] }],
                                        Body: Expr.Call replay
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable missing], Body: Expr.Literal }]
                                },
                        Expr.Call { Arguments: [Expr.Call { Arguments: [var seed] } read] } clean, Expr.Literal result]
                            }
                        },
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: Expr.Literal except },
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, AliasPattern selective] }],
                            Body: Expr.Call { Arguments: [Expr.Variable old, Expr.Call append] } direct
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal same, AliasPattern general] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call update },
                            Expr.Call { Arguments: [Expr.Variable next, Expr.Call put] } processed]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Call retry }]
                    }
                }]
                || !DistinctBindings(mode, state) || !IndependentVariables([detail], mode, state)
                || !IndependentVariables([missing], mode, state) || !IndependentVariables([ignored], mode, state)
                || !TryFoldSourceConstant(option, out var setting) || !TryFoldSourceConstant(seed, out var subject)
                || !MatchesVariables(replay.Arguments, state)
                || !TryResolveOrdinaryCallTarget(get, out _) || !TryResolveOrdinaryCallTarget(replay, out _)
                || !Normal(read) || !Normal(clean)
                || !TryReadPatternAlias(selective, out var a, out var first)
                || first is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom shared }, Value: MapPattern
                            {
                                Fields: [{ Key: Expr.Literal { Value: Atom optional }, Value: MapPattern leaf }]
                            }
                        }]
                }
                || !DistinctBindings(mode, state, a)
                || ReadMapGuardPair(
                    leaf,
                    tested,
                    except.Value,
                    mode,
                    state,
                    a
                ) is not { } guard
                || !TryReadPatternAlias(general, out var b, out var second)
                || second is not MapPattern { Fields.Count: 2 } fallback || !DistinctBindings(
                    mode,
                    state,
                    b,
                    changed
                )
                || fallback.Fields.FirstOrDefault(f => f.Key is Expr.Literal key && key.Value.Equals(shared))?.Value
                    is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom required }, Value: var inner }] }
                || fallback.Fields.FirstOrDefault(f => IsEffectWildcard(f.Value))?.Key is not Expr.Literal { Value: Atom outer }
                || !IsEffectWildcard(inner) || outer.Equals(shared) || !tag.Equals(same.Value)
                || !Loop(direct) || !Loop(processed) || !Loop(retry) || !MatchesVariables(retry.Arguments, mode, state)
                || old.Name != mode.Name || next.Name != changed.Name || !MatchesVariables(append.Arguments, state, a)
                || !MatchesVariables(update.Arguments, mode, b) || !MatchesVariables(put.Arguments, state, b)
                || !TryResolveOrdinaryCallTarget(append, out _) || !TryResolveOrdinaryCallTarget(update, out _)
                || !TryResolveOrdinaryCallTarget(put, out _) || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            int scan = Label();
            int wait = Label();
            int discard = Label();
            int alternate = Label();
            int terminate = Label();
            int release = Label();
            EmitFrameAllocation(2, 3);
            owner.InitStackSlot(0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionTest(IsTuple, 0, terminate);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                discard,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitCheckedMapRead(
                0,
                shared,
                1,
                discard
            );
            EmitMapTypeTest(1, discard);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                alternate,
                (optional, XRegisterTag, 2)
            );
            EmitMapGuardPair(guard, 2, alternate);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 1);
            Continue(append, location);

            // Only the common projection remains valid when the guard
            // fails. Validate the second row before consuming its message.
            Mark(alternate);
            EmitMapPresence(1, required, discard);
            EmitMapPresence(0, outer, discard);
            SaveOutgoingX(0, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(2, 0);
            owner.InitStackSlot(2);
            var at = EmitBranchCall(update, location);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 2);
            Continue(put, at);

            Mark(terminate);
            EmitColumnComparison(0, stop, discard);
            owner.instructions.WriteByte(RemoveMessage);
            owner.InitStackSlot(2);
            owner.EmitConstant(setting, 0);
            at = EmitBranchCall(get, location);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                release
            );
            ReloadOutgoingY(1, 0);
            owner.InitStackSlot(1);
            EmitBranchCall(replay, at);
            Mark(release);
            owner.EmitConstant(subject, 0);
            at = EmitBranchCall(read, at);
            EmitBranchCall(clean, at);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(3);
            Mark(discard);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(entry, 2, 3);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool Normal(Expr.Call call) => !call.DynamicRemote
                && (TryResolveOrdinaryCallTarget(call, out _) || call.Function == AutoImportNames.Unlink && owner.ResolvesErlangBif(call));

            bool Loop(Expr.Call call) => call.Module is null && !call.DynamicRemote && call.Function == function.Name;

            void Continue(Expr.Call call, BeamSourceLocation previous)
            {
                EmitBranchCall(call, previous);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitTailLocal(entry, 2, 1);
            }
        }

        private bool TryEmitGuardedMapPath(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [AliasPattern alias, Erlang.Pattern.Variable context],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: Expr.Literal except },
                    Body: Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal stop },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Call selected }]
                    } decision
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original, Erlang.Pattern.Variable ignored], Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: var discarded, Value: Expr.Call effect }, Expr.Literal returned]
                    }
                }]
                || !TryReadPatternAlias(alias, out var map, out var shape) || shape is not MapPattern current
                || !IndependentVariables([ignored], original) || IsWildcard(original) || IsWildcard(map)
                || !IsEffectWildcard(discarded) || !MatchesVariables(effect.Arguments, original) || !MatchesVariables(selected.Arguments, map)
                || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(check, out _)
                || selected.DynamicRemote || selected.Module is not null || !entries.TryGetValue((selected.Function, 1), out int entry)
                || ReadConstantArguments(check.Arguments) is not { } constants || constants.Length >= FirstReservedXRegister)
            {
                return false;
            }

            var path = new List<Atom>();
            while (current.Fields is [{ Key: Expr.Literal { Value: Atom key }, Value: MapPattern nested }])
            {
                path.Add(key);
                current = nested;
            }

            if (path.Count == 0 || ReadMapGuardPair(
                current,
                tested,
                except.Value,
                context,
                map
            ) is not { } guard)
            {
                return false;
            }

            int fallback = Label();
            int proceed = Label();
            int skip = Label();
            int invalid = Label();
            int source = 0;
            foreach (var step in path)
            {
                EmitCheckedMapRead(
                    source,
                    step,
                    1,
                    fallback
                );
                source = 1;
            }

            EmitMapGuardPair(guard, source, fallback);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            for (int i = constants.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(constants[i], i);
            }

            EmitBranchCall(check, location);
            EmitBooleanSelector(proceed, skip, invalid);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(selected.Function, 1, entry), 1, 1);
            Mark(skip);
            owner.EmitConstant(stop.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(fallback);
            EmitFrameAllocation(1, 0);
            EmitBranchCall(effect, location);
            owner.EmitConstant(returned.Value, 0);
            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision));

            return true;
        }

        // For a closed chain of map constructors and updates, join all
        // possible field values, irrespective of key. Do not infer a type
        // for an individual field from the last update on just one edge.
        private int ReadMapValueUnion(FunctionDefinition target, int argument)
        {
            var seen = new HashSet<(string Name, int Arity, int Argument)>();
            int types = 0;
            bool seeded = false;

            return Input(target, argument) && seeded ? types : 0;

            bool Input(FunctionDefinition function, int index)
            {
                if (owner.IsDeclaredNative((function.Name, function.Arity)))
                {
                    return false;
                }

                return !seen.Add((function.Name, function.Arity, index))
                    || HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (caller, call) =>
                        caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                            && MapValue(caller, row, call.Arguments[index]))
                    );
            }

            bool MapValue(FunctionDefinition function, Clause row, Expr expression)
            {
                switch (expression)
                {
                    case Expr.Variable input:
                        for (int i = 0; i < row.Patterns.Count; i++)
                        {
                            var pattern = row.Patterns[i];
                            if (pattern is Erlang.Pattern.Variable v && v.Name == input.Name
                                || pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out _)
                                    && binding.Name == input.Name)
                            {
                                return Input(function, i);
                            }
                        }

                        return false;
                    case Expr.Call { Module: null, DynamicRemote: false } call
                        when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var next)
                            && !owner.IsDeclaredNative((next.Name, next.Arity)):
                        return !seen.Add((next.Name, next.Arity, -1))
                            || next.Clauses.All(arm => MapValue(next, arm, arm.Body));
                    case Expr.Map map:
                        if (map.Base is null)
                        {
                            seeded = true;
                        }
                        else if (!MapValue(function, row, map.Base))
                        {
                            return false;
                        }

                        return map.Fields.All(field => Value(field.Value, row, map.Base));
                    case Expr.Literal { Value: MapTerm literal }:
                        seeded = true;

                        return literal.Entries.All(field => Literal(field.Value));
                    default:
                        return false;
                }
            }

            bool Literal(Term value)
            {
                if (value is Integer)
                {
                    types |= IntegerTypeBits;

                    return true;
                }

                if (value is Nil)
                {
                    types |= ProperListTypeBits;

                    return true;
                }

                return false;
            }

            bool Value(Expr value, Clause row, Expr? basis)
            {
                if (value is Expr.Literal literal)
                {
                    return Literal(literal.Value);
                }

                if (value is Expr.List { Tail: null } || value is Expr.List { Items.Count: > 0, Tail: Expr.Variable tail }
                    && FromMap(row, basis, tail.Name))
                {
                    types |= ProperListTypeBits;

                    return true;
                }

                // A successful integer step on a field known to contain
                // integers or lists must have started with an integer.
                if (value is Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable field, Right: Expr.Literal { Value: Integer }
                    } && FromMap(row, basis, field.Name))
                {
                    types |= IntegerTypeBits;

                    return true;
                }

                return false;
            }

            static bool FromMap(Clause row, Expr? basis, string name) => row.Patterns.Any(pattern =>
                basis is Expr.Variable source && pattern is AliasPattern alias && TryReadPatternAlias(alias, out var whole, out var shape) && whole.Name == source.Name
                && shape is MapPattern map && map.Fields.Any(field => field.Value is Erlang.Pattern.Variable value && value.Name == name));
        }

        private bool TryEmitCountedMapUpdate(FunctionDefinition function, int failure)
        {
            if (!owner.CoreMapCallsEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern first, Erlang.Pattern.Variable unused], Body: Expr.Map
                    {
                        Base: Expr.Variable full, Fields: [
                            {
                                Exact: false, Key: Expr.Literal { Value: Atom counter }, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable count,
                                    Right: Expr.Literal { Value: Integer delta }
                                } increment
                            }]
                    }
                },
                {
                    Guard: null, Patterns: [AliasPattern second, Erlang.Pattern.Variable item], Body: Expr.Map
                    {
                        Base: Expr.Variable partial,
                        Fields.Count: 2
                    } extension
                }]
                || !TryReadPatternAlias(first, out var complete, out var a) || !TryReadPatternAlias(second, out var active, out var b)
                || a is not MapPattern { Fields.Count: 2 } primary || b is not MapPattern { Fields.Count: 2 } alternate
                || complete.Name != full.Name || active.Name != partial.Name
                || primary.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Literal) is not
                { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Literal { Value: Integer limit } }
                || key.Equals(counter) || primary.Fields.FirstOrDefault(field => field.Key is Expr.Literal k && k.Value.Equals(counter))?.Value
                    is not Erlang.Pattern.Variable total || total.Name != count.Name
                || !DistinctBindings(complete, total) || !IndependentVariables([unused], complete, total)
                || extension.Fields.FirstOrDefault(field => field.Key is Expr.Literal k && k.Value.Equals(key)) is not
                {
                    Exact: false, Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                        Left: Expr.Variable size, Right: Expr.Literal { Value: Integer step }
                    } decrease
                }
                || extension.Fields.FirstOrDefault(field => field.Value is Expr.List) is not
                { Exact: false, Key: Expr.Literal { Value: Atom list }, Value: Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable rest } }
                || key.Equals(list) || item.Name != element.Name
                || alternate.Fields.FirstOrDefault(field => field.Key is Expr.Literal k && k.Value.Equals(key))?.Value is not Erlang.Pattern.Variable slots
                || alternate.Fields.FirstOrDefault(field => field.Key is Expr.Literal k && k.Value.Equals(list))?.Value is not Erlang.Pattern.Variable prefix
                || !DistinctBindings(
                    active,
                    item,
                    slots,
                    prefix
                ) || slots.Name != size.Name || prefix.Name != rest.Name
                || ReadMapValueUnion(function, 0) != (IntegerTypeBits | ProperListTypeBits))
            {
                return false;
            }

            int extend = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (key, XRegisterTag, 2)
            );
            owner.Op(ExactEqualTest, LabelTag, extend);
            owner.EmitTypedRegister(2, IntegerTypeBits | ProperListTypeBits);
            owner.LiteralOperand(limit);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                extend,
                (counter, XRegisterTag, 3)
            );
            Arithmetic(
                increment,
                delta,
                3,
                1
            );
            EmitMapInstruction(
                false,
                0,
                0,
                2,
                1
            );
            owner.LiteralOperand(counter);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(extend);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (list, XRegisterTag, 3)
            );
            Arithmetic(
                decrease,
                step,
                2,
                2
            );
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitMapInstruction(
                false,
                0,
                0,
                3,
                2
            );
            foreach (var field in new[] { key, list }.OrderBy(atom => atom, MapKeyOrder))
            {
                owner.LiteralOperand(field);
                owner.Operand(XRegisterTag, field.Equals(key) ? 2 : 1);
            }

            owner.instructions.WriteByte(Return);

            return true;

            void Arithmetic(
                Expr.Binary operation,
                Integer amount,
                int source,
                int target
            )
            {
                var at = location;
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, 4);
                owner.EmitTypedRegister(source, IntegerTypeBits | ProperListTypeBits);
                owner.LiteralOperand(amount);
                owner.Operand(XRegisterTag, target);
            }
        }

        private bool TryEmitProjectedMapSingleton(FunctionDefinition function)
        {
            if (!owner.CoreMapCallsEnabled || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer stop }], Body: var skip },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Map { Base: null, Fields.Count: 3 } result]
                    }
                }]
                || !TryFoldSourceConstant(skip, out var empty) || empty is not Nil || IsWildcard(input)
                || result.Fields.FirstOrDefault(field => field.Value is Expr.Map) is not
                {
                    Exact: false, Key: Expr.Literal { Value: Atom extra }, Value: Expr.Map
                    {
                        Base: null, Fields: [
                            { Exact: false, Key: Expr.Literal { Value: Atom stamp }, Value: Expr.Call { Arguments.Count: 0 } read }]
                    }
                }
                || result.Fields.FirstOrDefault(field => field.Value is Expr.Tuple) is not
                {
                    Exact: false, Key: Expr.Literal { Value: Atom payload }, Value: Expr.Tuple
                    {
                        Items: [
                        var text, Expr.List { Tail: null, Items: [Expr.Variable value] }]
                    }
                }
                || value.Name != input.Name || !TryFoldSourceConstant(text, out var prefix) || !TryResolveOrdinaryCallTarget(read, out _)
                || result.Fields.Any(field => field.Exact || field.Key is not Expr.Literal { Value: Atom })
                || result.Fields.Select(field => ((Expr.Literal)field.Key).Value).Distinct().Count() != 3
                || result.Fields.FirstOrDefault(field => field.Key is Expr.Literal key && !key.Value.Equals(extra)
                    && !key.Value.Equals(payload)) is not { Key: Expr.Literal { Value: Atom third }, Value: var literal }
                || !TryFoldSourceConstant(literal, out var constant)
                || !HasOnlyLocalCalls(
                    function,
                    1,
                    (caller, call) => call.Arguments[0] is Expr.Variable variable
                    && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                        && row.Patterns.Select((pattern, i) => (pattern, i)).Any(arg => arg.pattern is MapPattern map
                            && map.Fields.Any(field => field.Value is Erlang.Pattern.Variable v && v.Name == variable.Name)
                            && ReadMapValueUnion(caller, arg.i) == (IntegerTypeBits | ProperListTypeBits)))
                ))
            {
                return false;
            }

            int build = Label();
            owner.Op(ExactEqualTest, LabelTag, build);
            owner.EmitTypedRegister(0, IntegerTypeBits | ProperListTypeBits);
            owner.LiteralOperand(stop);
            owner.EmitLiteralReturn(empty);
            Mark(build);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(read, location);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                1
            );
            owner.LiteralOperand(stamp);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(5, 1);
            EmitWindowSingleton(YRegisterTag, 0, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(prefix);
            owner.Operand(XRegisterTag, 1);
            EmitMapInstruction(
                false,
                0,
                null,
                2,
                3
            );
            foreach (var field in new[] { extra, payload, third }.OrderBy(atom => atom, MapKeyOrder))
            {
                owner.LiteralOperand(field);
                if (field.Equals(third))
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(XRegisterTag, field.Equals(extra) ? 0 : 1);
                }
            }

            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private void EmitMapPresence(int register, Atom key, int failure)
        {
            owner.Op(HasMapFields, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.LiteralOperand(key);
        }

        private bool TryEmitNestedMapDefault(FunctionDefinition function)
        {
            if (!owner.CoreMapCallsEnabled || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var request] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Module: "maps", Function: "get", DynamicRemote: false,
                                        Arguments: [Expr.Literal { Value: Atom option }, Expr.Variable input, Expr.Literal defaultValue]
                                    }, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Call
                                        {
                                            Arguments: [var prefix, Expr.Map { Base: null } map]
                                        } notify
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal }]
                                } selection,
                            Expr.Call { Module: null, DynamicRemote: false, Arguments: [var next, Expr.Variable whole] } done]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable unused],
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: var destination,
                                Right: Expr.Tuple { Items: [var label, Expr.Variable body] }
                            } send
                        }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable _], Body: Expr.Literal fallback }]
                || !TryReadPatternAlias(alias, out var message, out var shape) || shape is not MapPattern { Fields.Count: 2 } outer
                || outer.Fields.FirstOrDefault(f => IsEffectWildcard(f.Value))?.Key is not Expr.Literal { Value: Atom required }
                || outer.Fields.FirstOrDefault(f => f.Value is AliasPattern) is not
                { Key: Expr.Literal { Value: Atom nested }, Value: AliasPattern inner }
                || nested.Equals(required) || !TryReadPatternAlias(inner, out var data, out var child)
                || child is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom present }, Value: var field }] } || !IsEffectWildcard(field)
                || !DistinctBindings(message, data) || !IndependentVariables([unused], message, data)
                || body.Name != message.Name || whole.Name != message.Name || input.Name != data.Name
                || defaultValue.Value is not Atom { Name: ErlangBooleanAtoms.False }
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !entries.TryGetValue((done.Function, 2), out int tail)
                || !TryFoldSourceConstant(request, out var subject) || !TryFoldSourceConstant(prefix, out var before)
                || !TryFoldSourceConstant(next, out var after) || !TryFoldSourceConstant(destination, out var receiver)
                || !TryFoldSourceConstant(label, out var key))
            {
                return false;
            }

            // A nested map with a single effectful value can be built
            // directly in X0. Schedule the effect before constructing
            // the parent, keeping literal fields in the constant pool.
            var items = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            Expr.Call? produce = null;
            Atom? stamp = null;
            foreach (var member in map.Fields)
            {
                if (member.Exact || member.Key is not Expr.Literal { Value: Atom column } || items.ContainsKey(column))
                {
                    return false;
                }

                if (TryFoldSourceConstant(member.Value, out var term))
                {
                    items.Add(column, term);
                }
                else if (produce is null && member.Value is Expr.Map
                {
                    Base: null, Fields: [
                        { Exact: false, Key: Expr.Literal { Value: Atom generated }, Value: Expr.Call { Arguments.Count: 0 } call }]
                }
                    && TryResolveOrdinaryCallTarget(call, out _))
                {
                    produce = call;
                    stamp = generated;
                    items.Add(column, null);
                }
                else
                {
                    return false;
                }
            }

            if (produce is null || stamp is null)
            {
                return false;
            }

            int reject = Label();
            int direct = Label();
            int create = Label();
            int resume = Label();
            int invalid = Label();
            EmitMapTypeTest(0, reject);
            bool first = MapKeyOrder.Compare(required, nested) < 0;
            if (first)
            {
                EmitMapPresence(0, required, reject);
            }

            EmitKnownMapFields(
                XRegisterTag,
                0,
                reject,
                (nested, XRegisterTag, 1)
            );
            if (!first)
            {
                EmitMapPresence(0, required, reject);
            }

            EmitMapTypeTest(1, reject);
            EmitMapPresence(1, present, reject);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(subject, 0);
            var at = EmitBranchCall(lookup, location);
            EmitColumnComparison(0, missing.Value, direct);
            EmitKnownMapFields(
                YRegisterTag,
                0,
                create,
                (option, XRegisterTag, 0)
            );
            owner.EmitAtomSelection(
                0,
                invalid,
                ErlangBooleanAtoms.False,
                create,
                ErlangBooleanAtoms.True,
                resume
            );
            Mark(create);
            owner.InitStackSlot(0);
            at = EmitBranchCall(produce, at);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                1
            );
            owner.LiteralOperand(stamp);
            owner.Operand(XRegisterTag, 0);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                items.Count,
                1
            );
            foreach (var (column, constant) in items)
            {
                owner.LiteralOperand(column);
                if (constant is not null)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }

            owner.EmitConstant(before, 0);
            EmitBranchCall(notify, at);
            Mark(resume);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(after, 0);
            EmitTailLocal(owner.LocalCallTarget(done.Function, 2, tail), 2, 2);
            Mark(direct);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(key);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(receiver, 0);
            EmitMessageSource(send, location);
            owner.EmitFrameReturn(2);
            Mark(reject);
            owner.EmitLiteralReturn(fallback.Value);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(selection));

            return true;
        }

        // A named closure can jump straight back to its entry when no
        // capture or materialized self value is needed by either row.
        private bool TryEmitRecursiveMapField(FunctionDefinition function, int failure)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || !owner.CoreMapCallsEnabled
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || recursiveClosure is not { SelfName: { } self, CaptureCount: 0, GuardFailure: null }
                || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [AliasPattern alias], Body: Expr.Apply
                    {
                        Function: Expr.Variable recur, Arguments: [
                        Expr.Map { Base: Expr.Variable basis, Fields: [{ Exact: true, Key: Expr.Literal key, Value: Expr.Variable payload }] } update]
                    }
                },
                { Guard: null, Patterns: [MapPattern final], Body: Expr.Call consume }]
                || recur.Name != self || !TryReadPatternAlias(alias, out var map, out var shape)
                || shape is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom column }, Value: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable item]
                            }
                        }]
                }
                || !DistinctBindings(map, tag, item) || map.Name == self || tag.Name == self || item.Name == self
                || basis.Name != map.Name || payload.Name != item.Name || !column.Equals(key.Value)
                || ReadAtomMapFields(final) is not { Length: >= 2 } fields || fields.Length >= FirstReservedXRegister - 1
                || !fields.Any(f => f.Key.Equals(column)) || fields.Any(f => f.Variable.Name == self)
                || !DistinctBindings(fields.Select(f => f.Variable).ToArray()) || !TryResolveOrdinaryCallTarget(consume, out _)
                || consume.Arguments.Count != fields.Length || consume.Arguments.Any(arg => arg is not Expr.Variable))
            {
                return false;
            }

            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(guard, tag.Name, keys) || keys.Distinct().Count() < 2)
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            var extra = new List<(Atom, int, int)>();
            foreach (var field in fields)
            {
                if (field.Key.Equals(column))
                {
                    registers.Add(field.Variable.Name, 1);
                }
                else
                {
                    registers.Add(field.Variable.Name, extra.Count + 2);
                    extra.Add((field.Key, XRegisterTag, extra.Count + 2));
                }
            }

            var moves = new List<(int, int)>();
            var used = new HashSet<int>();
            for (int i = 0; i < consume.Arguments.Count; i++)
            {
                if (!registers.TryGetValue(((Expr.Variable)consume.Arguments[i]).Name, out int source) || !used.Add(source))
                {
                    return false;
                }

                if (source != i)
                {
                    moves.Add((i, source));
                }
            }

            int entry = owner.nextLabel - 1;
            int fallback = Label();
            int repeat = Label();
            EmitCheckedMapRead(
                0,
                column,
                1,
                failure
            );
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                fallback
            );
            owner.EmitTuplePart(1, 0, 2);
            EmitAtomMatrixSelection(2, fallback, keys.Distinct().OrderBy(atom => atom, MapKeyOrder).Select(atom => (atom, repeat)));
            Mark(repeat);
            owner.EmitTuplePart(1, 1, 1);
            var at = location;
            owner.EmitArithmeticLine(((Expr.Apply)function.Clauses[0].Body).SourceLine, ref at);
            EmitMapInstruction(
                true,
                0,
                0,
                2,
                1
            );
            owner.LiteralOperand(column);
            owner.Operand(XRegisterTag, 1);
            EmitTailLocal(entry, 1, null);
            Mark(fallback);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                extra.ToArray()
            );
            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(consume, location);

            return true;
        }

        private bool TryEmitClosedMapColumns(FunctionDefinition function, int failure)
        {
            if (TryEmitRecursiveMapField(function, failure))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (!function.IsInlineFailure && (TryEmitDisjointCollectionRows(function) || TryEmitMapPrefixChoice(function, failure) || TryEmitGuardedMapPath(function) || TryEmitCountedMapUpdate(function, failure) || TryEmitProjectedMapSingleton(function) || TryEmitMapMailbox(function) || TryEmitNestedMapDefault(function)))
            {
                return true;
            }

            if (ReadCheckedMapProjection(function) is { } projected)
            {
                EmitCheckedMapProjection(projected, failure);

                return true;
            }

            return (function.Clauses is [{ Patterns: [MapPattern] }, ..] && function.Clauses.Count <= 2
                    || function.Clauses is [{ Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.List], Body: Expr.Sequence { Items.Count: 3 } }])
                && HasClosedMapSource(function)
                && (TryEmitMapColumnEffect(function, failure) || TryEmitMapColumnSequence(function, failure) || TryEmitMapColumnApply(function, failure));
        }

        private sealed record CheckedMapProjection(
            Atom Tag,
            int Width,
            int Field,
            Atom Key,
            Expr.Match Match,
            Expr.Call Reject,
            Term Reason
        );

        private CheckedMapProjection? ReadCheckedMapProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern pattern, Value: Expr.Variable source } match,
                            Expr.Case
                        {
                            Value: Expr.Call { Function: AutoImportNames.Self, DynamicRemote: false, Arguments.Count: 0 } self,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Variable expected], Body: Expr.Variable result },
                            { Guard: null, Patterns: [var other], Body: Expr.Call { Arguments: [var reason] } reject }
                                ]
                        }
                        ]
                    }
                }
            ]
                || !ReadOnlyField(tuple, out int index, out var tag) || tuple.Items[index] is not Erlang.Pattern.Variable data
                || ReadAtomMapFields(pattern) is not [var field] || !DistinctBindings(data, field.Variable)
                || source.Name != data.Name || result.Name != data.Name || expected.Name != field.Variable.Name
                || !IsEffectWildcard(other) || !owner.ResolvesErlangBif(self) || reject.DynamicRemote
                || !owner.ResolvesErlangBif(reject) || !IsControlTransfer(reject.Function, 1)
                || !AttributeLiteral.TryNormalizeConstant(reason, out var value))
            {
                return null;
            }

            return new(
                tag,
                tuple.Items.Count,
                index,
                field.Key,
                match,
                reject,
                value
            );
        }

        private void EmitCheckedMapProjection(CheckedMapProjection plan, int failure)
        {
            int rejected = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                plan.Tag,
                plan.Width
            );
            owner.EmitTuplePart(0, plan.Field, 0);
            EmitMapTypeTest(0, invalid);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                invalid,
                (plan.Key, XRegisterTag, 1)
            );
            EmitReceiverSelf(2);
            owner.Op(ExactEqualTest, LabelTag, rejected);
            owner.EmitTypedRegister(2, PidTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(rejected);
            owner.EmitConstant(plan.Reason, 0);
            EmitRegisterTailTarget(plan.Reject with { Module = ErlangModuleNames.Module }, 1, location);
            EmitColumnMatchFailure(
                invalid,
                plan.Match,
                XRegisterTag,
                0
            );
        }

        private void EmitColumnMatchFailure(
            int failure,
            Expr.Match match,
            int tag,
            int source
        )
        {
            Mark(failure);
            if (match.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            }
            owner.Op(BadMatch, tag, source);
        }

        private void EmitColumnRecordFailure(
            int failure,
            Expr.RecordAccess record,
            int tag,
            int source
        )
        {
            Mark(failure);
            if (record.SourceLine > 0)
            {
                owner.EmitLine(new BeamSourceLocation(record.PreprocessorFile ?? location.File, record.SourceLine));
            }
            owner.Op(BadRecord, tag, source);
        }

        private bool TryEmitMapColumnApply(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable method], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern pattern, Value: Expr.Variable from } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.RecordAccess { Value: Expr.Variable value } record },
                            Expr.Call
                        {
                            Arguments: [Expr.Variable module, Expr.Variable name,
                                    Expr.List { Items: [Expr.Variable receiver], Tail: Expr.Variable tail }]
                        } apply
                        ]
                    }
                }
            ]
                || ReadAtomMapFields(pattern) is not [var field]
                || !DistinctBindings(
                    input,
                    method,
                    rest,
                    field.Variable,
                    target
                )
                || from.Name != input.Name || value.Name != field.Variable.Name || receiver.Name != value.Name
                || module.Name != target.Name || name.Name != method.Name || tail.Name != rest.Name
                || record.Index <= 0 || record.Index >= record.Arity || !IsApplyBif(apply))
            {
                return false;
            }

            int invalid = Label();
            int missing = Label();
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (field.Key, XRegisterTag, 3)
            );
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                3,
                Term.A(record.Name),
                record.Arity
            );
            EmitOwnedRecordHeap(2, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 1, 0);
            owner.EmitTuplePart(3, record.Index, 1);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitRegisterTailTarget(apply with { Module = ErlangModuleNames.Module }, 3, location);
            EmitColumnRecordFailure(
                invalid,
                record,
                XRegisterTag,
                3
            );
            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitMapColumnEffect(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Literal { Value: Atom test } }] }],
                    Body: Expr.Literal done
                },
                {
                    Guard: null, Patterns: [MapPattern pattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: var ignored,
                            Value: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable argument, var value] } action
                        },
                            Expr.Literal result
                        ]
                    }
                }
            ]
                || ReadAtomMapFields(pattern) is not [var field] || !field.Key.Equals(key) || !IsEffectWildcard(ignored)
                || IsWildcard(field.Variable) || field.Variable.Name != argument.Name
                || !AttributeLiteral.TryNormalizeConstant(value, out var argumentValue))
            {
                return false;
            }

            int other = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (key, XRegisterTag, 1)
            );
            owner.EmitAtomTest(1, test.Name, other);
            owner.EmitLiteralReturn(done.Value);
            Mark(other);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(argumentValue, 1);
            EmitBranchCall(action, location);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitMapColumnSequence(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [MapPattern map] } row]
                || ReadAtomMapFields(map) is not [var a, var b] || !DistinctBindings(a.Variable, b.Variable))
            {
                return false;
            }

            Expr.Call probe;
            Expr.Call consume;
            Expr.Call cleanup;
            Atom required;
            Atom? unchanged = null;
            Term? final = null;
            Expr.Case? choice = null;
            switch (row.Body)
            {
                case Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom check }, Value: Expr.Call read },
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call middle },
                        Expr.Call release,
                        Expr.Variable returned
                    ]
                } when returned.Name == saved.Name && DistinctBindings(a.Variable, b.Variable, saved):
                    probe = read;
                    consume = middle;
                    cleanup = release;
                    required = check;
                    break;
                case Expr.Case
                {
                    Value: Expr.Call select, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }],
                        Body: Expr.Sequence { Items: [Expr.Call forward, Expr.Call effect, Expr.Literal result] }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }], Body: Expr.Literal same }
                    ]
                } decision when same.Value.Equals(no) && !yes.Equals(no):
                    probe = select;
                    consume = forward;
                    cleanup = effect;
                    required = yes;
                    unchanged = no;
                    final = result.Value;
                    choice = decision;
                    break;
                default:
                    return false;
            }

            if (!MatchesVariables(probe.Arguments, a.Variable))
            {
                (a, b) = (b, a);
            }

            if (!MatchesVariables(probe.Arguments, a.Variable) || !MatchesVariables(consume.Arguments, a.Variable, b.Variable)
                || !MatchesVariables(cleanup.Arguments, a.Variable)
                || !TryResolveOrdinaryCallTarget(probe, out var firstModule)
                || !TryResolveOrdinaryCallTarget(consume, out var middleModule)
                || !TryResolveOrdinaryCallTarget(cleanup, out var lastModule))
            {
                return false;
            }

            int invalid = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (a.Key, XRegisterTag, 1),
                (b.Key, XRegisterTag, 2)
            );
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(probe with { Module = firstModule }, location);
            if (unchanged is null)
            {
                owner.EmitAtomTest(0, required.Name, invalid);
                ReloadOutgoingY(1, 1);
                EmitFrameInitialization(1, 2);
            }
            else
            {
                int skip = Label();
                int use = Label();
                EmitAtomMatrixSelection(0, invalid, new[] { (required, use), (unchanged!, skip) }.OrderBy(p => p.Item1, AtomDispatchOrder));
                Mark(skip);
                owner.EmitFrameReturn(2);
                Mark(use);
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
            }

            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(consume with { Module = middleModule }, at);
            if (final is null)
            {
                SaveOutgoingX(0, 1);
            }
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, final is null ? 1 : 0);
            EmitBranchCall(cleanup with { Module = lastModule }, at);
            if (final is null)
            {
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(invalid);
                owner.EmitLine(CallLocation(probe, location));
                owner.Op(BadMatch, XRegisterTag, 0);
            }
            else
            {
                owner.EmitConstant(final, 0);
                owner.EmitFrameReturn(0);
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(choice!));
            }

            return true;
        }
    }
}
