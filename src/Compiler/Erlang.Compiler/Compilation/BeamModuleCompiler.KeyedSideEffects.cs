using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedEffectRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || function.Arity != 1 || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Call effect, Right: Expr.Literal pass },
                            Right: Expr.Call
                            {
                                Arguments: [Expr.Binary
                                { Operator: ErlangOperators.Append, Left: Expr.Literal prefix, Right: Expr.Variable item } append]
                            } reject
                        },
                            Expr.Call { Module: null, DynamicRemote: false } again]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call failure }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(head, rest) || item.Name != head.Name
                || !MatchesVariables(effect.Arguments, head) || !MatchesVariables(again.Arguments, rest)
                || again.Function != function.Name || !BindColumnCall(ref effect) || !BindColumnCall(ref reject)
                || !NeverReturns(reject, []))
            {
                return false;
            }

            int end = Label();
            int failed = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(effect, location);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(pass.Value);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 1, 2);
            Mark(failed);
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(prefix.Value, 0);
            var next = EmitBranchCall(FoldAppendCall(append), at);
            EmitProtectedProjectionTail(reject, 0, next);
            owner.EmitMappingEnd(end, Label(), CallLocation(failure, location));

            return true;
        }

        // Guards branch on failure (including badmap), whereas is_map_key/2
        // outside a guard must raise. A successful lookup dominates both the
        // map_get and any following associative updates.
        private void EmitKeyedColumnBif(
            string function,
            Atom key,
            int failure,
            int tag = XRegisterTag
        )
        {
            owner.Op(BifTwo, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, function, 2));
            owner.LiteralOperand(key);
            if (function == AutoImportNames.MapGet)
            {
                owner.EmitTypedRegister(0, MapTypeBits, registerTag: tag);
            }
            else
            {
                owner.Operand(tag, 0);
            }
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitKeyedSideEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Arity != 1
                || function.Clauses.Count < 2 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable updated, Value: Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Call
                                    {
                                        Function: AutoImportNames.IsMapKey, DynamicRemote: false,
                                        Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable checkedMap]
                                    } test,
                                    Right: Expr.Call
                                    {
                                        Module: ListModuleNames.Module, Function: ListModuleNames.All, DynamicRemote: false,
                                        Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } predicate,
                                            Expr.Call
                                        {
                                            DynamicRemote: false,
                                            Arguments: [Expr.Literal { Value: Atom query }, Expr.Variable values]
                                        } read]
                                    } all
                                },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: "true" } }],
                                    Body: Expr.Map
                                    {
                                        Base: Expr.Variable left, Fields: [
                                        { Exact: false, Key: Expr.Literal { Value: Atom field }, Value: var replacement }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: "false" } }], Body: Expr.Variable right }]
                            }
                        },
                        Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Module: MapModuleNames.Module, Function: MapModuleNames.Get, DynamicRemote: false,
                                Arguments: [Expr.Literal { Value: Atom selector }, Expr.Variable state, Expr.Literal missing]
                            },
                            Clauses: [_, _, ..,
                            {
                                Guard: null, Patterns: [var any],
                                Body: Expr.Tuple { Items: [Expr.Literal fallbackTag, Expr.Variable fallbackMap] }
                            }]
                        } choice
                    ]
                    }
                }
                || !DistinctBindings(input, updated) || !IsWildcard(any) || !owner.ResolvesErlangBif(test)
                || !owner.CoreMapCallsEnabled || !ReadsMapGet(read)
                || !HasNoLiveCaptures(predicate, [input]) || !key.Equals(query)
                || input.Name != checkedMap.Name || input.Name != values.Name || input.Name != left.Name || input.Name != right.Name
                || state.Name != updated.Name || fallbackMap.Name != updated.Name
                || !TryFoldSourceConstant(replacement, out var flag))
            {
                return false;
            }

            var arms = new Dictionary<Atom, (Term Tag, Atom? Field, Term? Value)>();
            foreach (var branch in choice.Clauses.SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom expected }],
                        Body: Expr.Tuple { Items: [Expr.Literal tag, var result] }
                    }
                    || expected.Equals(missing.Value) || arms.ContainsKey(expected))
                {
                    return false;
                }

                if (result is Expr.Variable same && same.Name == updated.Name)
                {
                    arms.Add(expected, (tag.Value, null, null));
                }
                else if (result is Expr.Map
                {
                    Base: Expr.Variable source, Fields: [
                        { Exact: false, Key: Expr.Literal { Value: Atom property }, Value: var expression }]
                }
                    && source.Name == updated.Name && TryFoldSourceConstant(expression, out var constant))
                {
                    arms.Add(expected, (tag.Value, property, constant));
                }
                else
                {
                    return false;
                }
            }

            var effects = new List<(Atom Key, Action Emit)>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Patterns: [Erlang.Pattern.Variable argument],
                        Guard: Expr.Call
                        {
                            Function: AutoImportNames.IsMapKey, DynamicRemote: false,
                            Arguments: [Expr.Literal { Value: Atom option }, Expr.Variable map]
                        } guard
                    }
                    || IsWildcard(argument) || map.Name != argument.Name || !owner.ResolvesErlangBif(guard)
                    || PlanKeyedSideEffect(clause.Body, argument, option) is not { } emit)
                {
                    return false;
                }

                effects.Add((option, emit));
            }

            foreach (var effect in effects)
            {
                int skip = Label();
                EmitKeyedColumnBif(AutoImportNames.IsMapKey, effect.Key, skip);
                owner.EmitAtomTest(1, "true", skip);
                effect.Emit();
                Mark(skip);
            }

            int keep = Label();
            int join = Label();
            int fallback = Label();
            owner.EmitCallLine(test, location);
            EmitKeyedColumnBif(AutoImportNames.IsMapKey, key, 0);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitAtomTest(1, "true", keep);
            EmitGeneralClosure(predicate);
            var at = CallLocation(test, location);
            owner.EmitCallLine(read, at);
            EmitKeyedColumnBif(
                AutoImportNames.MapGet,
                key,
                0,
                YRegisterTag
            );
            EmitBranchCall(all, CallLocation(read, at));
            owner.EmitAtomTest(0, "true", keep);
            EmitColumnWrite(
                YRegisterTag,
                0,
                0,
                (field, () => owner.LiteralOperand(flag))
            );
            JumpTo(join);
            Mark(keep);
            ReloadOutgoingY(0, 0);
            Mark(join);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                fallback,
                (selector, XRegisterTag, 1)
            );
            var table = arms.Keys.OrderBy(atom => atom, MapKeyOrder).Select(atom => (Key: atom, Target: Label())).ToArray();
            owner.EmitMembershipSelect(1, fallback, table.Select(row => ((Term)row.Key, row.Target)));
            foreach (var row in table.Reverse())
            {
                Mark(row.Target);
                var arm = arms[row.Key];
                if (arm.Field is { } property)
                {
                    EmitColumnWrite(
                        XRegisterTag,
                        0,
                        1,
                        (property, () => owner.LiteralOperand(arm.Value!))
                    );
                }

                EmitProjectedReturn(arm.Tag, 1);
            }
            Mark(fallback);
            EmitProjectedReturn(fallbackTag.Value, 1);

            return true;
        }

        private Action? PlanKeyedSideEffect(Expr body, Erlang.Pattern.Variable argument, Atom key)
        {
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Call { Arguments: [var argumentValue] } effect,
                Expr.Call { Arguments: [Expr.Literal result] } finish]
                }
                && BindColumnCall(ref effect) && TryResolveOrdinaryCallTarget(finish, out var module, allowControlTransfer: true))
            {
                finish = finish with
                {
                    Module = module
                };
                Func<BeamSourceLocation> prepare;
                if (TryFoldSourceConstant(argumentValue, out var literal))
                {
                    prepare = () =>
                    {
                        owner.EmitConstant(literal, 0);

                        return location;
                    };
                }
                else if (argumentValue is Expr.Call { Arguments: [Expr.Call { Arguments.Count: 0 } read, var suffix] } transform
                    && TryFoldSourceConstant(suffix, out var constant) && BindColumnCall(ref read) && BindColumnCall(ref transform))
                {
                    prepare = () =>
                    {
                        var at = EmitBranchCall(read, location);
                        owner.EmitConstant(constant, 1);

                        return EmitBranchCall(transform, at);
                    };
                }
                else
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(0, 0);
                    var at = EmitBranchCall(effect, prepare());
                    owner.EmitConstant(result.Value, 0);
                    EmitProtectedProjectionTail(finish, 0, at);
                };
            }

            Expr.Call? process = null;
            Expr.Call? lookup = null;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Call
                    {
                        Arguments: [
                    Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.MapGet,
                            Arguments: [Expr.Literal { Value: Atom field }, Expr.Variable map]
                        } get]
                    } scan, var next]
                }
                && owner.ResolvesErlangBif(get) && key.Equals(field) && map.Name == argument.Name && BindColumnCall(ref scan))
            {
                process = scan;
                lookup = get;
                body = next;
            }

            if (body is not Expr.Call
                {
                    Arguments: [
                Expr.Call { Arguments: [Expr.Literal { Value: Atom flag }, Expr.Variable current] } transformState]
                } tail
                || !flag.Equals(key) || current.Name != argument.Name || !BindColumnCall(ref transformState) || !BindColumnCall(ref tail))
            {
                return null;
            }

            return () =>
            {
                var at = location;
                if (process is not null && lookup is not null)
                {
                    owner.EmitCallLine(lookup, at);
                    EmitKeyedColumnBif(AutoImportNames.MapGet, key, 0);
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(0, 0);
                    owner.MoveToX0(XRegisterTag, 1);
                    at = EmitBranchCall(process, CallLocation(lookup, at));
                    ReloadOutgoingY(0, 1);
                    EmitRangeTrim(1, 0);
                }
                else
                {
                    EmitFrameAllocation(1, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                owner.EmitConstant(key, 0);
                at = EmitBranchCall(transformState, at);
                EmitProtectedProjectionTail(tail, 0, at);
            };
        }
    }
}
