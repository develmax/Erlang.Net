using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSavedCallbackInputs(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || recursiveClosure?.SelfName is not null)
                return false;

            if (function.Arity == 2 && TryEmitNestedCallbackArguments(function, failure))
                return true;

            if (recursiveClosure is not null)
                return false;

            return function.Arity switch
            {
                1 => TryEmitClosedCallbackInputs(function),
                2 => TryEmitSingletonAction(function, failure) || TryEmitConditionalListEffect(function),
                _ => false
            };
        }

        private bool TryEmitClosedCallbackInputs(FunctionDefinition function)
        {
            if (function.Clauses is not
                [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call call }]
                || IsWildcard(input) || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            if (call.Arguments is [var producer, Expr.Variable argument] && argument.Name == input.Name)
            {
                if (producer is Expr.Call bif && IsImmediateBif(bif))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    EmitNullaryValue(bif, 0);
                }
                else if (producer is Expr.Fun { SelfName: null, Clauses: [{ Patterns: [Erlang.Pattern.Tuple] }] } closed
                    && HasClosureInputs(closed, [input]))
                {
                    owner.EmitClosureAllocation(0, 1, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    EmitGeneralClosure(closed, heapChecked: true);
                }
                else
                    return false;

                EmitPreparedTail(call, location);

                return true;
            }

            if (call.Arguments is not [var callback, Expr.Call { Arguments: [] } initialize, Expr.Variable forwarded]
                || forwarded.Name != input.Name || !TryResolveOrdinaryCallTarget(initialize, out _))
                return false;

            Action emitCallback;
            if (callback is Expr.Fun { SelfName: null } closure && HasClosureInputs(closure, [input]))
                emitCallback = () => EmitGeneralClosure(closure, heapChecked: true, destinationTag: YRegisterTag);
            else if (callback is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                emitCallback = () => owner.EmitDeclaredFunctionReference(
                    reference,
                    entry,
                    0,
                    YRegisterTag
                );
            else
                return false;

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 1, 1);
            SaveOutgoingX(0, 1);
            emitCallback();
            var at = EmitBranchCall(initialize, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(call, 2, at);

            return true;
        }

        private bool TryEmitNestedCallbackArguments(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns:
                        [
                            Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable field] }, Erlang.Pattern.Variable value]
                        },
                            Erlang.Pattern.Variable context
                        ],
                    Body: Expr.Call call
                }
                ]
                || !DistinctBindings(key, value, context) || !IndependentVariables(
                    [field],
                    key,
                    value,
                    context
                )
                || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            bool captured = recursiveClosure?.GuardFailure is not null;
            if (captured && recursiveClosure!.CaptureCount != 1)
                return false;

            Action emit;
            if (MatchesVariables(
                call.Arguments,
                key,
                value,
                context
            ))
            {
                emit = () =>
                {
                    owner.EmitTuplePart(2, 0, 2);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitOrderedTailMoves([(0, 2), (1, 0), (2, 1)], []);
                };
            }
            else if (call.Arguments is [Expr.Tuple { Items: [Expr.Tuple pair, Expr.Variable original] }]
                && MatchesVariables(pair.Items, key, context) && original.Name == value.Name)
            {
                emit = () =>
                {
                    EmitOwnedRecordHeap(6, 3);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitTuplePart(2, 0, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 1);
                    owner.Operand(XRegisterTag, 0);
                };
            }
            else if (recursiveClosure is null && !IsWildcard(field)
                && call.Arguments is
                    [
                        Expr.Variable lookup, Expr.Fun { SelfName: null } closure,
                        Expr.List { Items: [Expr.Tuple seed], Tail: null }, Expr.Variable dictionary
                    ]
                && field.Name == lookup.Name && dictionary.Name == context.Name && MatchesVariables(seed.Items, key, value)
                && HasClosureInputs(
                    closure,
                    [key, field, value, context],
                    key,
                    value
                ))
            {
                emit = () =>
                {
                    owner.EmitClosureAllocation(7, 3, 1);
                    owner.EmitTuplePart(2, 0, 3);
                    owner.EmitTuplePart(0, 1, 0);
                    EmitGeneralClosure(
                        closure,
                        heapChecked: true,
                        destination: 4,
                        captureRegisters: new Dictionary<string, int> { [value.Name] = 0, [key.Name] = 3 }
                    );
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 0);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    owner.EmitTuplePart(2, 1, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        3
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        1
                    );
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 2);
                };
            }
            else
                return false;

            int fail = captured ? Label() : failure;
            EmitTupleArityGuard(0, 2, fail);
            owner.EmitTuplePart(0, 0, 2);
            EmitTupleArityGuard(2, 2, fail);
            emit();
            EmitPreparedTail(call, location);
            if (captured)
            {
                Mark(fail);
                EmitClosureFailureCall(1);
            }

            return true;
        }

        private bool TryEmitSingletonAction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: null }, Erlang.Pattern.Variable tail],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call { Arguments: [Expr.Variable field, Expr.Variable rest] } use,
                            Expr.Call { Arguments: [Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable suffix }] } finish]
                    }
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable other], Body: Expr.Call stop }
                ]
                || !IsEmptyListPattern(nil) || IsWildcard(other) || !MatchesVariables(stop.Arguments, other)
                || !TryReadPatternAlias(alias, out var pair, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || !DistinctBindings(pair, tail) || !IndependentVariables(tuple.Items, pair, tail)
                || tail.Name != rest.Name || tail.Name != suffix.Name || head.Name != pair.Name
                || !TryResolveOrdinaryCallTarget(use, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !TryResolveOrdinaryCallTarget(stop, out _) || field.Name == VariableScopeNames.Wildcard)
                return false;

            int index = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable variable && variable.Name == field.Name);
            if (index < 0)
                return false;

            int empty = Label();
            EmitProjectList(
                0,
                2,
                3,
                empty
            );
            EmitTupleArityGuard(2, tuple.Items.Count, failure);
            EmitProjectionTest(IsNil, 3, failure);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(2, index, 0);
            var site = EmitBranchCall(use, location);
            EmitOwnedRecordHeap(2, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                YRegisterTag,
                1,
                0
            );
            EmitProtectedProjectionTail(finish, 2, site);
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitPreparedTail(stop, location);

            return true;
        }

        private bool TryEmitConditionalListEffect(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable flag],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable spec,
                                Value: Expr.List
                                {
                                    Items: [Expr.Tuple
                                    {
                                        Items:
                                            [
                                                var pattern,
                                                Expr.List
                                            {
                                                Items: [Expr.Call
                                                {
                                                    Function: AutoImportNames.ListToTuple,
                                                    Arguments: [Expr.List { Tail: Expr.Call generator } prefix]
                                                } convert],
                                                Tail: null
                                            },
                                                var projection
                                            ]
                                    }],
                                    Tail: null
                                }
                            },
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected,
                                Value: Expr.Call { Arguments: [Expr.Literal table, Expr.Variable parameter] } query
                            },
                                Expr.Binary { Operator: ErlangOperators.AndAlso, Left: Expr.Variable gate, Right: Expr.Call effect },
                                Expr.Variable answer
                            ]
                    }
                }
                ]
                || !DistinctBindings(
                    source,
                    flag,
                    spec,
                    selected
                )
                || !TryFoldSourceConstant(pattern, out var head) || !TryFoldSourceConstant(projection, out var body)
                || !owner.ResolvesErlangBif(convert) || prefix.Items.Count == 0 || prefix.Items.Any(v => v is not Expr.Literal)
                || !MatchesVariables(generator.Arguments, source) || !TryResolveOrdinaryCallTarget(generator, out _)
                || !TryResolveOrdinaryCallTarget(query, out _) || parameter.Name != spec.Name || gate.Name != flag.Name
                || !TryResolveOrdinaryCallTarget(effect, out _) || !MatchesVariables(effect.Arguments, selected)
                || answer.Name != selected.Name)
                return false;

            int yes = Label();
            int no = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(generator, location);
            EmitOwnedRecordHeap(2 * prefix.Items.Count, 1);
            foreach (var term in prefix.Items.Cast<Expr.Literal>().Reverse())
                EmitBranchCons(() => owner.LiteralOperand(term.Value), 0, 0);

            at = EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(8, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(head);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(body);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                1
            );
            owner.EmitConstant(table.Value, 0);
            at = EmitBranchCall(query, at);
            SaveOutgoingX(0, 0);
            owner.Op(SelectValue, YRegisterTag, 1);
            owner.EmitMembershipSelectTable(invalid, [(Term.A(ErlangBooleanAtoms.False), no), (Term.A(ErlangBooleanAtoms.True), yes)]);
            Mark(yes);
            EmitFrameInitialization(1, 2);
            EmitBranchCall(effect, at);
            Mark(no);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(Term.A(ErlangErrorReasons.BadArgument));
            owner.Operand(YRegisterTag, 1);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 2);

            return true;
        }
    }
}
