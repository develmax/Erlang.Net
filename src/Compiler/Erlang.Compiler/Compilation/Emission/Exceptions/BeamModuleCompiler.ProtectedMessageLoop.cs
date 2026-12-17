using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedPayloadLoops(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitCheckedPayloadLoop(function, failure) || TryEmitProtectedMapIteration(function, failure);
        }

        private sealed record PairAlternativeGuard(
            (Atom Key, int Tag, int Register)[] Fields,
            byte Before,
            byte[] First,
            byte Second,
            Atom NestedKey,
            byte DirectType,
            byte HeadType,
            Atom FinalKey,
            byte[] FinalTypes,
            byte After
        );

        private PairAlternativeGuard? ReadPairAlternativeGuard(MapPattern pattern, Expr guard)
        {
            if (ReadAtomMapFields(pattern) is not [var before, var after, var payload]
                || Split(guard, ErlangOperators.AndAlso) is not [var left, var alternatives, var right]
                || Test(left, expr => Direct(expr, before.Variable)) is not byte prefix
                || Test(right, expr => Direct(expr, after.Variable)) is not byte suffix
                || Split(alternatives, ErlangOperators.OrElse) is not [var pair, var nested, var last]
                || Split(pair, ErlangOperators.AndAlso) is not [var tuple, var size, var first, var second]
                || Test(tuple, expr => Direct(expr, payload.Variable)) != IsTuple
                || size is not Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: Expr.Call { Arguments: [var source] } length, Right: Expr.Literal { Value: Integer count }
                }
                || !Bif(length, AutoImportNames.TupleSize) || !Direct(source, payload.Variable) || count.Value != 2
                || Types(first, 1) is not { Length: > 0 } firstTypes || Test(second, expr => Field(expr, 2)) is not byte secondType
                || Split(nested, ErlangOperators.AndAlso) is not [var condition, var values] || Compare(condition) is not { } key
                || Split(values, ErlangOperators.OrElse) is not [var direct, var nonempty]
                || Test(direct, expr => Field(expr, 2)) is not byte directType
                || Split(nonempty, ErlangOperators.AndAlso) is not [var list, var test]
                || Test(list, expr => Field(expr, 2)) != IsList
                || Test(test, expr => expr is Expr.Call { Arguments: [var input] } hd && Bif(hd, AutoImportNames.Hd) && Field(input, 2)) is not byte head
                || Split(last, ErlangOperators.AndAlso) is not [var choice, var acceptable]
                || Compare(choice) is not { } other || key.Equals(other) || Types(acceptable, 2) is not { Length: > 0 } final)
            {
                return null;
            }

            return new(
                [(before.Key, XRegisterTag, 1), (after.Key, XRegisterTag, 2), (payload.Key, XRegisterTag, 3)],
                prefix,
                firstTypes,
                secondType,
                key,
                directType,
                head,
                other,
                final,
                suffix
            );

            static Expr[] Split(Expr expr, string op) =>
                expr is Expr.Binary binary && binary.Operator == op ? [.. Split(binary.Left, op), .. Split(binary.Right, op)] : [expr];

            static bool Direct(Expr expr, Pattern.Variable input) => expr is Expr.Variable variable && variable.Name == input.Name;

            bool Bif(Expr.Call call, string name) => IsGuardBif(call, name) && owner.ResolvesErlangBif(call);

            bool Field(Expr expr, int position) =>
                expr is Expr.Call { Arguments: [Expr.Literal { Value: Integer index }, var subject] } read
                && IsElementGuardCall(read) && owner.ResolvesErlangBif(read)
                && index.Value == position && Direct(subject, payload.Variable);

            Atom? Compare(Expr expr) =>
                expr is Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                    Left: var member, Right: Expr.Literal { Value: Atom tag }
                } && Field(member, 1) ? tag : null;

            byte? Test(Expr expr, Func<Expr, bool> matches)
            {
                if (expr is not Expr.Call { Arguments: [var operand], DynamicRemote: false } check || !owner.ResolvesErlangBif(check)
                    || !matches(operand) || TypeGuardOpcode(check) is not (IsAtom or IsTuple or IsMap or IsBinary or IsList or IsInteger))
                {
                    return null;
                }

                return TypeGuardOpcode(check);
            }

            byte[]? Types(Expr expr, int position)
            {
                var types = Split(expr, ErlangOperators.OrElse).Select(item => Test(item, value => Field(value, position))).ToArray();

                return types.All(type => type.HasValue) ? types.Select(type => type.GetValueOrDefault()).ToArray() : null;
            }
        }

        private void EmitPairAlternativeGuard(PairAlternativeGuard guard, int failure)
        {
            int tags = Label();
            int firstDone = Label();
            int nested = Label();
            int last = Label();
            int accept = Label();
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                guard.Fields
            );
            Check(guard.Before, 1, failure);
            EmitTupleArityGuard(3, 2, tags);
            owner.EmitTuplePart(3, 0, 1);
            Alternatives(guard.First, tags, firstDone);
            Mark(firstDone);
            owner.EmitTuplePart(3, 1, 1);
            Check(guard.Second, 1, tags);
            JumpTo(accept);

            // The second disjunct has no tuple-size proof on its incoming edge.
            // element/2 may fail here. An exception in a guard rejects the entire arm.
            Mark(tags);
            EmitElementInstruction(failure);
            owner.LiteralOperand(new Integer(1));
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            owner.EmitAtomTest(1, guard.NestedKey.Name, last);
            ReadSecond(4);
            Check(guard.DirectType, 4, nested);
            JumpTo(accept);
            Mark(nested);
            Check(IsList, 4, last);
            owner.Op(BifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Hd, 1));
            owner.EmitTypedRegister(4, ProperListTypeBits);
            owner.Operand(XRegisterTag, 4);
            Check(guard.HeadType, 4, last);
            JumpTo(accept);
            Mark(last);
            owner.EmitAtomTest(1, guard.FinalKey.Name, failure);
            ReadSecond(1);
            Alternatives(guard.FinalTypes, failure, accept);
            Mark(accept);
            Check(guard.After, 2, failure);

            void ReadSecond(int destination)
            {
                EmitElementInstruction(failure);
                owner.LiteralOperand(new Integer(2));
                owner.EmitTypedRegister(3, TupleTypeBits);
                owner.Operand(XRegisterTag, destination);
            }

            void Check(byte opcode, int register, int reject)
            {
                owner.Op(opcode, LabelTag, reject);
                owner.Operand(XRegisterTag, register);
            }

            void Alternatives(byte[] tests, int reject, int success)
            {
                foreach (byte type in tests[..^1])
                {
                    int next = Label();
                    Check(type, 1, next);
                    JumpTo(success);
                    Mark(next);
                }

                Check(tests[^1], 1, reject);
            }
        }

        private bool TryEmitCheckedPayloadLoop(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable subject, Pattern.List
                    {
                        Items: [AliasPattern head], Tail: Pattern.Variable tail
                    }, Pattern.Variable state],
                    Body: Expr.Try
                    {
                        Body: Expr.Apply { Function: Expr.Variable receiver } invoke, After: null,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }], Body: Expr.Literal unchanged },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom skip }], Body: Expr.Call resume },
                        {
                            Guard: { } guard, Patterns: [AliasPattern mapAlias],
                            Body: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, Expr.Literal { Value: Atom update }] } advance
                        },
                        {
                            Guard: null, Patterns: [Pattern.Variable unexpected], Body: Expr.Call
                            {
                                Arguments: [Expr.Variable d, Expr.Variable e, Expr.Variable f,
                                    Expr.Tuple { Items: [var tag, Expr.Variable value] }]
                            } reject
                        }],
                        Catches: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable stack] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable g, Expr.Variable h, Expr.Variable i,
                                Expr.Tuple { Items: [Expr.Variable cls, Expr.Variable why, Expr.Call transform] }]
                            } recover
                        }]
                    }
                },
                { Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second, var nil, Pattern.Literal ignored], Body: Expr.Literal initial },
                { Guard: null, Patterns: [Pattern.Variable third, Pattern.Variable fourth, var end, Pattern.Literal changed], Body: Expr.Variable final }]
                || !TryReadPatternAlias(head, out var item, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Variable unused, Pattern.Tuple { Items: [Pattern.Variable fun, Pattern.Variable argument] }] }
                || !TryReadPatternAlias(mapAlias, out var replacement, out var fields) || fields is not MapPattern map
                || ReadAtomMapFields(map) is not { Length: 3 } columns
                || !DistinctBindings([key, subject, item, tail, state, fun, argument, unused, replacement, unexpected, kind,
                    reason, stack, .. columns.Select(column => column.Variable)])
                || !DistinctBindings(first, second) || !DistinctBindings(third, fourth)
                || !MatchesVariables(invoke.Arguments, subject, argument) || fun.Name != receiver.Name || !stop.Equals(unchanged.Value)
                || skip.Equals(stop) || !MatchesVariables(
                    resume.Arguments,
                    key,
                    subject,
                    tail,
                    state
                )
                || resume.Function != function.Name || advance.Function != function.Name
                || !Local(resume) || !Local(advance) || !Local(reject) || !Local(recover)
                || a.Name != key.Name || b.Name != replacement.Name || c.Name != tail.Name
                || d.Name != item.Name || e.Name != key.Name || f.Name != subject.Name || value.Name != unexpected.Name
                || g.Name != item.Name || h.Name != key.Name || i.Name != subject.Name || cls.Name != kind.Name || why.Name != reason.Name
                || !TryFoldSourceConstant(tag, out var badValue) || !MatchesVariables(transform.Arguments, stack)
                || !TryResolveOrdinaryCallTarget(transform, out _) || ListEntryTest(nil) != IsNil || ListEntryTest(end) != IsNil
                || !skip.Equals(ignored.Value) || !skip.Equals(initial.Value) || !changed.Value.Equals(update)
                || skip.Equals(update) || final.Name != fourth.Name || ReadPairAlternativeGuard(map, guard) is not { } test
                || !HasOnlyLoopStates(
                    function,
                    resume,
                    skip,
                    update
                ))
            {
                return false;
            }

            int empty = Label();
            int handler = Label();
            int scalar = Label();
            int done = Label();
            int again = Label();
            int bad = Label();
            int original = Label();
            owner.EmitNonemptyList(2, empty);
            owner.EmitListParts(
                2,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitTupleCheck(4, 2, failure);
            owner.EmitTuplePart(4, 1, 6);
            owner.EmitTupleCheck(6, 2, failure);
            owner.EmitTuplePart(6, 0, 2);
            owner.EmitTuplePart(6, 1, 6);
            EmitFrameAllocation(7, 6);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(5, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.Op(TryEnter, YRegisterTag, 5);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                6,
                XRegisterTag,
                1
            );
            var at = location;
            owner.EmitArithmeticLine(invoke.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, 2);
            owner.Op(TryEnd, YRegisterTag, 5);
            EmitMapTypeTest(0, scalar);
            EmitPairAlternativeGuard(test, bad);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(update, 3);
            ReloadOutgoingY(4, 0);
            Tail(advance, 6);
            Mark(scalar);
            if (CompareAtoms(stop, skip) < 0)
            {
                owner.EmitAtomSelection(
                    0,
                    bad,
                    stop.Name,
                    done,
                    skip.Name,
                    again
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    0,
                    bad,
                    skip.Name,
                    again,
                    stop.Name,
                    done
                );
            }

            Mark(done);
            owner.EmitFrameReturn(6);
            Mark(again);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 3);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(4, 0);
            Tail(resume, 6);
            Mark(bad);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 3);
            owner.LiteralOperand(badValue);
            owner.Operand(XRegisterTag, 0);
            Failure(reject, 6);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 5);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 5);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 5);
            EmitBranchCall(transform, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 3);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(XRegisterTag, 0);
            Failure(recover, 5);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 2, failure);
            owner.EmitAtomTest(3, update.Name, original);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(original);
            owner.EmitLiteralReturn(skip);

            return true;

            bool Local(Expr.Call call) => call is { Module: null, DynamicRemote: false } && entries.ContainsKey((call.Function, 4));

            void Tail(Expr.Call call, int frame) =>
                EmitTailLocal(owner.LocalCallTarget(call.Function, 4, entries[(call.Function, 4)]), 4, frame);

            void Failure(Expr.Call call, int frame)
            {
                ReloadOutgoingY(frame - 3, 2);
                ReloadOutgoingY(frame - 2, 1);
                ReloadOutgoingY(0, 0);
                Tail(call, frame);
            }
        }

        private bool HasOnlyLoopStates(
            FunctionDefinition target,
            Expr.Call forwarded,
            Atom first,
            Atom second
        )
        {
            var signature = (target.Name, target.Arity);
            if (owner.exportedFunctions.Contains(signature))
            {
                return false;
            }

            foreach (var expr in localFunctions.Values.SelectMany(candidate => LocalFunctionEntries.ClauseExpressions(candidate.Clauses))
                .SelectMany(LocalFunctionEntries.Walk))
            {
                if (expr is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                {
                    return false;
                }

                if (expr is Expr.Call { Module: null, DynamicRemote: false } call
                    && (call.Function, call.Arguments.Count) == signature && !ReferenceEquals(call, forwarded)
                    && (call.Arguments[^1] is not Expr.Literal literal || !first.Equals(literal.Value) && !second.Equals(literal.Value)))
                {
                    return false;
                }
            }

            return true;
        }

        private sealed record ProtectedReport(
            Expr.Case Choice,
            Expr.Call Test,
            Term Level,
            Term Source,
            Expr.Call Write,
            Term Priority,
            Term Metadata,
            Expr.Call? Transform,
            CallArgumentConstructions Items
        );

        private ProtectedReport? ReadProtectedReport(
            Expr.Case decision,
            Dictionary<string, int> saved,
            Pattern.Variable subject,
            Pattern.Variable? trace
        )
        {
            if (decision.Value is not Expr.Call { Arguments: [var level, var source] } test
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryFoldSourceConstant(level, out var a)
                || !TryFoldSourceConstant(source, out var b) || !ReadBooleanBranches(decision, out var yes, out var no)
                || !TryFoldSourceConstant(no, out _) || yes is not Expr.Sequence { Items: [var effect, var result] }
                || !TryFoldSourceConstant(result, out _))
            {
                return null;
            }

            if (effect is Expr.Match { Pattern: Pattern.Variable name, Value: var unwrapped } && IsWildcard(name))
            {
                effect = unwrapped;
            }

            if (effect is not Expr.Call
                {
                    Arguments: [var priority, var metadata, Expr.Variable input,
                Expr.List { Tail: null, Items: [Expr.List { Tail: null } report] }]
                } write
                || !TryResolveOrdinaryCallTarget(write, out _) || input.Name != subject.Name
                || !TryFoldSourceConstant(priority, out var severity) || !TryFoldSourceConstant(metadata, out var origin))
            {
                return null;
            }

            var inputs = new Dictionary<string, int>();
            Expr.Call? transform = null;
            if (trace is not null)
            {
                if (report.Items is not [.., Expr.Tuple { Items: [var tag, Expr.Tuple { Items: [.., Expr.Call convert] } tuple] } last]
                    || !MatchesVariables(convert.Arguments, trace) || !TryResolveOrdinaryCallTarget(convert, out _)
                    || LocalFunctionEntries.Walk(report).OfType<Expr.Variable>().Count(variable => variable.Name == trace.Name) != 1)
                {
                    return null;
                }

                var fields = tuple.Items.ToArray();
                fields[^1] = new Expr.Variable(trace.Name);
                var members = report.Items.ToArray();
                members[^1] = last with { Items = [tag, tuple with { Items = fields }] };
                report = report with { Items = members };
                inputs[trace.Name] = 0;
                transform = convert;
            }

            if (ReadCallArgumentConstructions(
                [report],
                -1,
                saved,
                inputs: inputs,
                stageConsOperands: true
            ) is not { Constructions.Count: > 0, Constants.Count: 0, Loads.Count: 0, Moves.Count: 0 } plan)
            {
                return null;
            }

            return new(
                decision,
                test,
                a,
                b,
                write,
                severity,
                origin,
                transform,
                plan
            );
        }

        private void EmitProtectedReport(
            ProtectedReport report,
            BeamSourceLocation previous,
            int resume,
            int invalid
        )
        {
            int write = Label();
            owner.EmitConstant(report.Source, 1);
            if (report.Transform is null)
            {
                owner.EmitSlotKills([0, 1, 2, 4, 6]);
            }

            owner.EmitConstant(report.Level, 0);
            var at = EmitBranchCall(report.Test, previous);
            EmitBooleanSelector(write, resume, invalid);
            if (report.Transform is { } transform)
            {
                ReloadOutgoingY(9, 0);
                owner.instructions.WriteByte(BuildStacktrace);
                EmitFrameInitialization(9, 10);
                at = EmitBranchCall(transform, at);
            }

            EmitOwnedRecordHeap(report.Items.Constructions.Sum(item => item.HeapWords) + ConsHeapWords, report.Items.Live);
            EmitCallArgumentConstructions(report.Items, -1, heapChecked: true);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 3);
            owner.EmitConstant(report.Metadata, 1);
            ReloadOutgoingY(3, 2);
            owner.EmitSlotKills(report.Transform is null ? [3, 9] : [0, 1, 2, 3, 4, 6]);
            owner.EmitConstant(report.Priority, 0);
            EmitBranchCall(report.Write, at);
        }

        private bool TryEmitProtectedMapIteration(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern eventAlias, Pattern.List { Items: [Pattern.Variable id], Tail: Pattern.Variable tail },
                        Pattern.Variable state], Body: Expr.Sequence
                        {
                            Items: [Expr.Case
                            {
                                Value: Expr.Call get,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom found }, AliasPattern configAlias] }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                Expr.Match { Pattern: Pattern.Variable options, Value: var defaults },
                                Expr.Case
                                        {
                                            Value: Expr.Call choose, Clauses: [
                                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom stop }], Body: var ignore },
                                            {
                                                Guard: null, Patterns: [Pattern.Variable accepted], Body: Expr.Sequence
                                                {
                                                    Items: [
                                        Expr.Match
                                                    {
                                                        Pattern: Pattern.Variable prepared, Value: Expr.Call
                                                        {
                                                            Arguments: [var omitted, Expr.Variable configInput]
                                                        } adjust
                                                    },
                                        Expr.Try
                                                    {
                                                        Body: Expr.Call
                                                        {
                                                            Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom method },
                                                Expr.List { Tail: null } args]
                                                        } invoke, Clauses.Count: 0, After: null,
                                                        Catches: [
                                                        {
                                                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable reason, Pattern.Variable trace] }],
                                                            Body: Expr.Case
                                                            {
                                                                Value: Expr.Call remove, Clauses: [
                                                                {
                                                                    Guard: null, Patterns: [Pattern.Literal { Value: Atom success }],
                                                                    Body: Expr.Sequence
                                                                    {
                                                                        Items: [
                                                        Expr.Call { Arguments: [var severity, Expr.Tuple { Items: [var notification, Expr.Variable subject] }] } notify,
                                                        Expr.Case acknowledged]
                                                                    }
                                                                },
                                                                {
                                                                    Guard: null, Patterns: [Pattern.Tuple
                                                                    {
                                                                        Items: [Pattern.Literal { Value: Atom problem },
                                                            Pattern.Tuple { Items: [Pattern.Literal { Value: Atom gone }, Pattern.Variable ignored] }]
                                                                    }],
                                                                    Body: var removed
                                                                },
                                                                {
                                                                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal repeated, Pattern.Variable detail] }],
                                                                    Body: Expr.Case other
                                                                }]
                                                            } removal
                                                        }]
                                                    }]
                                                }
                                            }]
                                        }]
                                    }
                                },
                                { Guard: null, Patterns: [Pattern.Variable fallback], Body: var skip }]
                            }, Expr.Call loop]
                        }
                },
                { Guard: null, Patterns: [Pattern.Variable x, var nil, Pattern.Variable y], Body: var terminal }]
                || !TryReadPatternAlias(eventAlias, out var item, out var first)
                || first is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom field }, Value: Pattern.Variable level }] }
                || !TryReadPatternAlias(configAlias, out var config, out var second)
                || second is not MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Pattern.Variable module }] }
                || !DistinctBindings([item, level, id, tail, state, config, module, options, accepted, prepared, kind, reason, trace, detail])
                || !IsWildcard(ignored) || !IsWildcard(fallback) || !DistinctBindings(x, y)
                || !MatchesVariables(
                    get.Arguments,
                    state,
                    id,
                    level
                ) || !TryResolveOrdinaryCallTarget(get, out _)
                || !IsDefaultMapRead(
                    defaults,
                    config.Name,
                    out var lookup,
                    out var replacement
                )
                || !MatchesVariables(
                    choose.Arguments,
                    id,
                    item,
                    options,
                    config
                ) || !TryResolveOrdinaryCallTarget(choose, out _)
                || !TryFoldSourceConstant(omitted, out var exclusion) || configInput.Name != config.Name
                || !TryResolveOrdinaryCallTarget(adjust, out _) || !IsExpandedApply(invoke) || receiver.Name != module.Name
                || !MatchesVariables(args.Items, accepted, prepared) || !MatchesVariables(remove.Arguments, id)
                || !TryResolveOrdinaryCallTarget(remove, out _) || !TryResolveOrdinaryCallTarget(notify, out _)
                || !TryFoldSourceConstant(severity, out var kindValue) || !TryFoldSourceConstant(notification, out var label)
                || subject.Name != id.Name || !repeated.Value.Equals(problem)
                || !TryFoldSourceConstant(ignore, out _) || !TryFoldSourceConstant(skip, out _) || !TryFoldSourceConstant(removed, out _)
                || ListEntryTest(nil) != IsNil || !TryFoldSourceConstant(terminal, out var result)
                || loop.Module is not null || loop.DynamicRemote || loop.Function != function.Name || !MatchesVariables(
                    loop.Arguments,
                    item,
                    tail,
                    state
                )
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            var saved = new Dictionary<string, int>
            {
                [kind.Name] = 0,
                [reason.Name] = 1,
                [prepared.Name] = 2,
                [accepted.Name] = 3,
                [module.Name] = 4,
                [tail.Name] = 5,
                [id.Name] = 6,
                [state.Name] = 7,
                [item.Name] = 8
            };
            if (ReadProtectedReport(
                acknowledged,
                saved,
                accepted,
                trace
            ) is not { } onSuccess || ReadProtectedReport(
                other,
                new Dictionary<string, int> { [detail.Name] = 9, [accepted.Name] = 3 },
                accepted,
                null
            ) is not { } onFailure)
            {
                return false;
            }

            int empty = Label();
            int resume = Label();
            int handler = Label();
            int report = Label();
            int ready = Label();
            int invalidFailure = Label();
            int invalidSuccess = Label();
            int invalid = Label();
            EmitMapTypeTest(0, empty);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                empty,
                (field, XRegisterTag, 3)
            );
            owner.EmitNonemptyList(1, empty);
            EmitFrameAllocation(4, 10);
            owner.EmitSlotKills([0, 1, 2, 3, 4, 9]);
            SaveOutgoingX(2, 7);
            SaveOutgoingX(0, 8);
            owner.EmitListParts(
                1,
                YRegisterTag,
                6,
                YRegisterTag,
                5
            );
            ReloadOutgoingY(6, 1);
            owner.MoveToX0(XRegisterTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            var at = EmitBranchCall(get, location);
            EmitDetailRecordTest(
                0,
                2,
                found,
                resume
            );
            SaveRequestField(0, 1, 9);
            owner.Op(IsMap, LabelTag, resume);
            owner.Operand(YRegisterTag, 9);
            EmitKnownMapFields(
                YRegisterTag,
                9,
                resume,
                (key, YRegisterTag, 4)
            );
            EmitKnownMapDefault(
                YRegisterTag,
                9,
                2,
                lookup,
                replacement
            );
            ReloadOutgoingY(8, 1);
            ReloadOutgoingY(9, 3);
            ReloadOutgoingY(6, 0);
            at = EmitBranchCall(choose, at);
            SaveOutgoingX(0, 3);
            owner.Op(ExactNotEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop);
            ReloadOutgoingY(9, 1);
            EmitFrameInitialization(9, 10);
            owner.EmitConstant(exclusion, 0);
            at = EmitBranchCall(adjust, at);
            SaveOutgoingX(0, 2);
            owner.Op(TryEnter, YRegisterTag, 9);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(4, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(method, 3);
            ReloadOutgoingY(3, 0);
            owner.EmitCallLine(invoke, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            owner.Op(TryEnd, YRegisterTag, 9);
            JumpTo(resume);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 9);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 9);
            ReloadOutgoingY(6, 0);
            at = EmitBranchCall(remove, CallLocation(invoke, at));
            EmitCheckedPairSelector(problem, ready, invalid);
            SaveRequestField(0, 1, 9);
            owner.Op(IsTaggedTuple, LabelTag, report);
            owner.Operand(YRegisterTag, 9);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(gone);
            JumpTo(resume);
            Mark(report);
            EmitProtectedReport(
                onFailure,
                at,
                resume,
                invalidFailure
            );
            JumpTo(resume);
            Mark(ready);
            EmitConfigurationAtomTest(success, invalid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(label);
            owner.Operand(YRegisterTag, 6);
            owner.EmitConstant(kindValue, 0);
            at = EmitBranchCall(notify, at);
            EmitProtectedReport(
                onSuccess,
                at,
                resume,
                invalidSuccess
            );
            Mark(resume);
            ReloadOutgoingY(5, 1);
            ReloadOutgoingY(7, 2);
            ReloadOutgoingY(8, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 10);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.EmitLiteralReturn(result);
            EmitBooleanCaseFailure(invalidFailure, CaseSourceLocation(other));
            EmitBooleanCaseFailure(invalidSuccess, CaseSourceLocation(acknowledged));
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(removal));

            return true;
        }

        private bool TryEmitProtectedMessageLoop(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Arity != 0 || !entries.TryGetValue((function.Name, 0), out int entry)
                || function.Clauses is not
                [
                    { Guard: null, Body: Expr.Sequence { Items: [var first, var last] } }
                ]
                || UnwrapWildcardMatch(last) is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [] } retry
                || retry.Function != function.Name
                || UnwrapWildcardMatch(first) is not Expr.Receive
                {
                    Timeout: null,
                    After: null,
                    Clauses:
                    [
                        {
                            Guard: null,
                            Patterns: [Pattern.Variable received],
                            Body: Expr.Try
                            {
                                Clauses: [],
                                After: null,
                                Body: Expr.Call { Arguments: [Expr.Variable argument] } call,
                                Catches:
                                [
                                    {
                                        Guard: null,
                                        Patterns: [Pattern.Tuple { Items: var caught }],
                                        Body: Expr.Literal
                                    }
                                ]
                            }
                        }
                    ]
                }
                || received.Name == VariableScopeNames.Wildcard || received.Name != argument.Name
                || caught.Count != 3 || caught.Any(item =>
                    item is not global::Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                || !TryResolveOrdinaryCallTarget(call, out string? module))
            {
                return false;
            }

            int scan = Label();
            int handler = Label();
            int resume = Label();
            int wait = Label();
            const int handlerFrame = 1;
            const int tryToken = 0;

            // The only live value after remove_message is the outgoing message.
            // The matching protected region owns one Y try tag. Both results
            // are ignored before the tail call resumes the receive loop.
            EmitFrameAllocation(arity: 0, size: handlerFrame);
            EmitFrameInitialization(0, handlerFrame);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(TryEnter, YRegisterTag, tryToken);
            owner.Operand(LabelTag, handler);
            owner.EmitCallLine(call, location);
            Call(module, call.Function, call.Arguments.Count);
            owner.Op(TryEnd, YRegisterTag, tryToken);
            JumpTo(resume);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, tryToken);
            Mark(resume);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, retry.Arguments.Count);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, handlerFrame);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }
    }
}
