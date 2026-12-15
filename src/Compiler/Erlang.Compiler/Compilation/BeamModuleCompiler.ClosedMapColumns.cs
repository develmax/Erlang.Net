using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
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

            if (path.Count == 0 || current.Fields.Count != 2
                || current.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Literal) is not
                { Key: Expr.Literal { Value: Atom tagKey }, Value: Erlang.Pattern.Literal tag }
                || current.Fields.FirstOrDefault(field => field.Value is Erlang.Pattern.Variable) is not
                { Key: Expr.Literal { Value: Atom keyName }, Value: Erlang.Pattern.Variable value }
                || tested.Name != value.Name || !IndependentVariables([context], map, value) || !DistinctBindings(map, value)
                || tagKey.Equals(keyName))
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

            EmitMapTypeTest(source, fallback);
            EmitKnownMapFields(
                XRegisterTag,
                source,
                fallback,
                (tagKey, XRegisterTag, 2),
                (keyName, XRegisterTag, 1)
            );
            EmitColumnComparison(2, tag.Value, fallback);
            EmitColumnComparison(
                1,
                except.Value,
                fallback,
                ExactNotEqualTest
            );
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

        private bool TryEmitClosedMapColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (!function.IsInlineFailure && (TryEmitMapPrefixChoice(function, failure) || TryEmitGuardedMapPath(function)))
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
