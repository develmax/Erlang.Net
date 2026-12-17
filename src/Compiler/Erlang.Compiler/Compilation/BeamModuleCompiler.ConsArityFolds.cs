using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConsFoldRow(
            Atom Tag,
            int Width,
            Erlang.Pattern.Variable Field,
            Erlang.Pattern.Variable? Extra,
            Erlang.Pattern.Variable? Tail,
            Erlang.Pattern.Variable? Argument,
            Expr Body
        );

        // A tuple arity test is disjoint. Repeated bindings, nonvariable
        // fields and guards require the ordinary clause retry path.
        private static ConsFoldRow? ReadConsFoldRow(Clause clause, int input)
        {
            if (clause.Guard is not null || clause.Patterns.Count is < 1 or > 2
                || clause.Patterns[input] is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field, ..] } tuple]
                } list || tuple.Items.Count > 3 || list.Tail is not (null or Erlang.Pattern.Variable)
                || tuple.Items.Count == 3 && tuple.Items[2] is not (Erlang.Pattern.Variable or Erlang.Pattern.Any)
                || clause.Patterns.Count == 2 && clause.Patterns[1 - input] is not Erlang.Pattern.Variable)
            {
                return null;
            }

            var extra = tuple.Items.ElementAtOrDefault(2) as Erlang.Pattern.Variable;
            var arg = clause.Patterns.Count == 2 ? (Erlang.Pattern.Variable)clause.Patterns[1 - input] : null;
            var tail = list.Tail as Erlang.Pattern.Variable;
            if (IsWildcard(field) || arg is not null && IsWildcard(arg) || tail is not null && IsWildcard(tail)
                || !DistinctBindings(new[] { field, extra, arg, tail }.OfType<Erlang.Pattern.Variable>().Where(v => !IsWildcard(v)).ToArray()))
            {
                return null;
            }

            return new(
                tag,
                tuple.Items.Count,
                field,
                extra,
                tail,
                arg,
                clause.Body
            );
        }

        private void EmitConsAritySwitch(
            int argument,
            int arity,
            int firstWidth,
            int firstLabel,
            int secondWidth,
            int secondLabel,
            int failure
        )
        {
            owner.EmitNonemptyList(argument, failure);
            owner.EmitListParts(
                argument,
                XRegisterTag,
                arity,
                XRegisterTag,
                arity + 1
            );
            EmitProjectionTest(IsTuple, arity, failure);
            EmitTwoArities(
                firstWidth,
                firstLabel,
                secondWidth,
                secondLabel,
                failure,
                arity
            );
        }

        private void EmitFoldTag(
            ConsFoldRow row,
            int arity,
            int failure,
            bool capture = false
        )
        {
            owner.EmitTuplePart(arity, 0, arity + 2);
            if (capture)
            {
                owner.EmitTuplePart(arity, 2, arity + 3);
            }

            owner.EmitAtomTest(arity + 2, row.Tag.Name, failure);
        }

        private bool IsFoldSize(Expr expression, ConsFoldRow row) =>
            expression is Expr.Call { Function: AutoImportNames.MapSize, DynamicRemote: false } call
                && owner.ResolvesErlangBif(call) && MatchesVariables(call.Arguments, row.Field);

        private bool TryEmitConsArityFold(FunctionDefinition function, int failure)
        {
            if (function.Arity is not (1 or 2) || function.Clauses.Count is not (2 or 3)
                || !CanEmitClosedTryTuple(function) || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int shortLabel;
            int input = function.Clauses[0].Patterns[0] is Erlang.Pattern.List ? 0 : 1;
            if (input >= function.Arity || ReadConsFoldRow(function.Clauses[^2], input) is not { Tail: not null, Width: 2 } small
                || ReadConsFoldRow(function.Clauses[^1], input) is not { Tail: not null, Width: 3 } large)
            {
                return false;
            }

            if (function.Clauses.Count == 2)
            {
                if (input == 1 && ReadKeyedFold(small, large, function.Name) is { } lookup)
                {
                    Dispatch();
                    EmitFoldFind(
                        large,
                        lookup.Large,
                        lookup.Apply,
                        failure,
                        entry
                    );
                    Mark(shortLabel);
                    EmitFoldFind(
                        small,
                        lookup.Small,
                        null,
                        failure,
                        entry
                    );

                    return true;
                }

                return TryEmitConsPredicate(
                    function,
                    small,
                    large,
                    input,
                    failure,
                    entry
                );
            }

            if (input != 0 || ReadConsFoldRow(function.Clauses[0], input) is not { Tail: null } last
                || last.Width != small.Width || !last.Tag.Equals(small.Tag)
                || ReadStep(large) is not { } first || ReadStep(small) is not { } rest || ReadLeaf(last.Body, last) is not { } leaf)
            {
                return false;
            }

            Dispatch();
            EmitFoldTag(large, function.Arity, failure);
            EmitStep(first, true);
            Mark(shortLabel);
            EmitFoldTag(small, function.Arity, failure);
            owner.EmitTuplePart(function.Arity, 1, 0);
            int nonempty = Label();
            owner.EmitNilTest(XRegisterTag, function.Arity + 1, nonempty);
            if (function.Arity == 1)
            {
                owner.EmitCallLine(leaf, location);
                EmitMapCardinality(
                    XRegisterTag,
                    0,
                    0,
                    1,
                    0,
                    false
                );
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                EmitBranchCall(leaf, location);
                ReloadOutgoingY(0, 1);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                owner.Operand(BeamWire.UnsignedTag, 1);
            }

            Mark(nonempty);
            EmitStep(rest, false);

            return true;

            void Dispatch()
            {
                int longLabel = Label();
                shortLabel = Label();
                EmitConsAritySwitch(
                    input,
                    function.Arity,
                    small.Width,
                    shortLabel,
                    large.Width,
                    longLabel,
                    failure
                );
                Mark(longLabel);
            }

            Expr.Call? ReadStep(ConsFoldRow row)
            {
                if (function.Arity == 1 && row.Body is Expr.Binary
                    {
                        Operator: ErlangOperators.Plus, Left: var operand,
                        Right: Expr.Call { Module: null, DynamicRemote: false } add
                    } && add.Function == function.Name && MatchesVariables(add.Arguments, row.Tail!))
                {
                    return ReadLeaf(operand, row);
                }

                return function.Arity == 2 && row.Body is Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable tail, var updated]
                } recur && recur.Function == function.Name && tail.Name == row.Tail!.Name
                    ? ReadLeaf(updated, row) : null;
            }

            Expr.Call? ReadLeaf(Expr body, ConsFoldRow row)
            {
                if (function.Arity == 1)
                {
                    return IsFoldSize(body, row) ? (Expr.Call)body : null;
                }

                return body is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call project, Right: Expr.Variable acc }
                    && acc.Name == row.Argument!.Name && MatchesVariables(project.Arguments, row.Field)
                    && BindColumnCall(ref project) ? project : null;
            }

            void EmitStep(Expr.Call call, bool delayedProjection)
            {
                if (function.Arity == 1)
                {
                    if (delayedProjection)
                    {
                        owner.EmitTuplePart(1, 1, 0);
                    }

                    owner.EmitCallLine(call, location);
                    EmitMapCardinality(
                        XRegisterTag,
                        0,
                        0,
                        3,
                        0,
                        false
                    );
                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 2);
                    Call(null, function.Name, 1);
                    owner.Op(GcBifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2));
                    owner.EmitTypedRegister(
                        0,
                        IntegerTypeBits,
                        0,
                        OtpSizeUpperBound,
                        YRegisterTag
                    );
                    owner.EmitTypedRegister(0, IntegerTypeBits, lower: 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.EmitFrameReturn(1);

                    return;
                }

                EmitFrameAllocation(4, 2);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(1, 1);
                if (delayedProjection)
                {
                    owner.EmitTuplePart(2, 1, 0);
                }

                EmitBranchCall(call, location);
                ReloadOutgoingY(1, 1);
                owner.EmitSlotKills([1]);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitTailLocal(entry, 2, 2);
            }
        }

        private static bool EndsOnNil(Expr? test, ConsFoldRow row) =>
            test is Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable tail, Right: var empty }
                && tail.Name == row.Tail!.Name && IsNilExpression(empty);

        private bool TryEmitConsPredicate(
            FunctionDefinition function,
            ConsFoldRow small,
            ConsFoldRow large,
            int input,
            int failure,
            int entry
        )
        {
            var shortTest = ReadTest(small, true);
            var longTest = ReadTest(large, false);
            if (shortTest is null || longTest is null)
            {
                return false;
            }

            int wide = Label();
            int narrow = Label();
            int join = Label();
            int end = Label();
            int again = Label();
            EmitConsAritySwitch(
                input,
                function.Arity,
                small.Width,
                narrow,
                large.Width,
                wide,
                failure
            );
            Mark(wide);
            Test(large, longTest, again);
            owner.Op(Jump, LabelTag, join);
            Mark(narrow);
            Test(small, shortTest, input == 0 ? again : end);
            Mark(join);
            if (input == 0)
            {
                owner.EmitNilTest(XRegisterTag, function.Arity + 1, end);
            }

            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
            Mark(end);
            if (input == 1)
            {
                owner.EmitNilTest(XRegisterTag, function.Arity + 1, again);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));
                Mark(again);
            }

            owner.MoveRegister(
                XRegisterTag,
                function.Arity + 1,
                XRegisterTag,
                input
            );
            EmitTailLocal(entry, function.Arity, null);
            if (input == 0)
            {
                Mark(again);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));
            }

            return true;

            void Test(ConsFoldRow row, Expr.Call call, int miss)
            {
                EmitFoldTag(row, function.Arity, failure);
                owner.EmitTuplePart(function.Arity, 1, input);
                owner.EmitCallLine(call, location);
                if (input == 0)
                {
                    EmitMapCardinality(
                        XRegisterTag,
                        0,
                        0,
                        3,
                        0,
                        false
                    );
                    TestMapCardinality(0, new Integer(0), miss);
                }
                else
                {
                    owner.Op(BifTwo, LabelTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.IsMapKey, 2));
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitAtomTest(1, ErlangBooleanAtoms.True, miss);
                }
            }

            Expr.Call? ReadTest(ConsFoldRow row, bool stop)
            {
                if (input == 0)
                {
                    return function.Arity == 1 && row.Body is Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable size, Value: Expr.Call read },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable value,
                                    Right: Expr.Literal { Value: Integer zero }
                                }, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                            },
                            { Guard: var nil, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Call { Module: null, DynamicRemote: false } recur
                            }]
                        }
                    ]
                    } && IsFoldSize(read, row) && zero.Value.IsZero && size.Name == value.Name
                        && DistinctBindings(size, row.Field, row.Tail!) && size.Name != row.Extra?.Name
                        && EndsOnNil(nil, row) && recur.Function == function.Name && MatchesVariables(recur.Arguments, row.Tail!)
                        ? read : null;
                }

                Expr predicate;
                Expr next;
                if (stop && row.Body is Expr.Case
                    {
                        Value: var select, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } },
                        { Guard: var last, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var retry }
                ]
                    } && EndsOnNil(last, row))
                {
                    predicate = select;
                    next = retry;
                }
                else if (!stop && row.Body is Expr.Binary { Operator: ErlangOperators.OrElse } orElse)
                {
                    predicate = orElse.Left;
                    next = orElse.Right;
                }
                else
                {
                    return null;
                }

                return predicate is Expr.Call { DynamicRemote: false } membership
                    && (membership is { Module: MapModuleNames.Module, Function: MapModuleNames.IsKey }
                        || membership.Function == AutoImportNames.IsMapKey && owner.ResolvesErlangBif(membership))
                    && MatchesVariables(membership.Arguments, row.Argument!, row.Field)
                    && next is Expr.Call { Module: null, DynamicRemote: false } follow && follow.Function == function.Name
                    && MatchesVariables(follow.Arguments, row.Argument!, row.Tail!) ? membership : null;
            }
        }

        // maps:find returns exactly error or {ok,Value}. The two shapes
        // remain closed under tail recursion and wrapping a callback result.
        private static (Expr.Call Small, Expr.Call Large, Expr.Apply Apply)? ReadKeyedFold(ConsFoldRow small, ConsFoldRow large, string name)
        {
            if (small.Body is not Expr.Case
                {
                    Value: Expr.Call select, Clauses: [
                    { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable same },
                    {
                        Guard: var check, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                        Body: Expr.Literal { Value: Atom { Name: MapResultAtoms.Error } }
                    },
                var retry]
                } || !TryReadPatternAlias(alias, out var result, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Ok } }, var ignored] }
                || !IsWildcard(ignored) || !DistinctBindings(
                    result,
                    small.Argument!,
                    small.Field,
                    small.Tail!
                )
                || same.Name != result.Name || !EndsOnNil(check, small) || !Probe(small, select, retry)
                || large.Extra is not { } saved || IsWildcard(saved)
                || large.Body is not Expr.Case
                {
                    Value: Expr.Call look, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Ok } }, Erlang.Pattern.Variable callback] }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom { Name: MapResultAtoms.Ok } }, Expr.Apply { Function: Expr.Variable invoke } apply] }
                    },
                    var again]
                } || !DistinctBindings(
                    saved,
                    callback,
                    large.Argument!,
                    large.Field,
                    large.Tail!
                )
                || callback.Name != invoke.Name || !MatchesVariables(apply.Arguments, saved) || !Probe(large, look, again))
            {
                return null;
            }

            return (select, look, apply);

            bool Probe(ConsFoldRow row, Expr.Call call, Clause miss) =>
                call is { Module: MapModuleNames.Module, Function: MapModuleNames.Find, DynamicRemote: false }
                    && MatchesVariables(call.Arguments, row.Argument!, row.Field)
                    && miss is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                        Body: Expr.Call { Module: null, DynamicRemote: false } next
                    }
                    && next.Function == name && MatchesVariables(next.Arguments, row.Argument!, row.Tail!);
        }

        private void EmitFoldFind(
            ConsFoldRow row,
            Expr.Call call,
            Expr.Apply? apply,
            int failure,
            int entry
        )
        {
            int retry = Label();
            int frame = apply is null ? 2 : 3;
            EmitFoldTag(
                row,
                2,
                failure,
                apply is not null
            );
            EmitFrameAllocation(apply is null ? 4 : 6, frame);
            if (apply is not null)
            {
                SaveOutgoingX(5, 0);
            }

            SaveOutgoingX(3, frame - 2);
            SaveOutgoingX(0, frame - 1);
            owner.EmitTuplePart(2, 1, 1);
            var at = EmitBranchCall(call, location);
            owner.Op(IsTuple, LabelTag, retry);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            if (apply is not null)
            {
                owner.EmitTuplePart(0, 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(frame, 0);
                owner.EmitArithmeticLine(apply.SourceLine, ref at);
                owner.Op(CallFun, BeamWire.UnsignedTag, 1);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappedResponse(Term.A(MapResultAtoms.Ok), 0);
                Mark(retry);
            }
            else
            {
                owner.EmitFrameReturn(frame);
                Mark(retry);
                int more = Label();
                owner.EmitNilTest(YRegisterTag, 0, more);
                owner.EmitConstant(Term.A(MapResultAtoms.Error), 0);
                owner.EmitFrameReturn(frame);
                Mark(more);
            }

            ReloadOutgoingY(frame - 2, 1);
            ReloadOutgoingY(frame - 1, 0);
            EmitTailLocal(entry, 2, frame);
        }

        private bool TryEmitTupleApplyAlternatives(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable name, Erlang.Pattern.Variable extra]
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable m, Expr.Variable f, Expr.List
                        {
                            Items: [Expr.Variable first, Expr.Literal one, Expr.Literal two,
                            Expr.List { Items: [Expr.Variable item], Tail: null }], Tail: Expr.Variable rest
                        }]
                    } apply
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable payload, Erlang.Pattern.Variable options],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable target, Expr.Literal left, Expr.Literal right,
                        Expr.List { Items: [Expr.Variable single], Tail: null }, Expr.Variable last]
                    } fallback
                }]
                || !DistinctBindings(
                    key,
                    value,
                    module,
                    name,
                    extra
                ) || !DistinctBindings(input, payload, options)
                || m.Name != module.Name || f.Name != name.Name || first.Name != key.Name
                || item.Name != value.Name || rest.Name != extra.Name || !IsApplyBif(apply)
                || target.Name != input.Name || single.Name != payload.Name || last.Name != options.Name
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            int tuple = Label();
            int other = Label();
            owner.Op(ExactEqualTest, LabelTag, tuple);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop);
            owner.EmitConstant(result.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(tuple);
            EmitTupleShapeTest(
                XRegisterTag,
                2,
                3,
                other
            );

            // Split the tuple projection around the cons chain. Only the
            // tail must be available before constructing the argument list.
            EmitOwnedRecordHeap(5 * ConsHeapWords, 3);
            owner.EmitTuplePart(2, 2, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
            EmitBranchCons(() => owner.LiteralOperand(two.Value), 1, 1);
            EmitBranchCons(() => owner.LiteralOperand(one.Value), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.EmitTuplePart(2, 0, 1);
            owner.EmitTuplePart(2, 1, 2);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(apply, location);
            Mark(other);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 3);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                4
            );
            owner.EmitConstant(right.Value, 2);
            owner.EmitConstant(left.Value, 1);
            EmitPreparedTail(fallback, CallLocation(apply, location));

            return true;
        }

        private bool TryEmitSharedListLookup(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: var elements, Tail: null }, MapPattern
                    {
                        Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Variable collection }]
                    }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } member,
                        Right: Expr.Call present
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: var fallback, Tail: null },
                        Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Call absent
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }], Body: Expr.Literal other
                }]
                || elements.Count < 2 || elements.Count != fallback.Count
                || elements[0] is not Erlang.Pattern.Variable key || elements[^1] is not Erlang.Pattern.Variable saved
                || fallback[^1] is not Erlang.Pattern.Variable value || IsWildcard(value)
                || !elements.Skip(1).SkipLast(1).All(IsWildcard) || !fallback.SkipLast(1).All(IsWildcard)
                || !DistinctBindings(key, saved, collection) || !MatchesVariables(member.Arguments, key, collection)
                || !MatchesVariables(present.Arguments, saved) || !MatchesVariables(absent.Arguments, value)
                || !HasOrdinaryClosedTryTarget(present) || !HasOrdinaryClosedTryTarget(absent))
            {
                return false;
            }

            int miss = Label();
            int skip = Label();
            int reject = Label();
            // Match the common list spine once. Only the two used heads
            // survive, and only the last one is live across the predicate.
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            for (int i = 1; i < elements.Count - 1; i++)
            {
                owner.EmitNonemptyList(0, reject);
                owner.Op(GetTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(IsNil, LabelTag, reject);
            if (owner.ReadResultAlternatives()?.ProvesProperConsAlternative((function.Name, function.Arity), 0) == true)
            {
                owner.EmitTypedRegister(0, ProperListTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Op(IsMap, LabelTag, skip);
            owner.Operand(XRegisterTag, 1);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                skip,
                (field, XRegisterTag, 1)
            );
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(member, location);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            ReloadOutgoingY(0, 0);
            EmitBranchTail(present, 1, at);
            Mark(miss);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(1);
            Mark(skip);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(absent, at);
            Mark(reject);
            owner.EmitConstant(other.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCapturedListReduction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }, var nil], Body: Expr.Literal empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard },
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: null }],
                    Body: Expr.Variable single
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable values],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable captured,
                            Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Literal parameter] } producer
                        },
                            Expr.Call
                        {
                            Function: AutoImportNames.Tl or AutoImportNames.Hd, DynamicRemote: false,
                            Arguments: [Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, Expr.Literal seed, Expr.Variable source] } fold]
                        } project
                        ]
                    }
                }]
                || !IsEmptyListPattern(nil) || single.Name != element.Name || element.Name == VariableScopeNames.Wildcard
                || !DistinctBindings(key, values, captured) || input.Name != key.Name || source.Name != values.Name
                || !IsReductionProducer(producer) || !TryResolveOrdinaryCallTarget(fold, out _)
                || !owner.ResolvesErlangBif(project))
            {
                return false;
            }

            var scope = new[] { key, values, captured }.ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            if (!ClosureCaptures.Capture(callback, scope).Keys.ToHashSet().SetEquals([key.Name, captured.Name]))
            {
                return false;
            }

            // Match cons before nil. Only the shared residual edge needs a frame.
            int checkNil = Label();
            int reduce = Label();
            owner.EmitNonemptyList(1, checkNil);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitNilTest(XRegisterTag, 3, reduce);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(checkNil);
            owner.EmitNilTest(XRegisterTag, 1, reduce);
            owner.EmitConstant(empty.Value, 0);
            owner.instructions.WriteByte(Return);

            // The producer result dies in make_fun. Its X0 can also hold the fun.
            Mark(reduce);
            EmitBranchFrame(2, 0);
            owner.EmitConstant(parameter.Value, 1);
            var at = EmitBranchCall(producer, location);
            owner.EmitClosureAllocation(2, 1, 1);
            var previous = entryCaptureOrder;
            entryCaptureOrder = new Dictionary<string, int> { [key.Name] = 0, [captured.Name] = 1 };
            variables.Add(key.Name, 1);
            EmitGeneralClosure(callback, heapChecked: true, x0Capture: captured.Name);
            variables.Remove(key.Name);
            entryCaptureOrder = previous;
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(seed.Value, 1);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(fold, at);
            owner.EmitCallLine(project, at);
            EmitUnaryGuardInstruction(project.Function, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool IsReductionProducer(Expr.Call call) =>
            TryResolveOrdinaryCallTarget(call, out _)
            || call is { Function: ErlangHashNames.Improved, DynamicRemote: false } && owner.ResolvesErlangBif(call);

        private bool TryEmitOptionalListLookup(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable input, Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Case
                        {
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                                    Left: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } } absent, Right: Expr.Variable tested
                                },
                                Right: Expr.Call { Arguments: [Expr.Variable argument] } lookup
                            },
                            Clauses: [
                            {
                                Guard: null, Patterns: [AliasPattern
                                {
                                    Left: Erlang.Pattern.List
                                    {
                                        Items: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                        Tail: Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                    },
                                    Right: Erlang.Pattern.Variable result
                                }], Body: Expr.Call continuation
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                Body: Expr.Call { Function: AutoImportNames.Node or AutoImportNames.Self, Arguments: [], DynamicRemote: false } fallback
                            }
                        ]
                        }
                    }]
                || !DistinctBindings(key, input, result) || key.Name != tested.Name || input.Name != argument.Name
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !MatchesVariables(continuation.Arguments, key, result)
                || !HasOrdinaryClosedTryTarget(continuation) || !owner.ResolvesErlangBif(fallback))
            {
                return false;
            }

            // At the short circuit X0 is already false. The lookup result
            // can use the same register on the other incoming edge.
            int join = Label();
            int miss = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.Op(ExactNotEqualTest, LabelTag, join);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(absent.Value);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(lookup, location);
            Mark(join);
            owner.EmitNonemptyList(0, miss);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(continuation, 1, at);
            Mark(miss);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, fallback.Function, 0));
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitComputedConsArgument(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 2 }
                || !CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable acc,
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable context],
                        Body: Expr.Call
                        {
                            Arguments: [
                        Expr.Variable first,
                        Expr.List
                            {
                                Items: [Expr.Call
                                {
                                    Arguments: [
                            Expr.Tuple { Items: [Expr.Variable prefix, Expr.Variable value] }, Expr.Literal parameter
                        ]
                                } producer], Tail: Expr.Variable tail
                            },
                        Expr.Variable last
                    ]
                        } combine
                    }]
                || !DistinctBindings(
                    item,
                    acc,
                    key,
                    context
                ) || first.Name != context.Name
                || prefix.Name != key.Name || value.Name != item.Name || tail.Name != item.Name || last.Name != acc.Name
                || !IsReductionProducer(producer) || !HasOrdinaryClosedTryTarget(combine))
            {
                return false;
            }

            // The tuple consumes the key. Only the three outgoing operands
            // cross the producer call. Spill in reverse argument order.
            EmitFrameAllocation(4, 3, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(parameter.Value, 1);
            var at = EmitBranchCall(producer, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            EmitBranchTail(combine, 3, at);

            return true;
        }

        private bool TryEmitMirroredHeadComparisons(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [var first, var second,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Call { Function: AutoImportNames.Min or AutoImportNames.Max, DynamicRemote: false } fallback
                }]
                || !DistinctBindings(a, b) || !MatchesVariables(fallback.Arguments, a, b) || !owner.ResolvesErlangBif(fallback)
                || !ReadsInterval(first, 1, 2) || !ReadsInterval(second, 2, 1))
            {
                return false;
            }

            // A head projection is safe only if every caller constructs the
            // cons. An exported function or a fun reference defeats the proof.
            (long? Lower, long? Upper)? range = null;
            if (!HasOnlyLocalCalls(function, 3, ProveInputs) || range is not { } bounds)
            {
                return false;
            }

            int reversed = Label();
            int upperTest = Label();
            int other = Label();
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.EmitNonemptyList(2, other);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 4);
            Compare(IsGreaterOrEqual, reversed, 3);
            Compare(IsLess, upperTest, 4);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(reversed);
            Compare(IsGreaterOrEqual, other, 4);
            Mark(upperTest);
            Compare(IsLess, other, 3);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, fallback.Function, 2));
            owner.EmitTypedRegister(1, ConsTypeBits);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;

            void Compare(byte opcode, int failure, int head)
            {
                owner.Op(opcode, LabelTag, failure);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    bounds.Lower,
                    bounds.Upper
                );
                owner.Operand(XRegisterTag, head);
            }

            bool ProveInputs(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments is not [Expr.Variable measured, Expr.List { Items.Count: > 0 }, _])
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is not Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call producer },
                        Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, ..] }] }
                    ]
                        } || binding.Name != measured.Name || ReadArithmeticCallRange(producer) is not { } result
                        || !callback.Clauses.Any(arm => ReferenceEquals(arm.Body, call)
                            && arm.Patterns.All(p => p is Erlang.Pattern.Variable arg && arg.Name != measured.Name)))
                    {
                        continue;
                    }

                    range ??= result;

                    return range == result;
                }

                return false;
            }

            static bool ReadsInterval(Clause row, int lower, int upper) =>
                row.Patterns[0] is Erlang.Pattern.Variable key
                && row.Patterns[lower] is AliasPattern
                {
                    Left: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable start], Tail: Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard } },
                    Right: Erlang.Pattern.Variable whole
                }
                && row.Patterns[upper] is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable end], Tail: Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard } }
                && DistinctBindings(
                    key,
                    start,
                    end,
                    whole
                )
                && row.Guard is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable low, Right: Expr.Variable right },
                    Right: Expr.Binary { Operator: ErlangOperators.Less, Left: Expr.Variable left, Right: Expr.Variable high }
                }
                && low.Name == start.Name && left.Name == key.Name && right.Name == key.Name && high.Name == end.Name
                && row.Body is Expr.Variable returned && returned.Name == whole.Name;
        }

        private bool TryEmitKeyedFoldResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable list],
                    Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Ok } }, Erlang.Pattern.Variable value] }],
                            Body: Expr.Variable found
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: MapResultAtoms.Error } }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Throw, DynamicRemote: false,
                                Arguments: [Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable absent] }]
                            } error
                        }
                    ]
                    }
                }]
                || !DistinctBindings(key, list, value) || !MatchesVariables(select.Arguments, key, list)
                || value.Name != found.Name || absent.Name != key.Name || !owner.ResolvesErlangBif(error)
                || !HasOrdinaryClosedTryTarget(select) || localFunctions[(select.Function, 2)].Clauses is not [var first, var second]
                || ReadConsFoldRow(first, 1) is not { Width: 2, Tail: not null } small
                || ReadConsFoldRow(second, 1) is not { Width: 3, Tail: not null } large
                || ReadKeyedFold(small, large, select.Function) is null)
            {
                return false;
            }

            int missing = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(select, location);
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitFrameReturn(1);
            Mark(missing);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 0);
            EmitBranchTail(error, 1, at);

            return true;
        }
    }
}
