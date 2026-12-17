using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ProvesMapLoopChoice(Expr.Call call, Atom rejected, Atom field)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            var target = localFunctions[(call.Function, call.Arguments.Count)];
            bool sawLoop = false;
            bool sawAtom = false;

            return target.Clauses.All(clause => Accept(clause.Body)) && sawLoop && sawAtom;

            bool Accept(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Sequence { Items: [.., var final] }:
                        return Accept(final);
                    case Expr.Case choice:
                        return choice.Clauses.All(clause => Accept(clause.Body));
                    case Expr.Call edge when HasOrdinaryClosedTryTarget(edge):
                        var worker = localFunctions[(edge.Function, edge.Arguments.Count)];
                        sawLoop = true;

                        return ReadCountedMapLoop(worker) is { } loop && loop.Field.Name == field.Name;
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] }:
                        sawAtom = true;

                        return tag.Name == rejected.Name;
                    default:
                        sawAtom = true;

                        return TryFoldSourceConstant(expression, out var term)
                            && term is TupleTerm { Items: [Atom first, _] } && first.Name == rejected.Name;
                }
            }
        }

        private bool TryEmitMapLoopSelection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable extra],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Items: [
                        Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable initial] }], Tail: null
                        },
                        Expr.Variable forwarded]
                    } expand
                },
                { Guard: null, Patterns: [var empty, var ignored], Body: var none },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }], Tail: { } rest
                    },
                        Erlang.Pattern.Tuple
                    {
                        Items: [var opaque, Erlang.Pattern.List
                        {
                            Items: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom option }, Erlang.Pattern.Variable arg] }], Tail: null
                        }]
                    }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var conversion, Expr.Variable second] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: var blank }] },
                                    Erlang.Pattern.Variable bare]
                            }], Body: Expr.Variable same
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [AliasPattern related, Erlang.Pattern.Variable payload] }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                    Expr.Literal banner,
                                    Expr.Tuple { Items: [Expr.Literal indication, Expr.Variable selected, var info] },
                                    Expr.Variable body]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [
                                    Expr.Literal summary,
                                    Expr.Tuple
                                {
                                    Items: [
                                        Expr.Literal level, Expr.Map { Base: null } report, var detail]
                                },
                                    var unfilled]
                            }
                        }]
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var skip], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable passthrough],
                    Body: Expr.Call retry
                }]
                || !TryReadPatternAlias(alias, out var one, out var node)
                || node is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom singleton }, var unused] }
                || !IsEffectWildcard(unused) || !DistinctBindings(one, extra)
                || !HasOrdinaryClosedTryTarget(expand) || expand.Function != function.Name
                || wrapper.Name != tag.Name || initial.Name != one.Name || forwarded.Name != extra.Name
                || !IsEmptyListPattern(empty) || !IsEffectWildcard(ignored) || !IsNilExpression(none)
                || !IsEffectWildcard(skip) || !IsEffectWildcard(rest)
                || !DistinctBindings(tail, passthrough) || !MatchesVariables(retry.Arguments, tail, passthrough)
                || !HasOrdinaryClosedTryTarget(retry) || retry.Function != function.Name
                || !TryReadPatternAlias(related, out var complete, out var shape)
                || shape is not MapPattern
                {
                    Fields: [
                        {
                            Key: Expr.Literal { Value: Atom also },
                            Value: Erlang.Pattern.List { Items: [var head], Tail: { } suffix }
                        }]
                }
                || key.Name != also.Name || !IsEmptyListPattern(blank) || !IsEffectWildcard(head) || !IsEffectWildcard(suffix)
                || !Fresh(bare) || !Fresh(complete, payload) || !Fresh(reason)
                || same.Name != bare.Name || selected.Name != complete.Name || body.Name != payload.Name
                || arg.Name != second.Name || ReadProjectionChain(conversion, value.Name) is not { } normalize
                || !ProvesMapLoopChoice(query, failure, key)
                || !TryFoldSourceConstant(info, out var successInfo) || !TryFoldSourceConstant(detail, out var failureInfo)
                || !IsNilExpression(unfilled))
            {
                return false;
            }

            var values = new SortedDictionary<Atom, Term?>(MapKeyOrder);
            Atom? cause = null;
            foreach (var pair in report.Fields)
            {
                if (pair is not { Exact: false, Key: Expr.Literal { Value: Atom name } } || values.ContainsKey(name))
                {
                    return false;
                }

                if (TryFoldSourceConstant(pair.Value, out var constant))
                {
                    values.Add(name, constant);
                }
                else if (cause is null && pair.Value is Expr.List
                {
                    Tail: null, Items: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom marker }, Expr.Variable failed] },
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom repeat }, Expr.Variable repeated] }]
                }
                    && failed.Name == reason.Name && repeat.Name == option.Name && repeated.Name == arg.Name)
                {
                    cause = marker;
                    values.Add(name, null);
                }
                else
                {
                    return false;
                }
            }

            if (cause is null)
            {
                return false;
            }

            int entryFailure = owner.nextLabel - 2;
            int direct = Label();
            int error = Label();
            int advance = Label();
            int single = Label();
            int nil = Label();
            int missing = Label();

            // The head is dead on every retry. Keep the tail and the original
            // second argument untouched until all tests on the singleton pass.
            owner.EmitNonemptyList(0, single);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                advance,
                XRegisterTag,
                2,
                tag,
                2
            );
            owner.EmitTupleCheck(1, 2, advance);
            owner.EmitTuplePart(1, 1, 3);
            owner.EmitNonemptyList(3, advance);
            owner.EmitListParts(
                3,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitRecordTest(
                advance,
                XRegisterTag,
                4,
                option,
                2
            );
            owner.EmitNilTest(XRegisterTag, 5, advance);

            EmitFrameAllocation(5, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            owner.EmitTuplePart(2, 1, 0);
            var at = EmitProjectionChain(normalize);
            EmitSavedRecordField(0, 1, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(query, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.Op(IsMap, LabelTag, error);
            owner.EmitTypedRegister(1, MapTypeBits | AtomTypeBits);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                missing,
                (key, XRegisterTag, 3)
            );
            owner.EmitNonemptyList(3, direct);
            Wrap(
                banner.Value,
                indication.Value,
                successInfo,
                1,
                3
            );

            Mark(direct);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitFrameReturn(2);

            Mark(error);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(cause);
            owner.Operand(XRegisterTag, 2);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                values.Count
            );
            foreach (var pair in values)
            {
                owner.LiteralOperand(pair.Key);
                if (pair.Value is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }

            Wrap(
                summary.Value,
                level.Value,
                failureInfo,
                0,
                1
            );

            Mark(advance);
            EmitRegisterTailTarget(retry, 2);
            Mark(single);
            owner.Op(IsTuple, LabelTag, nil);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, entryFailure);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(singleton);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapper);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitRegisterTailTarget(expand, 2);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, entryFailure);
            owner.instructions.WriteByte(Return);
            Mark(missing);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            bool Fresh(params Erlang.Pattern.Variable[] vars) =>
                IsEffectWildcard(opaque) ? DistinctBindings([value, arg, .. vars])
                    : opaque is Erlang.Pattern.Variable field && DistinctBindings([field, value, arg, .. vars]);

            void Wrap(
                Term outer,
                Term inner,
                Term metadata,
                int map,
                int live
            )
            {
                EmitOwnedRecordHeap(2 * 4, live);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(inner);
                owner.Operand(XRegisterTag, map);
                owner.LiteralOperand(metadata);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(outer);
                owner.Operand(XRegisterTag, 0);
                if (map == 0)
                {
                    owner.LiteralOperand(Nil.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 2);
                }

                owner.EmitFrameReturn(2);
            }
        }
    }
}
