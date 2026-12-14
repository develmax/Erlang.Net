using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A complete, guard-free row matrix can be erased when every row
        // simply wraps the same incoming register. Restrict the decision
        // columns to structural patterns with no evaluated expressions.
        private bool TryEmitCommonProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses.Count < 2
                || function.Clauses[^1] is not
                {
                    Body: Expr.Tuple
                    {
                        Items: [
                    Expr.Literal { Value: Atom tag }, Expr.Variable last]
                    }
                } final
                || !IndependentVariables(final.Patterns))
            {
                return false;
            }

            int column = Array.FindIndex(final.Patterns.ToArray(), p =>
                p is Erlang.Pattern.Variable variable && !IsWildcard(variable) && variable.Name == last.Name);
            if (column < 0)
            {
                return false;
            }

            foreach (var clause in function.Clauses)
            {
                if (clause.Guard is not null || clause.Patterns[column] is not Erlang.Pattern.Variable value
                    || IsWildcard(value) || clause.Body is not Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable result] }
                    || !tag.Equals(marker.Value) || value.Name != result.Name || !clause.Patterns.All(Structural))
                {
                    return false;
                }
            }

            EmitOwnedRecordHeap(3, column + 1);
            EmitWrappingPair(tag, column);
            owner.instructions.WriteByte(Return);

            return true;

            static bool Structural(Erlang.Pattern item) => item switch
            {
                Erlang.Pattern.Variable or Erlang.Pattern.Literal => true,
                Erlang.Pattern.Tuple tuple => tuple.Items.All(Structural),
                _ => false
            };
        }

        // Move a catch past concatenations only when every left operand
        // is a proper list. A remote callback may still throw, so the catch
        // remains live around that call, including an exception after entry.
        private bool TryEmitProtectedAppendArguments(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                        Body: Expr.Catch
                        {
                            Operand: Expr.Call
                            {
                                Arguments: [
                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable body,
                                        Right: Expr.Literal suffix
                                    } inner
                                } outer,
                        Expr.Variable saved]
                            } call
                        }
                    }]
                || !DistinctBindings(input, context) || input.Name != body.Name || context.Name != saved.Name
                || !ProvesProperListAppendSuffix(prefix.Value) || !TryResolveOrdinaryCallTarget(call, out var module)
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (_, site) =>
                    TryFoldSourceConstant(site.Arguments[0], out var value) && ProvesProperListAppendSuffix(value)
                ))
            {
                return false;
            }

            int handler = Label();
            EmitFrameAllocation(function.Arity, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(1, 0);
            owner.EmitConstant(suffix.Value, 1);
            var previous = location;
            owner.EmitArithmeticLine(inner.SourceLine, ref previous);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix.Value, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref previous);
            EmitAppend();
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(call with
            {
                Module = module
            }, previous);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            return true;
        }

        // A single discriminating row can branch before allocating either
        // frame. The message is dead once the fallback argument list exists.
        private bool TryEmitStateEffectBranches(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable state], Body: Expr.Sequence
                    {
                        Items: [var effect, Expr.Tuple { Items: [.., Expr.Variable returned] and var output }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable message, Erlang.Pattern.Variable other],
                    Body: var defaultBody
                }]
                || IsWildcard(state) || returned.Name != state.Name || !DistinctBindings(message, other)
                || ReadCallbackAction(
                    defaultBody,
                    other,
                    [message],
                    null,
                    true
                ) is not
                {
                    InnerCount: 0, FailureCount: 0, EmitFailures: null
                } fallback)
            {
                return false;
            }

            var prefix = new List<Term>();
            foreach (var item in output.SkipLast(1))
            {
                if (!TryFoldSourceConstant(item, out var value))
                {
                    return false;
                }
                prefix.Add(value);
            }

            int alternate;
            if (pattern is Erlang.Pattern.Literal literal && effect is Expr.Catch { Operand: Expr.Call cleanup }
                && ReadEntryCall(cleanup, []) is { } action)
            {
                // The catch value is discarded. Both exits join directly,
                // without building a caught exception or a stack trace.
                int handler = Label();
                int done = Label();
                alternate = Label();
                EmitColumnComparison(0, literal.Value, alternate);
                EmitFrameAllocation(function.Arity, 2);
                SaveOutgoingX(1, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, handler);
                EmitEntryCall(action);
                owner.Op(TryEnd, YRegisterTag, 1);
                JumpTo(done);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, 1);
                Mark(done);
                Result(2);
            }
            else if (ReadEventRecord(pattern) is { Alias: null } tuple && tuple.Fields.Count > 0
                && tuple.Fields.Count + 1 == tuple.Count && !tuple.Fields.ContainsKey(state.Name)
                && effect is Expr.Call invoke && invoke.Arguments.Count == tuple.Fields.Count
                && TryResolveOrdinaryCallTarget(invoke, out var module))
            {
                // Read the source fields in tuple order. The final projection
                // can reuse X0. Resolve the resulting register permutation once.
                var moves = new List<(int Destination, int Source)>();
                var seen = new HashSet<int>();
                for (int i = 0; i < invoke.Arguments.Count; i++)
                {
                    if (invoke.Arguments[i] is not Expr.Variable arg || !tuple.Fields.TryGetValue(arg.Name, out int field)
                        || !seen.Add(field))
                    {
                        return false;
                    }
                    int source = field % tuple.Fields.Count;
                    if (source != i)
                    {
                        moves.Add((i, source));
                    }
                }

                alternate = Label();
                EmitDetailRecordTest(
                    0,
                    tuple.Count,
                    tuple.Tag,
                    alternate
                );
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(1, 0);
                for (int i = 1; i < tuple.Count; i++)
                {
                    owner.EmitTuplePart(0, i, i % tuple.Fields.Count);
                }
                owner.EmitOrderedTailMoves(moves, []);
                EmitBranchCall(invoke with
                {
                    Module = module
                }, location);
                Result(1);
            }
            else
            {
                return false;
            }

            Mark(alternate);
            fallback.Emit(0, 0);

            return true;

            void Result(int slots)
            {
                if (prefix is [var tag])
                {
                    EmitSavedStateResult(tag, slots, 0);

                    return;
                }

                EmitOwnedRecordHeap(output.Count + 1, 0);
                owner.EmitTupleHeader(XRegisterTag, output.Count);
                foreach (var constant in prefix)
                {
                    owner.LiteralOperand(constant);
                }
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
