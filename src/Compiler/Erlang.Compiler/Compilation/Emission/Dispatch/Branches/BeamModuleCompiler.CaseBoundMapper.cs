using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCaseBoundMapperSource(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable target, Erlang.Pattern.Variable a,
                        Erlang.Pattern.Variable b, Erlang.Pattern.Variable context], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable data] }, Value: Expr.Call read },
                            Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                { Guard: null, Patterns: [var nil], Body: var empty },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable request, Value: Expr.Tuple { Items: [Expr.Variable name, ..] } packet },
                                    Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable code] },
                                            Value: Expr.Call lookup
                                        } checkedPair,
                                    Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                            {
                                                Arguments: [Expr.Variable ownerName,
                                        Expr.Variable key, Expr.Call query]
                                            } resolve
                                        },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var expression },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable outputs, Value: Expr.Call produce },
                                    Expr.Call mapper]
                                    }
                                }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    first,
                    target,
                    a,
                    b,
                    context,
                    list,
                    data,
                    request,
                    code,
                    result,
                    state,
                    outputs
                )
                || !IndependentVariables(
                    [other, unused],
                    first,
                    target,
                    a,
                    b,
                    context,
                    list,
                    data,
                    request,
                    code,
                    result,
                    state,
                    outputs
                )
                || !MatchesVariables(read.Arguments, target) || list.Name != selector.Name || !IsEmptyListPattern(nil) || !IsNilExpression(empty)
                || !HasFixedTupleCallResult(read, 2) || name.Name != first.Name || !MatchesVariables(lookup.Arguments, request, context)
                || !MatchesVariables(query.Arguments, code) || ownerName.Name != context.Name || key.Name != first.Name
                || !MatchesVariables(
                    produce.Arguments,
                    first,
                    list,
                    state
                ) || !MatchesVariables(
                    mapper.Arguments,
                    outputs,
                    first,
                    state
                )
                || !new[] { read, lookup, query, resolve, produce, mapper }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || (expression is Expr.RecordConstruction construction ? RecordExpressions.Create(construction) : expression) is not Expr.Tuple tuple)
                return false;

            var constants = new List<Term>();
            foreach (var arg in packet.Items.Skip(1))
            {
                if (!TryFoldSourceConstant(arg, out var term))
                    return false;

                constants.Add(term);
            }

            var slots = new Dictionary<string, int> { [a.Name] = 4, [b.Name] = 3, [context.Name] = 2, [data.Name] = 0, [first.Name] = 5 };
            if (tuple.Items.Any(field => field is not Expr.Variable && !TryFoldSourceConstant(field, out _))
                || ReadCallArgumentConstructions(
                    [tuple],
                    -1,
                    slots,
                    registerValue: result.Name
                ) is not { Constructions: [var build] })
                return false;

            int more = Label();
            int invalid = Label();
            EmitFrameAllocation(5, 6);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(3, 3);
            SaveOutgoingX(2, 4);
            SaveOutgoingX(0, 5);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(read, location);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.Op(IsNil, LabelTag, more);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(Nil.Value, 0);
            owner.EmitFrameReturn(6);
            Mark(more);
            EmitOwnedRecordHeap(packet.Items.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, packet.Items.Count);
            owner.Operand(YRegisterTag, 5);
            foreach (var constant in constants)
                owner.LiteralOperand(constant);

            ReloadOutgoingY(2, 1);
            at = EmitBranchCall(lookup, at);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(query, at);
            ReloadOutgoingY(5, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(resolve, at);
            EmitOwnedRecordHeap(build.HeapWords, 1);
            owner.EmitTupleHeader(YRegisterTag, build.Operands.Length, 4);
            foreach (var operand in build.Operands)
            {
                if (operand.Literal is { } literal)
                    owner.LiteralOperand(literal);
                else
                    owner.Operand(operand.Tag, operand.Register);
            }

            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(4, 2);
            EmitRangeTrim(4, 2);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(produce, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitProtectedProjectionTail(mapper, 2, at);
            EmitBinaryDetailBadMatch(invalid, checkedPair, lookup);

            return true;
        }

        private bool TryEmitMiddleColumnMapper(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || !function.IsRecursiveListMapper
                || function.IsStrictRecursiveListMapper || !function.HasNilTerminatedMapperResult || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.List { Items: [Expr.Call map], Tail: Expr.Call { Module: null, DynamicRemote: false } recursive }
                }
                || !DistinctBindings(
                    a,
                    b,
                    item,
                    tail
                ) || !MatchesVariables(
                    map.Arguments,
                    a,
                    item,
                    b
                )
                || !TryResolveOrdinaryCallTarget(map, out _) || !MatchesVariables(
                    recursive.Arguments,
                    tail,
                    a,
                    b
                )
                || recursive.Function != function.Name || !entries.TryGetValue((function.Name, 3), out int entry))
                return false;

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(map, location);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            if (at != location)
                owner.EmitLine(location);

            owner.EmitFieldCall(3, entry);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitDigitCons(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            if (owner.HasProperListEntryFact((function.Name, 3), 0))
            {
                Mark(done);
                owner.instructions.WriteByte(Return);
            }
            else
                EmitRecursiveListMappingEnd(function, done);

            return true;
        }
    }
}
