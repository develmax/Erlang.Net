using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SizedConversion(
            Expr.Call Bytes,
            Expr.Call BinaryResult,
            Expr.Call List,
            Expr.Call ListResult
        );

        private SizedConversion? ReadSizedConversion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsBinary } binary, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.IntegerToList,
                        Arguments: [Expr.Call { Function: AutoImportNames.ByteSize } bytes]
                    } first
                },
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsList } list, Patterns: [Erlang.Pattern.Variable value],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.IntegerToList,
                        Arguments: [Expr.Call { Function: AutoImportNames.IolistSize } size]
                    } second
                }]
                || IsWildcard(input) || IsWildcard(value) || !MatchesVariables(binary.Arguments, input) || !MatchesVariables(bytes.Arguments, input)
                || !MatchesVariables(list.Arguments, value) || !MatchesVariables(size.Arguments, value)
                || new[] { binary, list, bytes, size, first, second }.Any(call => !owner.ResolvesErlangBif(call))
                || owner.IsDeclaredNative((function.Name, 1)))
            {
                return null;
            }

            return new(
                bytes,
                first with { Module = ErlangModuleNames.Module },
                size with { Module = ErlangModuleNames.Module },
                second with { Module = ErlangModuleNames.Module }
            );
        }

        private sealed record FreshUpdateEdge(Expr.RecordUpdate Record, Term? Constant, Expr.Call Tail);

        private sealed record SizedUpdatePlan(
            FreshUpdateEdge NilEdge,
            FreshUpdateEdge BinaryEdge,
            FreshUpdateEdge FunEdge,
            Integer Arity,
            Expr.Call Measure,
            Expr.RecordUpdate Combined
        );

        private SizedUpdatePlan? ReadSizedUpdate(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 4)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context, Erlang.Pattern.Variable data, var empty],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selected, Clauses: [
                        { Guard: null, Patterns: [var nil], Body: var first },
                        {
                            Guard: null, Patterns: [BitPattern { Segments.Count: 0 } or Erlang.Pattern.Literal { Value: BitString { BitLength: 0 } }],
                            Body: var second
                        },
                        {
                            Guard: Expr.Call
                            {
                                Function: AutoImportNames.IsFunction, Arguments: [
                                Expr.Variable tested, Expr.Literal { Value: Integer arity }]
                            } test,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable state] }],
                            Body: var third
                        },
                        {
                            Guard: null, Patterns: [var other], Body: Expr.RecordUpdate
                            {
                                Value: Expr.Variable source, Fields: [
                                { Index: var a, Value: Expr.Call { Module: null, DynamicRemote: false } measure },
                                { Index: var b, Value: Expr.Variable kind }]
                            } combined
                        }]
                    }
                },
                { Guard: null, Patterns: [_, _, _, Erlang.Pattern.Variable saved], Body: Expr.Variable unchanged } pass]
                || !HasUnconditionalParameters(pass) || IsWildcard(saved) || unchanged.Name != saved.Name
                || !DistinctBindings(
                    input,
                    context,
                    data,
                    callback
                ) || !IndependentVariables(
                    [state],
                    input,
                    context,
                    data,
                    callback
                )
                || !IsWildcard(other) || !IsEmptyListPattern(empty) || !IsEmptyListPattern(nil) || !owner.ResolvesErlangBif(test)
                || selected.Name != data.Name || tested.Name != callback.Name || arity.Value.Sign < 0 || arity.Value > BeamWire.MaximumArity
                || combined.FailureSourceLine <= 0 || combined.Arity >= RecordUpdateArityLimit || a >= b || a <= 0 || b >= combined.Arity
                || !MatchesVariables(measure.Arguments, data) || source.Name != input.Name || kind.Name != context.Name
                || !localFunctions.TryGetValue((measure.Function, 1), out var target) || ReadSizedConversion(target) is null
                || Edge(first, false) is not { } nilEdge || Edge(second, false) is not { } binaryEdge || Edge(third, true) is not { } funEdge)
            {
                return null;
            }

            return new(
                nilEdge,
                binaryEdge,
                funEdge,
                arity,
                measure,
                combined
            );

            FreshUpdateEdge? Edge(Expr body, bool variable)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.RecordUpdate { Value: Expr.Variable original, Fields: [{ Value: var replacement }] } record
                        },
                        Expr.Call tail]
                    } || !DistinctBindings(
                        result,
                        input,
                        context,
                        data
                    )
                    || variable && !IndependentVariables([state], callback, result) || original.Name != input.Name
                    || record.Name != combined.Name || record.Arity != combined.Arity || record.FailureSourceLine <= 0
                    || !TryResolveOrdinaryCallTarget(tail, out _))
                {
                    return null;
                }
                if (variable)
                {
                    return replacement is Expr.Variable arg && arg.Name == context.Name && MatchesVariables(tail.Arguments, result)
                        ? new(record, null, tail) : null;
                }

                return MatchesVariables(tail.Arguments, result, context) && TryFoldSourceConstant(replacement, out var constant)
                    ? new(record, constant, tail) : null;
            }
        }

        private bool TryEmitSizedUpdate(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadSizedUpdate(function) is not { } plan)
            {
                return false;
            }
            int tuple = Label();
            int empty = Label();
            int general = Label();
            int pass = Label();
            int badBinary = Label();
            int badTuple = Label();
            int badEmpty = Label();
            int badGeneral = Label();

            owner.EmitNilTest(XRegisterTag, 3, pass);
            owner.Op(ExactEqualTest, LabelTag, tuple);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(new BitString(Array.Empty<byte>()));
            EmitEdge(plan.BinaryEdge, badBinary);
            Mark(tuple);
            owner.Op(IsTuple, LabelTag, empty);
            owner.Operand(XRegisterTag, 2);
            owner.Op(TestArity, LabelTag, general);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(2, 0, 3);
            owner.Op(IsFunctionWithArity, LabelTag, general);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(plan.Arity);
            EmitEdge(plan.FunEdge, badTuple);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 2, general);
            EmitEdge(plan.NilEdge, badEmpty);
            Mark(general);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(plan.Measure, location);
            var update = plan.Combined;
            owner.EmitRecordTest(
                badGeneral,
                YRegisterTag,
                1,
                Term.A(update.Name),
                update.Arity
            );
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                1,
                false,
                (update.Fields[0].Index, XRegisterTag, 0, ConsTypeBits),
                (update.Fields[1].Index, YRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(2);
            Mark(pass);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            Failure(
                plan.BinaryEdge.Record,
                badBinary,
                XRegisterTag,
                0
            );
            Failure(
                plan.FunEdge.Record,
                badTuple,
                XRegisterTag,
                0
            );
            Failure(
                plan.NilEdge.Record,
                badEmpty,
                XRegisterTag,
                0
            );
            Failure(
                update,
                badGeneral,
                YRegisterTag,
                1
            );

            return true;

            void EmitEdge(FreshUpdateEdge edge, int reject)
            {
                var record = edge.Record;
                owner.EmitRecordTest(
                    reject,
                    XRegisterTag,
                    0,
                    Term.A(record.Name),
                    record.Arity
                );
                EmitOwnedRecordHeap(record.Arity + 1, 2);
                EmitOwnedRecordUpdate(
                    record.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(record.Fields[0].Index, XRegisterTag, 1, edge.Constant)],
                    forceCopy: true
                );
                EmitPreparedTail(edge.Tail, location);
            }

            void Failure(
                Expr.RecordUpdate record,
                int label,
                int tag,
                int register
            )
            {
                Mark(label);
                owner.EmitLine(new(record.FailureSourceFile ?? location.File, record.FailureSourceLine));
                owner.Op(BadRecord, tag, register);
            }
        }

        private bool TryEmitSizedUpdateConsumer(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity is not (1 or 2)
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count != 2)
            {
                return false;
            }

            if (ReadSizedConversion(function) is { } conversion && HasOnlyLocalCalls(function, 1, (caller, site) =>
                ReadSizedUpdate(caller) is { } plan && ReferenceEquals(site, plan.Measure)))
            {
                int list = Label();
                owner.Op(IsBinary, LabelTag, list);
                owner.EmitTypedRegister(0, NonNilTypeBits);
                owner.EmitCallLine(conversion.Bytes, location);
                EmitUnaryGc(conversion.Bytes.Function, 1);
                owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                owner.Operand(XRegisterTag, 0);
                EmitPreparedTail(conversion.BinaryResult, CallLocation(conversion.Bytes, location));
                Mark(list);
                owner.EmitNonemptyList(0, failure);
                EmitFrameAllocation(1, 0);
                var at = EmitBranchCall(conversion.List, location);
                EmitBranchTail(conversion.ListResult, 0, at);

                return true;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [Erlang.Pattern.Variable initial, var nil], Body: Expr.Variable same },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable input],
                    Body: Expr.RecordUpdate { Value: Expr.Variable original, Fields: [{ Value: Expr.Variable selected }] } update
                }]
                && !IsWildcard(initial) && initial.Name == same.Name && IsEmptyListPattern(nil)
                && DistinctBindings(source, input) && original.Name == source.Name && selected.Name == input.Name
                && Fresh(update))
            {
                int replace = Label();
                owner.EmitNilTest(XRegisterTag, 1, replace);
                owner.instructions.WriteByte(Return);
                Mark(replace);
                EmitOwnedRecordHeap(update.Arity + 1, 2);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    XRegisterTag,
                    0,
                    0,
                    [(update.Fields[0].Index, XRegisterTag, 1, null)],
                    unique: true,
                    operandType: NonNilTypeBits
                );
                owner.instructions.WriteByte(Return);

                return true;
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable value },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable record],
                    Body: Expr.RecordUpdate { Value: Expr.Variable target, Fields: [{ Value: var expression }] } change
                }]
                || !TryReadPatternAlias(alias, out var bound, out var shape) || shape is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                } tuple
                || IsWildcard(bound) || IsWildcard(record) || record.Name != target.Name || bound.Name != value.Name
                || tag.Name != change.Name || tuple.Items.Count != change.Arity || !TryFoldSourceConstant(expression, out var literal))
            {
                return false;
            }
            int index = -1;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                if (tuple.Items[i] is Erlang.Pattern.Literal && index == -1)
                {
                    index = i;
                }
                else if (!IsWildcard(tuple.Items[i]))
                {
                    return false;
                }
            }
            if (index < 0 || !Fresh(change))
            {
                return false;
            }
            int set = Label();
            owner.EmitTuplePart(0, index, 1);
            owner.Op(ExactEqualTest, LabelTag, set);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(((Erlang.Pattern.Literal)tuple.Items[index]).Value);
            owner.instructions.WriteByte(Return);
            Mark(set);
            EmitOwnedRecordHeap(change.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                change.Arity,
                XRegisterTag,
                0,
                0,
                [(change.Fields[0].Index, XRegisterTag, 0, literal)],
                unique: true
            );
            owner.instructions.WriteByte(Return);

            return true;

            bool Fresh(Expr.RecordUpdate mutation) => HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                ReadSizedUpdate(caller) is { } plan && plan.Combined.Name == mutation.Name && plan.Combined.Arity == mutation.Arity
                && (ReferenceEquals(site, plan.BinaryEdge.Tail) || ReferenceEquals(site, plan.NilEdge.Tail)
                    || ReferenceEquals(site, plan.FunEdge.Tail))
            );
        }
    }
}
