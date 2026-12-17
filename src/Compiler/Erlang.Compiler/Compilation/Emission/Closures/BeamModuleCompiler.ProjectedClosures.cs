using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedClosures(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Guard: null, Patterns: var parameters, Body: Expr.Sequence body }]
                || !IndependentVariables(parameters))
            {
                return false;
            }

            if (parameters is [Erlang.Pattern.Variable, Erlang.Pattern.Variable item, Erlang.Pattern.Variable context, Erlang.Pattern.Variable data]
                && body.Items is [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [.., Erlang.Pattern.Variable option] fields },
                    Value: Expr.Call { Arguments: [Expr.Literal key, Expr.Variable source, var initial] } query
                } match,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable results, Value: Expr.Call
                    {
                        Arguments: [
                        Expr.Fun { SelfName: null } mapper, Expr.Variable values]
                    } map
                },
                    Expr.Match { Pattern: Erlang.Pattern.Variable runtime, Value: Expr.Call { Arguments.Count: 0 } get },
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } update },
                    Expr.Call { Arguments: [Expr.Literal label, Expr.Variable argument, var options] } use,
                    Expr.Tuple { Items: var returned }]
                && !IsWildcard(item) && !IsWildcard(context) && !IsWildcard(data)
                && DistinctBindings(
                    option,
                    results,
                    runtime,
                    binding
                ) && IndependentVariables(
                    parameters,
                    option,
                    results,
                    runtime,
                    binding
                )
                && fields.SkipLast(1).All(IsWildcard) && source.Name == data.Name && values.Name == data.Name
                && argument.Name == binding.Name && MatchesVariables(returned, context, data)
                && AttributeLiteral.TryNormalizeConstant(initial, out var seed) && AttributeLiteral.TryNormalizeConstant(options, out var flags)
                && new[] { query, map, use }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                && get.Function == AutoImportNames.GroupLeader && owner.ResolvesErlangBif(get)
                && Captures(
                    mapper,
                    [option],
                    item,
                    context
                ) && Captures(
                    update,
                    [option, results, runtime],
                    item,
                    option,
                    runtime,
                    results
                ))
            {
                int failed = Label();
                EmitFrameAllocation(4, 5);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(1, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(seed, 2);
                owner.EmitConstant(key.Value, 0);
                var at = EmitBranchCall(query, location);
                SaveOutgoingX(0, 1);
                owner.EmitTupleCheck(0, fields.Count, failed);
                owner.EmitClosureAllocation(2, 0, 1);
                Emit(
                    mapper,
                    0,
                    [(item.Name, 4), (context.Name, 3)],
                    []
                );
                ReloadOutgoingY(2, 1);
                at = EmitBranchCall(map, at);
                SaveOutgoingX(0, 0);
                Call(get.Module, get.Function, 0);
                owner.EmitClosureAllocation(4, 1, 1);
                owner.EmitTuplePart(
                    1,
                    fields.Count - 1,
                    1,
                    YRegisterTag
                );
                Emit(
                    update,
                    1,
                    [(item.Name, 4), (results.Name, 0)],
                    [(option.Name, 1), (runtime.Name, 0)]
                );
                owner.EmitConstant(flags, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    YRegisterTag,
                    4
                );
                EmitRangeTrim(3, 2);
                owner.EmitConstant(label.Value, 0);
                EmitBranchCall(use, at);
                Finish(0, 1);
                EmitRowFailure(
                    failed,
                    match,
                    XRegisterTag,
                    0
                );

                return true;
            }

            if (parameters is not [Erlang.Pattern.Variable, Erlang.Pattern.Variable captured, Erlang.Pattern.Variable,
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                || body.Items is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable assigned, Value: Expr.Fun { SelfName: null } closure },
                    Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal operation, Expr.Variable supplied] } invoke, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom run }], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: var wildcard, Value: Expr.Call each }, Expr.Call { Arguments: [Expr.Literal keyValue] } finish]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: var markers }],
                        Body: Expr.Call { Function: AutoImportNames.Exit, Arguments: [var reason] } stop
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: Expr.Literal }]
                },
                    Expr.Tuple { Items: var pair }]
                || !DistinctBindings(
                    assigned,
                    first,
                    second,
                    captured
                ) || !IndependentVariables(parameters, assigned, ignored)
                || !IsWildcard(wildcard) || !MatchesVariables(each.Arguments, second) || !MatchesVariables(pair, first, second)
                || !markers.All(marker => marker is Erlang.Pattern.Literal) || !owner.ResolvesErlangBif(stop)
                || !AttributeLiteral.TryNormalizeConstant(reason, out var rejection) || supplied.Name != assigned.Name
                || !Captures(closure, [], captured) || new[] { invoke, each, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int check = Label();
            int done = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(1, 5, 1);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            Emit(
                closure,
                1,
                [],
                [(captured.Name, 1)]
            );
            owner.EmitConstant(operation.Value, 0);
            var previous = EmitBranchCall(invoke, location);
            owner.Op(ExactEqualTest, LabelTag, check);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.Tuple(markers.Cast<Erlang.Pattern.Literal>().Select(marker => marker.Value).ToArray()));
            owner.EmitConstant(rejection, 0);
            EmitBranchTail(stop, 2, previous);
            Mark(check);
            owner.EmitAtomTest(0, run.Name, done);
            ReloadOutgoingY(0, 0);
            previous = EmitBranchCall(each, previous);
            owner.EmitConstant(keyValue.Value, 0);
            EmitBranchCall(finish, previous);
            Mark(done);
            Finish(1, 0);

            return true;

            bool Captures(Expr.Fun lambda, Erlang.Pattern.Variable[] locals, params Erlang.Pattern.Variable[] expected)
            {
                var names = parameters.Cast<Erlang.Pattern.Variable>().Concat(locals).Where(name => !IsWildcard(name))
                    .ToDictionary(name => name.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                try
                {
                    return ClosureCaptures.Capture(lambda, names).Keys.ToHashSet(StringComparer.Ordinal)
                        .SetEquals(expected.Select(name => name.Name));
                }
                catch (NotSupportedException)
                {
                    return false;
                }
            }

            void Emit(
                Expr.Fun lambda,
                int destination,
                (string Name, int Slot)[] saved,
                (string Name, int Register)[] live
            )
            {
                var old = variables;
                var order = entryCaptureOrder;
                variables = saved.ToDictionary(field => field.Name, field => field.Slot, StringComparer.Ordinal);
                var registers = live.ToDictionary(field => field.Name, field => field.Register, StringComparer.Ordinal);
                var arguments = parameters.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToList();
                var captures = variables.Keys.Concat(registers.Keys).OrderBy(name =>
                    arguments.IndexOf(name) is var position && position >= 0 ? position : int.MaxValue)
                    .ThenBy(name => name, StringComparer.Ordinal).ToArray();
                entryCaptureOrder = captures.Select((name, slot) => (name, slot))
                    .ToDictionary(field => field.name, field => field.slot, StringComparer.Ordinal);
                EmitGeneralClosure(
                    lambda,
                    heapChecked: true,
                    destination: destination,
                    captureRegisters: registers
                );
                entryCaptureOrder = order;
                variables = old;
            }

            void Finish(int left, int right)
            {
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, left);
                owner.Operand(YRegisterTag, right);
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitCaptureSelection(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: null })
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Variable captured],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }], Body: Expr.Literal empty },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable result }]
                    }
                }]
                && DistinctBindings(argument, captured, value) && result.Name == value.Name
                && MatchesVariables(query.Arguments, captured, argument) && TryResolveOrdinaryCallTarget(query, out _))
            {
                int next = Label();
                EmitFrameAllocation(2, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitBranchCall(query, location);
                owner.EmitNilTest(XRegisterTag, 0, next);
                owner.EmitConstant(empty.Value, 0);
                owner.EmitFrameReturn();
                Mark(next);
                owner.EmitFrameReturn();

                return true;
            }

            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable seed, ..] args, Guard: Expr.GuardAlternatives
                    {
                        Items: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable a,
                            Right: Expr.Literal { Value: Atom sentinel }
                        },
                        Expr.Binary { Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual, Left: Expr.Variable b, Right: var nil }]
                    },
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Literal key,
                            Expr.Tuple { Items: var init }]
                        } create, Expr.List { Tail: null, Items: [Expr.Variable item] }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable users, Erlang.Pattern.Variable head, Erlang.Pattern.Variable extra,
                        Erlang.Pattern.Variable identity, Erlang.Pattern.Variable state] other,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.Literal label, Expr.Tuple { Items: var pair }] } notify,
                            Expr.Receive
                        {
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable bound]
                                }],
                                Body: Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest }
                            }],
                            Timeout: Expr.Literal { Value: Integer delay }, After: { } expired
                        }]
                    }
                }]
                || !DistinctBindings(
                    users,
                    head,
                    extra,
                    identity,
                    state
                ) || !IndependentVariables(args) || IsWildcard(seed)
                || !args.Skip(1).SequenceEqual(other.Skip(1)) || a.Name != seed.Name || b.Name != seed.Name
                || !AttributeLiteral.TryNormalizeConstant(nil, out var literal) || literal is not Nil
                || !MatchesVariables(
                    init,
                    identity,
                    state,
                    extra
                ) || item.Name != head.Name || !MatchesVariables(pair, identity, state)
                || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(notify, out _)
                || first.Name != head.Name || users.Name != rest.Name || identity.Name != bound.Name
                || delay.Value < 0 || delay.Value > uint.MaxValue || !AttributeLiteral.TryNormalizeConstant(expired, out var timeout))
            {
                return false;
            }

            int start = Label();
            int append = Label();
            int scan = Label();
            int skip = Label();
            int wait = Label();
            owner.Op(ExactNotEqualTest, LabelTag, start);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            owner.EmitNilTest(XRegisterTag, 0, append);
            Mark(start);
            EmitFrameAllocation(5, 1, 4);
            SaveOutgoingX(1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(key.Value, 0);
            EmitBranchCall(create, location);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(1);
            Mark(append);
            EmitFrameAllocation(5, 3, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.EmitConstant(label.Value, 0);
            EmitBranchCall(notify, location);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitCatchTagTest(0, tag.Name, skip);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.instructions.WriteByte(PutList);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(delay);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(timeout, 0);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
