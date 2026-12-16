using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedConversions(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return TryEmitGuardedTupleForward(function)
                || TryEmitConvertedReturn(function)
                || TryEmitConvertedPairCase(function)
                || TryEmitCaughtFieldReplacement(function);
        }

        private static (Atom Outer, Atom Inner)? ReadNestedTagResult(Expr body, Erlang.Pattern.Variable input) =>
            body is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom wrapper }, Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable argument]
                }]
            } && argument.Name == input.Name && !IsWildcard(input) ? (wrapper, tag) : null;

        private void EmitNestedTagResult((Atom Outer, Atom Inner) pair, int input, int? slots = null)
        {
            EmitOwnedRecordHeap(6, input + 1);
            EmitWrappingPair(pair.Inner, input);
            EmitWrappingPair(pair.Outer, 0);
            if (slots is int frame)
            {
                owner.EmitFrameReturn(frame);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }
        }

        private void EmitWrappingPair(Atom tag, int input)
        {
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, input);
        }

        private void EmitLiteralBranches(int register, int failure, params (Term Key, int Label)[] branches)
        {
            owner.Op(SelectValue, XRegisterTag, register);
            owner.EmitMembershipSelectTable(
                failure,
                branches.OrderBy(entry => entry.Key, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true))).ToArray()
            );
        }

        private bool TryEmitGuardedTupleForward(FunctionDefinition function)
        {
            if (function.Arity < 2 || function.Arity >= FirstReservedXRegister || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null, Patterns: [_, Erlang.Pattern.Variable input, ..] } fallback
                || !HasUnconditionalParameters(fallback) || ReadNestedTagResult(fallback.Body, input) is not { } invalid)
            {
                return false;
            }

            var keys = new HashSet<Atom>();
            Expr.Call? target = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Patterns: [_, AliasPattern pair, ..],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                            Left: Expr.Variable projected, Right: Expr.Literal { Value: Atom key }
                        },
                        Body: Expr.Call { Module: null, DynamicRemote: false } call
                    }
                    || !ReadEventState(pair, out var value, out var fields)
                    || fields is not [Erlang.Pattern.Variable tag, var unused] || !IsWildcard(unused) || tag.Name != projected.Name
                    || !keys.Add(key) || !entries.ContainsKey((call.Function, function.Arity))
                    || target is not null && target.Function != call.Function)
                {
                    return false;
                }

                var parameters = row.Patterns.Select((parameter, index) => index == 1 ? value : parameter)
                    .OfType<Erlang.Pattern.Variable>().ToArray();
                if (parameters.Length != function.Arity || !DistinctBindings([tag, .. parameters])
                    || !MatchesVariables(call.Arguments, parameters))
                {
                    return false;
                }

                target = call;
            }

            int common = Label();
            int other = Label();
            owner.EmitTupleCheck(1, 2, other);
            owner.EmitTuplePart(1, 0, function.Arity);
            EmitLiteralBranches(function.Arity, other, keys.Select(key => ((Term)key, common)).ToArray());
            Mark(common);
            EmitPreparedTail(target!, location);
            Mark(other);
            EmitNestedTagResult(invalid, 1);

            return true;
        }

        private bool IsUnaryEntryTest(Expr? guard, string operation, Erlang.Pattern.Variable input) =>
            guard is Expr.Call test && test.Function == operation && owner.ResolvesErlangBif(test)
            && MatchesVariables(test.Arguments, input);

        private static bool ReadRebuiltPair(Clause row, out Atom tag, out Erlang.Pattern.Variable field)
        {
            if (row is
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom atom }, Erlang.Pattern.Variable payload] }],
                    Body: Expr.Tuple { Items: [Expr.Literal first, Expr.Variable last] }
                }
                && atom.Equals(first.Value) && !IsWildcard(payload) && payload.Name == last.Name)
            {
                tag = atom;
                field = payload;

                return true;
            }

            tag = null!;
            field = null!;

            return false;
        }

        private sealed record TaggedPairConversion(
            Expr.Case Choice,
            Expr.Call Recur,
            Expr.Call Convert,
            Atom Accepted,
            Atom Rejected
        );

        private TaggedPairConversion? ReadTaggedPairConversion(Clause row, FunctionDefinition function, Atom primary)
        {
            if (row is not
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [.., Expr.Literal selector] } recur,
                        Clauses: [var good,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom repeated }, Erlang.Pattern.Variable source]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable local,
                                    Value: Expr.Call { Function: AutoImportNames.ListToBinary } convert
                                }, Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable result] }]
                            }
                        }, { Guard: null } bad]
                    } choice
                }
                || !ReadRebuiltPair(good, out var accept, out var value)
                || !IsUnaryEntryTest(good.Guard, AutoImportNames.IsBinary, value)
                || !ReadRebuiltPair(bad, out var reject, out var reason) || accept.Equals(reject)
                || !accept.Equals(repeated) || !accept.Equals(marker.Value) || result.Name != local.Name
                || !IsUnaryEntryTest(convert, AutoImportNames.ListToBinary, source)
                || !primary.Equals(selector.Value) || recur.Function != function.Name
                || !entries.ContainsKey((function.Name, function.Arity)))
            {
                return null;
            }

            var parameters = row.Patterns.SkipLast(1).OfType<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Length + 1 != function.Arity || !MatchesVariables(recur.Arguments.SkipLast(1).ToArray(), parameters)
                || !DistinctBindings([.. parameters, value]) || !DistinctBindings([.. parameters, source, local])
                || !DistinctBindings([.. parameters, reason]))
            {
                return null;
            }

            return new(
                choice,
                recur,
                convert,
                accept,
                reject
            );
        }

        private bool TryEmitConvertedReturn(FunctionDefinition function)
        {
            if (function.Arity != 5 || function.Clauses is not [
                { Patterns: [var exact, .., Erlang.Pattern.Literal { Value: Atom primary }] } first,
                { Patterns: [Erlang.Pattern.Variable config, .., Erlang.Pattern.Literal { Value: Atom same }] } second,
                { Patterns: [.., Erlang.Pattern.Literal { Value: Atom secondary }] } alternative,
                .., { Guard: null, Patterns: [Erlang.Pattern.Variable input, ..] } fallback]
                || ReadClosedListPattern(exact) is not Cons literal || !primary.Equals(same) || primary.Equals(secondary)
                || !HasUnconditionalParameters(fallback)
                || !HasUnconditionalParameters(first with { Patterns = first.Patterns.Skip(1).SkipLast(1).ToArray() })
                || !HasUnconditionalParameters(second with { Patterns = second.Patterns.SkipLast(1).ToArray() })
                || ReadTaggedPairConversion(alternative, function, primary) is not { } convert)
            {
                return false;
            }

            if (function.Clauses.Count == 5)
            {
                return TryEmitGuardedConvertedReturn(
                    function,
                    literal,
                    primary,
                    secondary,
                    convert
                );
            }

            if (function.Clauses.Count != 4 || first.Guard is not null
                || !TryFoldSourceConstant(first.Body, out var value)
                || !TryFoldSourceConstant(second.Body, out var standard) || !value.Equals(standard)
                || value is not TupleTerm { Items: [var status, _] } || !convert.Rejected.Equals(status)
                || second.Guard is not null && !IsUnaryEntryTest(second.Guard, AutoImportNames.IsList, config)
                || ReadNestedTagResult(fallback.Body, input) is not { } error)
            {
                return false;
            }

            // The recursive call is made only in the primary mode. Its complete
            // range must reconstruct the original rejected pair for every input.
            if (!convert.Rejected.Equals(error.Outer))
            {
                return false;
            }

            int hit = second.Guard is null ? 0 : Label();
            int miss = second.Guard is null ? 0 : Label();
            int tail = Label();
            int direct = Label();
            int failed = Label();
            if (second.Guard is not null)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(literal);
                EmitLiteralBranches(
                    4,
                    failed,
                    (primary, hit),
                    (secondary, tail)
                );
                Mark(hit);
                owner.EmitLiteralReturn(value);
                Mark(miss);
            }

            EmitLiteralBranches(
                4,
                failed,
                (primary, direct),
                (secondary, tail)
            );
            Mark(tail);
            owner.EmitConstant(primary, 4);
            EmitPreparedTail(convert.Recur, location);
            Mark(direct);
            if (second.Guard is not null)
            {
                owner.Op(IsList, LabelTag, failed);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitLiteralReturn(standard);
            Mark(failed);
            EmitNestedTagResult(error, 0);

            return true;
        }

        private bool TryEmitGuardedConvertedReturn(
            FunctionDefinition function,
            Term literal,
            Atom primary,
            Atom secondary,
            TaggedPairConversion convert
        )
        {
            if (function.Clauses is not [
                {
                    Patterns: [_, Erlang.Pattern.Variable input, Erlang.Pattern.Variable backend, _, _],
                    Guard: { } firstGuard,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable directModule, Expr.Literal directMethod,
                            Expr.List { Tail: null, Items: [Expr.Literal directPrefix, Expr.Variable directValue] }]
                    } direct
                },
                {
                    Patterns: [Erlang.Pattern.Variable configuration, Erlang.Pattern.Variable data, Erlang.Pattern.Variable encoder, Erlang.Pattern.Variable converter, _],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var listGuard, Right: var secondGuard },
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable receiver, Expr.Literal method, Expr.List
                                {
                                    Tail: null, Items: [Expr.Variable original, Expr.Literal operation, Expr.Variable config]
                                }]
                            } invoke
                        },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom stop }, Erlang.Pattern.Variable reason]
                            }], Body: Expr.Tuple { Items: [Expr.Literal status, Expr.Variable detail] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable bound],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable target, Expr.Literal name,
                                        Expr.List { Tail: null, Items: [Expr.Literal prefix, Expr.Variable source] }]
                            } forward
                        }]
                    }
                },
                _,
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.Variable checkedValue, ..] } invalid,
                { Patterns: [_, Erlang.Pattern.Variable rejected, ..] } other]
                || !HasUnconditionalParameters(invalid)
                || owner.ReadRecordTest(firstGuard) is not (Expr.Variable first, var tag, var arity)
                || owner.ReadRecordTest(secondGuard) is not (Expr.Variable second, var repeated, var size)
                || owner.ReadRecordTest(guard) is not (Expr.Variable last, var final, var width)
                || first.Name != input.Name || second.Name != data.Name || last.Name != checkedValue.Name
                || !tag.Equals(repeated) || !tag.Equals(final) || arity != size || arity != width
                || !DistinctBindings(input, backend) || directModule.Name != backend.Name || directValue.Name != input.Name
                || !IsExpandedApply(direct) || directMethod.Value is not Atom
                || !IsUnaryEntryTest(listGuard, AutoImportNames.IsList, configuration)
                || !DistinctBindings(
                    configuration,
                    data,
                    encoder,
                    converter,
                    reason
                )
                || !DistinctBindings(
                    configuration,
                    data,
                    encoder,
                    converter,
                    bound
                )
                || !IsExpandedApply(invoke) || method.Value is not Atom || receiver.Name != converter.Name
                || original.Name != data.Name || config.Name != configuration.Name || detail.Name != reason.Name
                || !IsExpandedApply(forward) || name.Value is not Atom || target.Name != encoder.Name || source.Name != bound.Name
                || ReadNestedTagResult(invalid.Body, initial) is not { } badConfig
                || ReadNestedTagResult(other.Body, rejected) is not { } badData)
            {
                return false;
            }

            int fast = Label();
            int fallback = Label();
            int caught = Label();
            int ok = Label();
            int check = Label();
            int convertCase = Label();
            int accepted = Label();
            int normalize = Label();
            int rejectedCase = Label();
            int invalidCase = Label();
            int bad = Label();
            int unexpected = Label();
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(literal);
            EmitDetailRecordTest(
                1,
                arity,
                tag,
                check
            );
            EmitLiteralBranches(
                4,
                invalidCase,
                (primary, fast),
                (secondary, convertCase)
            );
            Mark(fast);
            EmitFrameAllocation(3, 0);
            owner.EmitOrderedTailMoves([], [(3, directMethod.Value), (0, directPrefix.Value)]);
            owner.EmitCallLine(direct, location);
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(fallback);
            EmitDetailRecordTest(
                1,
                arity,
                tag,
                check
            );
            owner.EmitAtomTest(4, primary.Name, check);
            owner.Op(IsList, LabelTag, check);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(2, 0);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            owner.EmitOrderedTailMoves([(2, 0), (0, 1)], [(4, method.Value), (1, operation.Value)]);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 1);
            EmitDetailRecordTest(
                0,
                2,
                stop,
                ok
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(status.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            Mark(ok);
            ReloadOutgoingY(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(name.Value, 3);
            owner.EmitConstant(prefix.Value, 0);
            owner.EmitCallLine(forward, CallLocation(invoke, location));
            owner.Op(TailDynamicApply, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);

            Mark(check);
            owner.EmitAtomTest(4, secondary.Name, invalidCase);
            Mark(convertCase);
            EmitFrameAllocation(4, 0);
            owner.EmitConstant(primary, 4);
            var at = EmitBranchCall(convert.Recur, location);
            owner.EmitTupleCheck(0, 2, unexpected);
            owner.EmitTuplePart(0, 0, 1);
            EmitLiteralBranches(
                1,
                unexpected,
                (convert.Accepted, accepted),
                (convert.Rejected, rejectedCase)
            );
            Mark(accepted);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsBinary, LabelTag, normalize);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(0);
            Mark(normalize);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(convert.Convert, at);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(convert.Accepted, 0);
            owner.EmitFrameReturn(0);
            Mark(rejectedCase);
            owner.EmitFrameReturn(0);
            Mark(invalidCase);
            EmitDetailRecordTest(
                1,
                arity,
                tag,
                bad
            );
            EmitNestedTagResult(badConfig, 0);
            Mark(bad);
            EmitNestedTagResult(badData, 1);
            EmitBooleanCaseFailure(unexpected, CaseSourceLocation(convert.Choice));

            return true;
        }

        private bool TryEmitConvertedPairCase(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable config, Erlang.Pattern.Variable input, Erlang.Pattern.Variable backend,
                        Erlang.Pattern.Variable transformer, var ignored],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method }, Expr.List
                            {
                                Tail: null, Items: [Expr.Literal prefix, Expr.Variable source]
                            }]
                        } invoke,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                            }],
                            Body: Expr.Case
                            {
                                Value: Expr.Variable selected,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [var exact],
                                    Body: Expr.Tuple { Items: [Expr.Literal direct, Expr.Variable value] }
                                },
                                {
                                    Guard: null, Patterns: [var other],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Literal wrapped, Expr.Call
                                        {
                                            Arguments: [Expr.Variable receiver, Expr.Literal { Value: Atom name }, Expr.List
                                            {
                                                Tail: null, Items: [Expr.Variable initial, Expr.Literal operation, Expr.Variable options]
                                            }]
                                        } convert]
                                    }
                                }]
                            }
                        },
                        { Guard: null } failure]
                    } choice
                }]
                || !IsWildcard(ignored) || !IsWildcard(other) || ReadClosedListPattern(exact) is not Cons literal
                || !ReadRebuiltPair(failure, out var rejected, out var reason) || rejected.Equals(tag)
                || !DistinctBindings(
                    config,
                    input,
                    backend,
                    transformer,
                    payload
                )
                || !DistinctBindings(
                    config,
                    input,
                    backend,
                    transformer,
                    reason
                )
                || !IsExpandedApply(invoke) || !IsExpandedApply(convert)
                || module.Name != backend.Name || source.Name != input.Name || selected.Name != config.Name
                || !tag.Equals(direct.Value) || !tag.Equals(wrapped.Value) || value.Name != payload.Name
                || receiver.Name != transformer.Name || initial.Name != payload.Name || options.Name != config.Name)
            {
                return false;
            }

            int success = Label();
            int unchanged = Label();
            int bad = Label();
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            owner.EmitOrderedTailMoves([], [(3, method), (0, prefix.Value)]);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 2);
            owner.EmitTupleCheck(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            EmitLiteralBranches(
                1,
                bad,
                (tag, success),
                (rejected, unchanged)
            );
            Mark(success);
            owner.Op(ExactNotEqualTest, LabelTag, unchanged);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(literal);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 2);
            owner.EmitOrderedTailMoves([], [(4, name), (1, operation.Value)]);
            EmitRangeTrim(2, 0);
            owner.EmitCallLine(convert, CallLocation(invoke, location));
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(0);
            Mark(unchanged);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitCaughtFieldReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable input, Erlang.Pattern.Variable backend, var unused],
                    Body: Expr.Case
                    {
                        Value: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [Expr.Variable module, Expr.Literal { Value: Atom method },
                                    Expr.List { Tail: null, Items: [Expr.Variable argument] }]
                            } invoke
                        },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, AliasPattern alias]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable updated,
                                    Value: Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable current, Fields: [{ Index: var index, Value: Expr.Literal replacement }]
                                    } inner
                                }, Expr.Tuple
                                {
                                    Items: [Expr.Literal status, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable outer, Fields: [{ Index: var field, Value: Expr.Variable next }]
                                    } enclosing]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable returned }]
                    }
                }]
                || !IsWildcard(ignored) || !IsWildcard(unused) || !IsExpandedApply(invoke)
                || module.Name != backend.Name || argument.Name != input.Name
                || !ReadEventState(alias, out var binding, out var members) || members.Count != enclosing.Arity
                || members[0] is not Erlang.Pattern.Literal { Value: Atom record } || record.Name != enclosing.Name
                || field < 1 || field >= members.Count || members[field] is not Erlang.Pattern.Variable payload
                || members.Where((_, i) => i > 0 && i != field).Any(item => !IsWildcard(item))
                || !DistinctBindings(
                    input,
                    backend,
                    binding,
                    payload,
                    updated
                ) || !DistinctBindings(input, backend, error)
                || outer.Name != binding.Name || current.Name != payload.Name || next.Name != updated.Name
                || error.Name != returned.Name || !tag.Equals(status.Value))
            {
                return false;
            }

            int caught = Label();
            int other = Label();
            int bad = Label();
            EmitFrameAllocation(3, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], [(2, method)]);
            owner.EmitCallLine(invoke, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                other
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                members.Count,
                record,
                other
            );
            owner.EmitTuplePart(1, field, 0);
            EmitDetailRecordTest(
                0,
                inner.Arity,
                Term.A(inner.Name),
                bad
            );
            EmitOwnedRecordHeap(inner.Arity + 1 + enclosing.Arity + 1 + 3, 2);
            EmitOwnedRecordUpdate(
                inner.Arity,
                XRegisterTag,
                0,
                0,
                [(index, 0, 0, replacement.Value)]
            );
            owner.Op(UpdateRecord, AtomTag, owner.Intern("reuse"));
            owner.Operand(BeamWire.UnsignedTag, enclosing.Arity);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            owner.EmitTypedRegister(0, TupleTypeBits);
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(1);
            Mark(other);
            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.EmitLine(new(inner.FailureSourceFile ?? location.File, inner.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }
    }
}
