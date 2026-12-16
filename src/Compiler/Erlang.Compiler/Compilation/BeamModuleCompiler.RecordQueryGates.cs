using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecordQueryGate(
            Expr.Call Call,
            Expr.RecordAccess Field,
            Term Key,
            Term Value,
            bool StopOnEqual,
            string? Binding
        );

        private bool TryEmitRecordQueryGates(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.RecordAccess { Value: Expr.Variable source } selector, Clauses: [
                            {
                                Guard: null, Patterns: [var pattern], Body: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [var firstKey, Expr.RecordAccess data] } first, Clauses: [
                                    { Guard: null, Patterns: [Erlang.Pattern.Tuple ignored], Body: var reply },
                                    { Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: var body }]
                                } initial
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Tuple
                                {
                                    Items: [
                                Expr.Literal { Value: Atom tag }, Expr.RecordAccess returned]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(input) || source.Name != input.Name || !IndependentVariables([fallback], input)
                || !SameRecord(data, selector) || !SameField(data, returned) || !HasDiscardedTupleFields(ignored, input.Name)
                || !IsRecordReply(reply, tag, data) || ReadClosedTuplePatternLiteral(pattern) is not { } expected
                || sentinel.Value is TupleTerm || !TryResolveOrdinaryCallTarget(first, out _) || !TryFoldSourceConstant(firstKey, out var key))
                return false;

            var gates = new List<RecordQueryGate>();
            var names = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            while (body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [var id, Expr.RecordAccess field] } query,
                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal literal], Body: var yes },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable alternative], Body: var no }]
                })
            {
                bool stop = IsRecordReply(yes, tag, data);
                if (!stop && !IsRecordReply(no, tag, data) || !SameRecord(field, data) || !TryResolveOrdinaryCallTarget(query, out _)
                    || !TryFoldSourceConstant(id, out var constant) || !IsWildcard(alternative) && !names.Add(alternative.Name))
                    return false;

                gates.Add(new(
                    query,
                    field,
                    constant,
                    literal.Value,
                    stop,
                    stop ? alternative.Name : null
                ));
                body = stop ? no : yes;
            }

            if (body is not Expr.Call { Arguments: [Expr.Variable receiver, Expr.Variable extra] } invoke
                || receiver.Name != input.Name || extra.Name == input.Name || extra.Name == VariableScopeNames.Wildcard
                || !gates.Any(step => step.Binding == extra.Name) || !TryResolveOrdinaryCallTarget(invoke, out _))
                return false;

            int scalar = Label();
            int done = Label();
            int unchanged = Label();
            int invalid = Label();
            int badRecord = Label();
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                0,
                Term.A(selector.Name),
                selector.Arity
            );
            owner.EmitTuplePart(0, selector.Index, 1);
            owner.Op(ExactEqualTest, LabelTag, unchanged);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(0, data.Index, 1);
            owner.EmitConstant(key, 0);
            var at = EmitBranchCall(first, location);
            EmitProjectionTest(IsTuple, 0, scalar);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, ignored.Items.Count);
            Reply(true);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel.Value);
            foreach (var gate in gates)
            {
                owner.EmitTuplePart(
                    1,
                    gate.Field.Index,
                    1,
                    YRegisterTag
                );
                owner.EmitConstant(gate.Key, 0);
                at = EmitBranchCall(gate.Call, at);
                if (gate.Binding == extra.Name)
                    SaveOutgoingX(0, 0);

                owner.Op(gate.StopOnEqual ? ExactNotEqualTest : ExactEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(gate.Value);
            }

            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(invoke, 2, at);
            Mark(done);
            Reply(true);
            Mark(unchanged);
            Reply(false);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(initial));
            EmitCheckedResultRecordFailure(badRecord, new BeamSourceLocation(selector.PreprocessorFile ?? location.File, selector.SourceLine));

            return true;

            void Reply(bool stored)
            {
                EmitOwnedRecordHeap(3, stored ? 0 : 1);
                owner.EmitTuplePart(
                    stored ? 1 : 0,
                    data.Index,
                    0,
                    stored ? YRegisterTag : XRegisterTag
                );
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
                if (stored)
                    owner.EmitFrameReturn(2);
                else
                    owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitProjectedTupleRelay(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable value, Value: Expr.Call
                                {
                                    Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable x } field, ..]
                                } resolve
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Call read }, Expr.Call exit]
                        }
                    }]
                || !DistinctBindings(input, context, value) || input.Name != x.Name || !IndependentVariables(
                    tuple.Items,
                    input,
                    context,
                    value
                )
                || tuple.Items.Any(IsWildcard) || resolve.Arguments.Count >= FirstReservedXRegister || exit.Arguments.Count >= FirstReservedXRegister
                || resolve.Arguments.Any(arg => arg is not Expr.RecordAccess member || !SameRecord(member, field))
                || !MatchesVariables(read.Arguments, value) || !HasFixedTupleCallResult(read, tuple.Items.Count)
                || !MatchesVariables(exit.Arguments, [value, input, context, .. tuple.Items.Cast<Erlang.Pattern.Variable>()])
                || !new[] { resolve, read, exit }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasDominatingRecordRead(function, 0, field))
                return false;

            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            for (int i = 0; i < resolve.Arguments.Count; i++)
                owner.EmitTuplePart(
                    i == 0 ? 0 : 2,
                    ((Expr.RecordAccess)resolve.Arguments[i]).Index,
                    i,
                    i == 0 ? XRegisterTag : YRegisterTag
                );

            var at = EmitBranchCall(resolve, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(read, at);
            for (int i = 0; i < tuple.Items.Count; i++)
                owner.EmitTuplePart(0, i, i + 3);

            owner.EmitOrderedTailMoves([], [], [(0, 0), (1, 2), (2, 1)]);
            EmitProtectedProjectionTail(exit, 3, at);

            return true;
        }

        private bool TryEmitOptionalCaughtField(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.Variable item]
                            }], Body: Expr.Case
                            {
                                Value: Expr.Catch
                                {
                                    Operand: Expr.Call
                                    {
                                        Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable source } field]
                                    } query
                                }, Clauses: [
                                {
                                    Guard: var guard, Patterns: [Erlang.Pattern.Variable data], Body: Expr.Tuple
                                    {
                                        Items: [
                                Expr.Variable first, Expr.List
                                        {
                                            Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable kept] }],
                                            Tail: null
                                        }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable unused], Body: Expr.Tuple
                                    {
                                        Items: [
                                Expr.Variable second, var none]
                                    }
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Tuple { Items: [var initial, var missing] } }]
                    }
                }]
                || !DistinctBindings(input, item, data) || !IndependentVariables([unused], input, item) || !IndependentVariables([other], input)
                || !MatchesVariables(read.Arguments, input) || source.Name != item.Name
                || !IsUnaryEntryTest(guard, AutoImportNames.IsList, data) || first.Name != item.Name || second.Name != item.Name || kept.Name != data.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(query, out _)
                || !TryFoldSourceConstant(none, out var absent) || !TryFoldSourceConstant(missing, out var fallback)
                || !TryFoldSourceConstant(initial is Expr.RecordConstruction record ? RecordExpressions.Create(record) : initial, out var value))
                return false;

            int handler = Label();
            int defaulted = Label();
            int rejected = Label();
            int bad = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(read, location);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                rejected
            );
            SaveRequestField(0, 1, 0);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            owner.EmitTuplePart(
                0,
                field.Index,
                0,
                YRegisterTag
            );
            EmitBranchCall(query, at);
            Mark(handler);
            owner.Op(CatchEnd, YRegisterTag, 1);
            EmitProjectionTest(IsList, 0, defaulted);
            EmitOwnedRecordHeap(6 + ConsHeapWords, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            EmitWindowSingleton(XRegisterTag, 0, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(2);
            Mark(defaulted);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(absent);
            owner.EmitFrameReturn(2);
            Mark(rejected);
            owner.EmitConstant(Term.Tuple(value, fallback), 0);
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (field.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(field.PreprocessorFile ?? location.File, field.SourceLine));

            owner.Op(BadRecord, YRegisterTag, 0);

            return true;
        }
    }
}
