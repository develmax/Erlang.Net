using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private const int LocalAtomOrTupleType = AtomTypeBits | TupleTypeBits;

    private int? ReadLocalAtomTupleClauses(IReadOnlyList<Clause> clauses)
    {
        int result = 0;
        foreach (Clause clause in clauses)
        {
            if (ReadLocalAtomTupleResult(clause.Body) is not int type)
            {
                return null;
            }

            result |= type;
        }

        return result;
    }

    private int? ReadLocalAtomTupleResult(Expr expression) => expression switch
    {
        Expr.Literal { Value: Atom } => AtomTypeBits,
        Expr.Tuple or Expr.Literal { Value: TupleTerm } => TupleTypeBits,
        Expr.Sequence { Items.Count: > 0 } sequence => ReadLocalAtomTupleResult(sequence.Items[^1]),
        Expr.Block block => ReadLocalAtomTupleResult(block.Body),
        Expr.Match match => ReadLocalAtomTupleResult(match.Value),
        Expr.Case decision => ReadLocalAtomTupleClauses(decision.Clauses),
        Expr.If decision => ReadLocalAtomTupleClauses(decision.Clauses),
        Expr.Call call when IsKnownNonreturningLocalResult(call) => 0,
        _ => null
    };

    private sealed partial class GeneralEmitter
    {
        private bool ProvesChoiceInput(
            FunctionDefinition target,
            int column,
            Atom alternative,
            Atom? tag
        )
        {
            return AllPrivateSources(target, column, IsChoice);

            bool IsChoice(Expr.Call call) =>
                call is { Module: null, DynamicRemote: false }
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var producer)
                && HasClosedLocalAtomTupleResult(call, alternative)
                && (tag is null || owner.ReadClosedTaggedCallResult(
                    producer,
                    2,
                    tag.Name,
                    localFunctions,
                    allowAtom: true
                ) == LocalAtomOrTupleType);
        }

        // Follow straight-line producer bindings and forwarded parameters.
        // A binding is usable only after its match. Reject open uses,
        // escaped fun references, shadowed calls and cycles.
        private bool AllPrivateSources(FunctionDefinition target, int column, Func<Expr.Call, bool> accept)
            => AllPrivateArguments(target, column, argument => argument is Expr.Call call && accept(call));

        private bool AllPrivateArguments(FunctionDefinition target, int column, Func<Expr, bool> accept)
        {
            var active = new HashSet<(string Name, int Arity, int Column)>();
            var proven = new HashSet<(string Name, int Arity, int Column)>();

            return Follow(target, column);

            bool Follow(FunctionDefinition function, int position)
            {
                var key = (function.Name, function.Arity, position);
                if (proven.Contains(key))
                {
                    return true;
                }

                if (!active.Add(key) || active.Count > MaximumCaseResultContexts
                    || owner.IsDeclaredNative((function.Name, function.Arity)))
                {
                    return false;
                }

                bool valid = HasOnlyLocalCalls(function, function.Arity,
                    (caller, call) => Accepts(caller, call, call.Arguments[position]));
                active.Remove(key);
                if (valid)
                {
                    proven.Add(key);
                }

                return valid;
            }

            bool Accepts(FunctionDefinition caller, Expr.Call call, Expr argument)
            {
                if (argument is not Expr.Variable variable)
                {
                    return accept(argument);
                }

                var rows = caller.Clauses.Where(row => HasUnshadowedInvocation(row, call)).ToArray();

                return rows.Length > 0 && rows.All(FromRow);

                bool FromRow(Clause row)
                {
                    for (int index = 0; index < row.Patterns.Count; index++)
                    {
                        if (row.Patterns[index] is Pattern.Variable parameter && parameter.Name == variable.Name)
                        {
                            return Follow(caller, index);
                        }
                    }

                    if (row.Body is not Expr.Sequence sequence)
                    {
                        return false;
                    }

                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(part => ReferenceEquals(part, call)))
                        {
                            return false;
                        }

                        if (item is Expr.Match { Pattern: Pattern.Variable bound, Value: var producer }
                            && bound.Name == variable.Name)
                        {
                            return accept(producer);
                        }
                    }

                    return false;
                }
            }
        }

        private bool TryEmitChoiceProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable payload] },
                            Value: Expr.Call { Module: null, DynamicRemote: false } call
                        },
                        Expr.Variable result]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || payload.Name != result.Name
                || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), payload])
                || !MatchesVariables(call.Arguments, clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var definition)
                || owner.ReadClosedTaggedCallResult(
                    definition,
                    2,
                    tag.Name,
                    localFunctions,
                    allowAtom: true
                ) != LocalAtomOrTupleType)
            {
                return false;
            }

            // The failure term can be rematerialized only for one atom.
            var alternatives = definition.Clauses.SelectMany(row => LocalFunctionEntries.Walk(row.Body))
                .OfType<Expr.Literal>().Select(item => item.Value).OfType<Atom>().Distinct();
            var miss = alternatives.FirstOrDefault(atom => HasClosedLocalAtomTupleResult(call, atom));
            if (miss is null)
            {
                return false;
            }

            int invalid = Label();
            EmitFrameAllocation(function.Arity, 0);
            EmitBranchCall(call, location);
            owner.Op(IsTuple, LabelTag, invalid);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn();
            Mark(invalid);
            owner.instructions.WriteByte(BadMatch);
            owner.LiteralOperand(miss);

            return true;
        }

        private bool TryEmitChoiceProducer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable table],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { DynamicRemote: false } lookup, Clauses: [
                        {
                            Guard: null,
                            Patterns: [Pattern.List
                            {
                                Tail: null, Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable field] }]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom found }, Expr.Variable returned] }
                        },
                        { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Atom absent } }]
                    }
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(input, table, field)
                || !MatchesVariables(lookup.Arguments, table, input) || key.Name != input.Name || returned.Name != field.Name)
            {
                return false;
            }

            // Keep the selector intact until the final match. The nil test
            // separates the two arms, and a repeated key is an exact test.
            int nil = Label();
            int invalid = Label();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(0, 0);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
            EmitBranchCall(lookup, location);
            owner.Op(IsNonemptyList, LabelTag, nil);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitTupleArityGuard(1, 2, invalid);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.EmitTuplePart(1, 0, 2);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(found);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(nil);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(1);
            Mark(invalid);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitChoiceUpdate(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                            Pattern.Tuple { Items: [Pattern.Variable count, Pattern.Variable state] }]
                    }, Pattern.Variable parameter],
                    Body: Expr.Tuple
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus, Left: Expr.Variable number,
                            Right: Expr.Literal { Value: Integer step }
                        } advance,
                        Expr.Call { DynamicRemote: false } update]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom miss }, Pattern.Variable other],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { DynamicRemote: false } effect,
                        Expr.Tuple
                        {
                            Items: [Expr.Literal initial, Expr.Call
                            {
                                DynamicRemote: false, Arguments: [Expr.List { Tail: null, Items: [Expr.Variable singleton] }]
                            } create]
                        }]
                    }
                }]
                || !DistinctBindings(count, state, parameter) || IsWildcard(other)
                || count.Name != number.Name || !MatchesVariables(update.Arguments, parameter, state)
                || !MatchesVariables(effect.Arguments, other) || singleton.Name != other.Name
                || !ProvesChoiceInput(
                    function,
                    0,
                    miss,
                    tag
                ))
            {
                return false;
            }

            int empty = Label();
            owner.Op(IsTuple, LabelTag, empty);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            owner.EmitTuplePart(0, 1, 2);
            EmitTupleArityGuard(2, 2, failure);
            owner.EmitTuplePart(2, 0, 0);
            var at = location;
            owner.EmitArithmeticLine(advance.SourceLine, ref at);
            EmitCheckedArithmetic(advance.Operator, 3);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(2, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(update, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(empty);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 1);
            at = EmitBranchCall(effect, location);
            EmitOwnedRecordHeap(2, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitRangeTrim(1, 0);
            EmitBranchCall(create, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(initial.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private ChoiceContinuation? ReadCountedCallback(
            Expr body,
            Pattern.Tuple product,
            Pattern.Variable[] bindings
        )
        {
            if (product.Items is not [Pattern.Variable number, Pattern.Variable collection]
                || !DistinctBindings(number, collection)
                || body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [var ignored, Pattern.Variable tail] },
                        Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Literal split, Expr.Variable source] } partition
                    },
                    Expr.Call
                    {
                        DynamicRemote: false,
                        Arguments: [
                            Expr.Fun { SelfName: null } action, Expr.Binary
                        {
                            Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                            Left: Expr.Variable before, Right: Expr.Literal { Value: Integer step }
                        } first,
                            Expr.Variable rest]
                    } invoke,
                    Expr.Binary { Left: Expr.Variable after, Right: Expr.Literal { Value: Integer delta } } second]
                }
                || !IsWildcard(ignored) || !DistinctBindings([.. bindings, tail])
                || !HasNoLiveCaptures(action, [.. bindings, tail])
                || collection.Name != source.Name || before.Name != number.Name || after.Name != number.Name
                || rest.Name != tail.Name || first.Operator != second.Operator || !step.Equals(delta))
            {
                return null;
            }

            return new(
                invalid =>
            {
                EmitFrameAllocation(2, 1);
                owner.Op(GetTupleElement, XRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTuplePart(1, 1, 1);
                owner.EmitConstant(split.Value, 0);
                var at = EmitBranchCall(partition, location);
                EmitTupleArityGuard(0, 2, invalid);
                owner.EmitClosureAllocation(0, 1, 1);
                EmitGeneralClosure(action, heapChecked: true, destination: 1);
                owner.EmitArithmeticLine(first.SourceLine, ref at);
                EmitCheckedArithmetic(first.Operator, 2);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(step);
                owner.Operand(XRegisterTag, 2);
                owner.EmitTuplePart(0, 1, 0);
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                at = EmitBranchCall(invoke, at);

                // Only the successful edge of the first arithmetic operation
                // proves the saved operand numeric across the callback.
                owner.EmitArithmeticLine(second.SourceLine, ref at);
                EmitCheckedArithmetic(second.Operator, 0);
                owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
                owner.LiteralOperand(delta);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            },
                true,
                () => owner.EmitCallLine(partition, location)
            );
        }

        private bool TryEmitClosedChoiceCallback(FunctionDefinition function, int failure)
        {
            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Pattern.Variable parameter],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: not null, Arguments: [
                            Expr.Fun { SelfName: null } closure, var seed, Expr.Variable collection]
                    } fold
                }]
                && !IsWildcard(parameter) && parameter.Name == collection.Name && HasNoLiveCaptures(closure, [parameter])
                && TryFoldSourceConstant(seed, out var initial))
            {
                owner.EmitClosureAllocation(0, 1, 1);
                EmitGeneralClosure(closure, heapChecked: true, destination: 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(initial, 1);
                owner.EmitCallLine(fold, location);
                EmitTerminalCallTail(
                    fold,
                    fold.Module,
                    false,
                    0
                );

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable peer, Pattern.Variable input] }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable recipient,
                        Right: Expr.Tuple { Items: [Expr.Variable item, Expr.Literal label] }
                    } send
                }]
                || !DistinctBindings(peer, input) || peer.Name != recipient.Name || input.Name != item.Name)
            {
                return false;
            }

            EmitTupleArityGuard(0, 2, failure);
            EmitFrameAllocation(1, 0, 3);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(label.Value);
            owner.EmitTuplePart(0, 0, 0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitChoiceConsumers(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (recursiveClosure is not null)
            {
                return recursiveClosure is { SelfName: null, CaptureCount: 0 }
                    && TryEmitClosedChoiceCallback(function, failure);
            }

            if (function.Clauses.Count == 1)
            {
                return TryEmitChoiceProducer(function) || TryEmitChoiceProjection(function)
                    || TryEmitClosedChoiceCallback(function, failure);
            }

            if (function.Arity == 2 && TryEmitChoiceUpdate(function, failure))
            {
                return true;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [var first, Pattern.Literal { Value: Atom miss }], Body: var selected },
                { Guard: null, Patterns: [Pattern.Variable keep, var last], Body: Expr.Variable value }]
                && IsWildcard(first) && IsWildcard(last) && keep.Name == value.Name
                && TryFoldSourceConstant(selected, out var constant)
                && ProvesChoiceInput(
                    function,
                    1,
                    miss,
                    null
                ))
            {
                int pass = Label();
                owner.EmitAtomTest(
                    1,
                    miss.Name,
                    pass,
                    LocalAtomOrTupleType
                );
                owner.EmitLiteralReturn(constant);
                Mark(pass);
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Tuple product] }],
                    Body: var body
                },
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }], Body: var fallback }]
                || product.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(fallback, out var empty)
                || !ProvesChoiceInput(
                    function,
                    0,
                    absent,
                    tag
                ))
            {
                return false;
            }

            var bindings = product.Items.Cast<Pattern.Variable>().Where(item => !IsWildcard(item)).ToArray();
            if (!DistinctBindings(bindings) || ReadChoiceContinuation(body, product, bindings) is not { } continuation)
            {
                return false;
            }

            int alternative = Label();
            owner.Op(IsTuple, LabelTag, alternative);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, product.Items.Count, failure);
            int invalid = continuation.NeedsMatch ? Label() : 0;
            continuation.Emit(invalid);
            Mark(alternative);
            owner.EmitLiteralReturn(empty);
            if (continuation.NeedsMatch)
            {
                Mark(invalid);
                continuation.BeforeFailure?.Invoke();
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private sealed record ChoiceContinuation(Action<int> Emit, bool NeedsMatch = false, Action? BeforeFailure = null);

        private ChoiceContinuation? ReadChoiceContinuation(
            Expr body,
            Pattern.Tuple product,
            Pattern.Variable[] bindings
        )
        {
            int Field(string name) => product.Items.ToList().FindIndex(item =>
                item is Pattern.Variable variable && variable.Name == name && !IsWildcard(variable));

            if (body is Expr.Variable direct && Field(direct.Name) is >= 0 and var index)
            {
                return new(_ =>
                {
                    owner.EmitTuplePart(1, index, 0);
                    owner.instructions.WriteByte(Return);
                });
            }

            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Pattern.Tuple pair, Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable input] } call
                    },
                Expr.Tuple { Items: [Expr.Literal label, Expr.Variable output] }]
                }
                && Field(input.Name) is >= 0 and var source
                && pair.Items.All(item => item is Erlang.Pattern.Variable)
                && DistinctBindings([.. bindings, .. pair.Items.Cast<Pattern.Variable>().Where(item => !IsWildcard(item))])
                && pair.Items.ToList().FindIndex(item => item is Pattern.Variable v && v.Name == output.Name) is >= 0 and var projected)
            {
                return new(
                    invalid =>
                {
                    EmitFrameAllocation(2, 0);
                    owner.EmitTuplePart(1, source, 0);
                    EmitBranchCall(call, location);
                    EmitTupleArityGuard(0, pair.Items.Count, invalid);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTuplePart(0, projected, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(label.Value);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn();
                },
                    true
                );
            }

            if (body is Expr.Call
                {
                    DynamicRemote: false, Module: not null,
                    Arguments: [Expr.Fun { SelfName: null } closure,
                        Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] } convert]
                } apply
                && Field(argument.Name) is >= 0 and var part && HasNoLiveCaptures(closure, bindings))
            {
                return new(_ =>
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                    owner.EmitClosureHeap(0, 2, 1);
                    EmitGeneralClosure(closure, heapChecked: true, destinationTag: YRegisterTag);
                    owner.EmitTuplePart(1, part, 0);
                    var at = EmitBranchCall(convert, location);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                    owner.EmitCallLine(apply, at);
                    EmitTerminalCallTail(
                        apply,
                        apply.Module,
                        true,
                        1
                    );
                });
            }

            return ReadCountedCallback(body, product, bindings);
        }

        private const int MaximumCaseResultContexts = 256;

        [Flags]
        private enum CaseResultKind
        {
            None = 0,
            ExpectedAtom = 1,
            OtherAtom = 2,
            Tuple = 4,
            TupleWithAtomTag = 8,
            TupleWithUnknownTag = 16,
            Unknown = 32
        }

        private bool HasClosedLocalAtomTupleResult(Expr.Call selector, Atom alternative) =>
            ReadLocalCaseResultDomain(selector, alternative, tagArity: null)
                == (CaseResultKind.ExpectedAtom | CaseResultKind.Tuple);

        private bool HasLocalCaseAtomTag(Expr.Call selector, int arity)
        {
            CaseResultKind result = ReadLocalCaseResultDomain(selector, alternative: null, tagArity: arity);
            const CaseResultKind unknown = CaseResultKind.TupleWithUnknownTag | CaseResultKind.Unknown;

            return (result & CaseResultKind.TupleWithAtomTag) != 0 && (result & unknown) == 0;
        }

        private CaseResultKind ReadLocalCaseResultDomain(
            Expr.Call selector,
            Atom? alternative,
            int? tagArity,
            bool includeReceive = false
        )
        {
            var pending = new Stack<(Expr Body, IReadOnlyDictionary<string, CaseResultKind> Arguments)>();
            var visited = new HashSet<(string Function, string Arguments)>();
            var empty = new Dictionary<string, CaseResultKind>(StringComparer.Ordinal);
            if (!FollowLocalCall(selector, empty))
            {
                return CaseResultKind.Unknown;
            }

            CaseResultKind returned = CaseResultKind.None;
            while (pending.TryPop(out var path))
            {
                switch (path.Body)
                {
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push((sequence.Items[^1], path.Arguments));
                        break;
                    case Expr.Block block:
                        pending.Push((block.Body, path.Arguments));
                        break;
                    case Expr.Match match:
                        pending.Push((match.Value, path.Arguments));
                        break;
                    case Expr.Case decision:
                        PushBranches(decision.Clauses, path.Arguments);
                        break;
                    case Expr.If decision:
                        PushBranches(decision.Clauses, path.Arguments);
                        break;
                    case Expr.Receive mailbox when includeReceive:
                        PushBranches(mailbox.Clauses, path.Arguments);
                        if (mailbox.After is { } after)
                        {
                            pending.Push((after, path.Arguments));
                        }
                        break;
                    case Expr.Call call:
                        if (!owner.IsKnownNonreturningLocalResult(call) && !FollowLocalCall(call, path.Arguments))
                        {
                            return CaseResultKind.Unknown;
                        }

                        break;
                    default:
                        returned |= KindOf(path.Body, path.Arguments);
                        if ((returned & CaseResultKind.Unknown) != 0)
                        {
                            return CaseResultKind.Unknown;
                        }

                        break;
                }
            }

            return returned;

            bool FollowLocalCall(Expr.Call call, IReadOnlyDictionary<string, CaseResultKind> bindings)
            {
                var signature = (call.Function, call.Arguments.Count);
                if (call.Module is not null || call.DynamicRemote || owner.IsDeclaredNative(signature)
                    || !localFunctions.TryGetValue(signature, out var definition))
                {
                    return false;
                }

                // Arguments are abstracted without following calls inside
                // them. Only actual tail delegation enters the worklist.
                var arguments = call.Arguments.Select(value => KindOf(value, bindings)).ToArray();
                string key = string.Concat(arguments.Select(kind => (char)('0' + (int)kind)));
                if (!visited.Add((call.Function, key)))
                {
                    return true;
                }

                if (visited.Count > MaximumCaseResultContexts)
                {
                    return false;
                }

                foreach (Clause clause in definition.Clauses)
                {
                    var bound = new Dictionary<string, CaseResultKind>(StringComparer.Ordinal);
                    for (int index = 0; index < clause.Patterns.Count; index++)
                    {
                        if (clause.Patterns[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable
                            && !bound.TryAdd(variable.Name, arguments[index]))
                        {
                            bound[variable.Name] |= arguments[index];
                        }
                    }

                    pending.Push((clause.Body, bound));
                }

                return true;
            }

            void PushBranches(IReadOnlyList<Clause> clauses, IReadOnlyDictionary<string, CaseResultKind> bindings)
            {
                foreach (Clause clause in clauses)
                {
                    pending.Push((clause.Body, bindings));
                }
            }

            CaseResultKind KindOf(Expr expression, IReadOnlyDictionary<string, CaseResultKind> bindings) => expression switch
            {
                Expr.Literal { Value: Atom atom } => atom.Equals(alternative) ? CaseResultKind.ExpectedAtom : CaseResultKind.OtherAtom,
                Expr.Tuple { Items: [var tag, ..] } tuple when tuple.Items.Count == tagArity =>
                    IsAtomTag(tag, bindings) ? CaseResultKind.TupleWithAtomTag : CaseResultKind.TupleWithUnknownTag,
                Expr.Literal { Value: TupleTerm { Items: [var tag, ..] } tuple } when tuple.Items.Count == tagArity =>
                    tag is Atom ? CaseResultKind.TupleWithAtomTag : CaseResultKind.TupleWithUnknownTag,
                Expr.RecordConstruction record when record.Definition.Fields.Count + 1 == tagArity => CaseResultKind.TupleWithAtomTag,
                Expr.Tuple or Expr.RecordConstruction or Expr.Literal { Value: TupleTerm } => CaseResultKind.Tuple,
                Expr.Variable variable => bindings.GetValueOrDefault(variable.Name, CaseResultKind.Unknown),
                _ => CaseResultKind.Unknown
            };

            static bool IsAtomTag(Expr expression, IReadOnlyDictionary<string, CaseResultKind> bindings)
            {
                const CaseResultKind atoms = CaseResultKind.ExpectedAtom | CaseResultKind.OtherAtom;
                if (expression is Expr.Literal { Value: Atom })
                {
                    return true;
                }

                return expression is Expr.Variable variable
                    && bindings.TryGetValue(variable.Name, out CaseResultKind possible)
                    && possible != CaseResultKind.None && (possible & ~atoms) == 0;
            }
        }
    }
}
