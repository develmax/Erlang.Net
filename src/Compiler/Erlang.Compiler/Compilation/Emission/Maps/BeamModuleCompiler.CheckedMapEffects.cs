using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedAssociation(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern
                    {
                        Left: MapPattern
                        {
                            Fields: [
                            { Key: Expr.Literal { Value: Atom field }, Value: Erlang.Pattern.Variable prior }]
                        },
                        Right: Erlang.Pattern.Variable source
                    }, Erlang.Pattern.Variable value],
                    Body: Expr.Map
                    {
                        Base: Expr.Variable original, Fields: [
                            {
                                Exact: false, Key: Expr.Literal outer, Value: Expr.Map
                                {
                                    Base: Expr.Variable nested, Fields: [
                                    { Exact: false, Key: Expr.Literal inner, Value: var payload }]
                                } update
                            }]
                    }
                }]
                || recursiveClosure is not null || !CanUseEntryTypeFacts()
                || !DistinctBindings(source, prior, value) || original.Name != source.Name || nested.Name != prior.Name)
            {
                return false;
            }

            var keys = new List<Term>();
            while (payload is Expr.Map { Base: null, Fields: [{ Exact: false, Key: Expr.Literal key, Value: var rest }] })
            {
                keys.Add(key.Value);
                payload = rest;
            }
            if (payload is not Expr.Variable input || input.Name != value.Name)
            {
                return false;
            }

            int error = Label();
            EmitMapTest(0, failure);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (field, XRegisterTag, 2)
            );
            foreach (var nestedKey in keys.AsEnumerable().Reverse())
            {
                Associate(
                    null,
                    nestedKey,
                    1,
                    3
                );
            }
            EmitMapTest(2, error);
            Associate(
                2,
                inner.Value,
                1,
                3
            );
            Associate(
                0,
                outer.Value,
                0,
                2
            );
            owner.instructions.WriteByte(Return);
            Mark(error);
            EmitBadMapTuple(2);
            owner.EmitLine(new BeamSourceLocation(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.Error, 1));

            return true;

            void Associate(
                int? register,
                Term key,
                int target,
                int live
            )
            {
                EmitMapInstruction(
                    false,
                    0,
                    register,
                    live,
                    1,
                    target
                );
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 1);
            }
        }

        private bool HasMandatoryLiteralReturn(Expr.Call call, Term expected)
        {
            if (call is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var local)
                || owner.IsDeclaredNative((local.Name, local.Arity)) || local.Clauses.Count == 0)
            {
                return false;
            }

            return local.Clauses.All(row =>
            {
                Expr result = row.Body is Expr.Sequence { Items: [.., var last] } ? last : row.Body;

                return result is Expr.Match { Pattern: Erlang.Pattern.Literal literal } && literal.Value.Equals(expected)
                    || AttributeLiteral.TryNormalizeConstant(result, out var value) && value.Equals(expected);
            });
        }

        private bool TryEmitCheckedEffectPrefix(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal key, Erlang.Pattern.Variable state],
                        Body: Expr.Sequence
                        {
                            Items: [.., Expr.Match
                            {
                                Pattern: Erlang.Pattern.Literal expected,
                                Value: Expr.Call check
                            }, var returned]
                        } sequence
                    }]
                || IsWildcard(state) || !MatchesVariables(check.Arguments, state)
                || !HasMandatoryLiteralReturn(check, expected.Value)
                || !AttributeLiteral.TryNormalizeConstant(returned, out var value)
                || sequence.Items.Count < 3 || sequence.Items.SkipLast(2).Any(expr =>
                    expr is not Expr.Call { Arguments.Count: 0 } invoke || !TryResolveOrdinaryCallTarget(invoke, out _)))
            {
                return false;
            }

            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key.Value);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = location;
            foreach (var effect in sequence.Items.SkipLast(2).Cast<Expr.Call>())
            {
                at = EmitBranchCall(effect, at);
            }
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(check, at);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private Action? PlanMatchedTupleEffect(Clause clause, bool selected)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable key,
                    Erlang.Pattern.Variable carried, var last], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Tuple tuple, Expr.Variable saved] } effect,
                        Expr.Tuple { Items: [Expr.Variable returned, var result] }]
                    }
                }
                || !IndependentVariables([ignored], key, carried) || !DistinctBindings(key, carried)
                || saved.Name != carried.Name || returned.Name != carried.Name || !TryResolveOrdinaryCallTarget(effect, out _)
                || !tuple.Items.OfType<Expr.Variable>().Any()
                || tuple.Items.Any(field => field is not Expr.Literal && (field is not Expr.Variable input || input.Name != key.Name)))
            {
                return null;
            }

            Expr.Call? compute = null;
            if (selected)
            {
                if (result is not Expr.Call call || !TryResolveOrdinaryCallTarget(call, out _)
                    || call.Arguments.Any(argument => argument is not Expr.Literal))
                {
                    return null;
                }
                compute = call;
            }
            else if (last is not Erlang.Pattern.Variable previous || !IndependentVariables(
                [ignored],
                key,
                carried,
                previous
            )
                || IsWildcard(previous) || result is not Expr.Variable equal || equal.Name != previous.Name)
            {
                return null;
            }

            return () =>
            {
                int frame = selected ? 1 : 2;
                EmitFrameAllocation(frame + 2, frame, tuple.Items.Count + 1);
                if (!selected)
                {
                    SaveOutgoingX(3, 0);
                }
                SaveOutgoingX(2, frame - 1);
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
                foreach (var field in tuple.Items)
                {
                    if (field is Expr.Literal literal)
                    {
                        owner.LiteralOperand(literal.Value);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 1);
                    }
                }
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                var at = EmitBranchCall(effect, location);
                if (compute is not null)
                {
                    for (int i = compute.Arguments.Count - 1; i >= 0; --i)
                    {
                        owner.EmitConstant(((Expr.Literal)compute.Arguments[i]).Value, i);
                    }
                    EmitBranchCall(compute, at);
                }
                EmitOwnedRecordHeap(3, selected ? 1 : 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, frame - 1);
                owner.Operand(selected ? XRegisterTag : YRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            };
        }

        private bool TryEmitMatchedTupleEffects(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                {
                    Patterns: [_, Erlang.Pattern.Variable key, _,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable bound] }]
                } first, var other]
                || key.Name != bound.Name || PlanMatchedTupleEffect(first, true) is not { } equal
                || PlanMatchedTupleEffect(other, false) is not { } fallback)
            {
                return false;
            }

            int miss = Label();
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                3,
                tag,
                2
            );
            owner.EmitTuplePart(3, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            equal();
            Mark(miss);
            fallback();

            return true;
        }
    }
}
