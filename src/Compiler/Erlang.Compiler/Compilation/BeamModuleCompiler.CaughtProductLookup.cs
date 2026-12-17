using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCaughtProductLookup(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable parameters, Value: var properties },
                            Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple product },
                            Expr.Case
                            {
                                Value: Expr.Catch { Operand: Expr.Call { Arguments: [var prefix, Expr.Variable prepared] } read },
                                Clauses: [
                                { Guard: null, Patterns: [var empty], Body: Expr.Call initialize },
                                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [var head], Tail: null }], Body: var present },
                                { Guard: null, Patterns: [var fallback], Body: var other }]
                            }]
                        }
                    }]
                || !DistinctBindings(input, parameters, key) || key.Name != prepared.Name
                || !IsEmptyListPattern(empty) || !IsEffectWildcard(head) || !IsEffectWildcard(fallback)
                || !TryFoldSourceConstant(properties, out var arguments) || !TryFoldSourceConstant(prefix, out var source)
                || !TryFoldSourceConstant(present, out var result) || !TryFoldSourceConstant(other, out var defaultResult)
                || TermOrder.Compare(result, defaultResult, exact: true) != 0
                || !BindActionCall(ref read) || !BindActionCall(ref initialize)
                || !MatchesVariables(initialize.Arguments, input, parameters)
                || ReadSerialTupleFields(product, [input.Name]) is not { } fields
                || !fields.Any(field => field.Input == 0))
            {
                return false;
            }

            int handler = Label();
            int scalar = Label();
            int nonList = Label();
            // The key is constructed outside the protected region. The
            // literal table of parameters is only materialized on the nil edge.
            EmitFrameAllocation(1, 2, fields.Count + 1);
            SaveOutgoingX(0, 0);
            EmitSerialInputTuple(fields, XRegisterTag, 1);
            EnterCatch(1, handler);
            owner.EmitConstant(source, 0);
            var at = EmitBranchCall(read, location);
            EndCatch(1, handler);

            // A longer or improper cons falls through to the identical
            // fallback. Both rows are unguarded and return the same literal.
            EmitProjectionTest(IsNonemptyList, 0, scalar);
            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn(2);
            Mark(scalar);
            owner.EmitNilTest(XRegisterTag, 0, nonList);
            owner.EmitConstant(arguments, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(initialize, 2, at);
            Mark(nonList);
            owner.EmitConstant(defaultResult, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitMeasuredRecordEffects(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable record, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] } tuple,
                            Value: Expr.Variable source
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call invoke },
                            Expr.Match
                        {
                            Pattern: var discard,
                            Value: Expr.Case
                            {
                                Value: Expr.Variable status, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal expected],
                                    Body: Expr.Sequence
                                    {
                                        Items: [_, .., Expr.Call
                                        {
                                            Arguments: [Expr.Variable saved, Expr.Call
                                            {
                                                DynamicRemote: false,
                                                Function: AutoImportNames.ByteSize or AutoImportNames.BitSize or AutoImportNames.Length
                                            } size]
                                        } commit]
                                    } actions
                                },
                                { Guard: null, Patterns: [var unused], Body: var ignored }]
                            }
                        },
                            Expr.Variable returned]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable invalid, var extra],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom outer },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Variable actual] }]
                    }
                }]
                || owner.ReadRecordTest(guard) is not (Expr.Variable tested, var guardedTag, var arity)
                || !tag.Equals(guardedTag) || arity != tuple.Items.Count || arity >= FirstReservedXRegister
                || source.Name != record.Name || tested.Name != record.Name || saved.Name != record.Name
                || !IsEffectWildcard(discard) || !IsEffectWildcard(unused) || !TryFoldSourceConstant(ignored, out _)
                || status.Name != result.Name || returned.Name != result.Name
                || invalid.Name != actual.Name || IsWildcard(invalid)
                || extra is not (Erlang.Pattern.Any or Erlang.Pattern.Variable)
                || extra is Erlang.Pattern.Variable other && other.Name == invalid.Name
                || !IndependentVariables(
                    tuple.Items.Skip(1),
                    record,
                    data,
                    result
                )
                || !BindActionCall(ref invoke) || !BindActionCall(ref commit)
                || !MatchesVariables(size.Arguments, data) || !owner.ResolvesErlangBif(size))
            {
                return false;
            }

            var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([record, data, result, .. fields]) || !MatchesVariables(invoke.Arguments, [.. fields, data]))
            {
                return false;
            }

            var before = new List<Expr.Call>();
            foreach (var effect in actions.Items.SkipLast(1))
            {
                if (effect is not Expr.Call call || !MatchesVariables(call.Arguments, record) || !BindActionCall(ref call))
                {
                    return false;
                }
                before.Add(call);
            }

            int finish = Label();
            int failure = Label();
            // Failure is outside the frame. Its input has not been projected.
            EmitDetailRecordTest(
                0,
                arity,
                tag,
                failure
            );
            EmitBranchFrame(2, 1);
            for (int index = 0; index < fields.Length; index++)
            {
                // Once X0 holds the first field, further reads use the saved
                // record. No field needs to live across the call.
                owner.EmitTuplePart(
                    index == 0 ? 0 : 2,
                    index + 1,
                    index,
                    index == 0 ? XRegisterTag : YRegisterTag
                );
            }
            ReloadOutgoingY(1, fields.Length);
            var at = EmitBranchCall(invoke, location);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, finish);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            foreach (var effect in before)
            {
                ReloadOutgoingY(2, 0);
                at = EmitBranchCall(effect, at);
            }

            // Success of the first call does not imply a binary or list
            // argument. Keep the ordinary raising measurement on this edge.
            owner.EmitCallLine(size, at);
            owner.GcArithmetic(
                GcBifOne,
                size.Function,
                0,
                1,
                (YRegisterTag, 1, 0)
            );
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(1, 3);
            EmitBranchCall(commit, CallLocation(size, at));
            Mark(finish);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(3);

            Mark(failure);
            EmitOwnedRecordHeap(6, 1);
            EmitWrappingPair(inner, 0);
            EmitWrappingPair(outer, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
