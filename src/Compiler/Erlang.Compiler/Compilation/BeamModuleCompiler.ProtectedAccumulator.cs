using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedAccumulator(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts())
            {
                return false;
            }

            if (function.Arity == 2)
            {
                if (PlanWritableFold(function) is not { } emit)
                {
                    return false;
                }

                emit(failure);

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Bits { Segments: [] }, Expr.Variable source]
                        } start,
                        After: null,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable data],
                            Guard: Expr.Call { Function: AutoImportNames.IsBitstring, Arguments: [Expr.Variable checkedData] } check,
                            Body: var result
                        }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal { Value: Atom category }, Erlang.Pattern.Literal reason, var ignored] }],
                                Body: var fallback
                            }]
                    }
                }] || !DistinctBindings(input, data) || source.Name != input.Name || checkedData.Name != data.Name
                || !owner.ResolvesErlangBif(check) || !IsEffectWildcard(ignored)
                || !localFunctions.TryGetValue((start.Function, 2), out var loop)
                || PlanWritableFold(loop, requireStackProof: false) is null
                || Prefix(result, data.Name) is not { } success || Prefix(fallback, input.Name) is not { } rejected)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            const int token = 1;
            const int frame = token + 1;
            EmitFrameAllocation(1, frame);
            EmitFrameInitialization(token, frame);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(Term.I(BinaryComprehensionInitialCapacity), 0);
            owner.instructions.WriteByte(InitializeWritableBinary);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            ReloadOutgoingY(0, 1);
            EmitBranchCall(start, location);
            owner.Op(TryEnd, YRegisterTag, token);
            Wrap(success, XRegisterTag, 1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(category);
            owner.Op(ExactEqualTest, LabelTag, propagate);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(reason.Value);
            Wrap(rejected, YRegisterTag, 0);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;

            List<Term>? Prefix(Expr expr, string variable)
            {
                if (expr is Expr.RecordConstruction { Wildcard: null } record)
                {
                    expr = RecordExpressions.Create(record);
                }

                if (expr is not Expr.Tuple { Items: [.., Expr.Variable value] } tuple || value.Name != variable)
                {
                    return null;
                }

                var prefix = new List<Term>();
                foreach (var member in tuple.Items.SkipLast(1))
                {
                    if (!TryFoldSourceConstant(member, out var literal))
                    {
                        return null;
                    }

                    prefix.Add(literal);
                }

                return prefix;
            }

            void Wrap(List<Term> prefix, int tag, int live)
            {
                EmitOwnedRecordHeap(prefix.Count + 2, live);
                owner.EmitTupleHeader(XRegisterTag, prefix.Count + 1, 0);
                foreach (var literal in prefix)
                {
                    owner.LiteralOperand(literal);
                }

                owner.Operand(tag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        // A private accumulator may be appended in place only if every edge
        // seeds it with a fresh empty binary or forwards this step's result.
        // A full byte keeps the recursive prefix aligned. The short final
        // segment is returned directly, so no other use observes the update.
        private Action<int>? PlanWritableFold(FunctionDefinition function, bool requireStackProof = true)
        {
            if (owner.IsDeclaredNative((function.Name, 2)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable acc, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Sequence { Items: [.., Expr.If validation, Expr.If widths] } block
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable identity, Erlang.Pattern.List { Items: [], Tail: null }],
                    Body: Expr.Variable same
                }]
                || identity.Name != same.Name || !DistinctBindings(acc, tail)
                || validation.Clauses is not [{ Guard: { } test, Body: var discarded },
                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var reject }]
                || !TryFoldSourceConstant(discarded, out _)
                || widths.Clauses is not [
                { Guard: { } finalGuard, Body: Expr.Bits last },
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable length, Right: Expr.Literal { Value: Integer bound } },
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Bits full, Expr.Variable rest] } recur
                },
                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var invalid }]
                || recur.Function != function.Name || rest.Name != tail.Name || bound.Value != BitSyntaxDefaults.BinaryUnit
                || PredicateConjuncts(finalGuard).ToArray() is not [
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer lower }, Right: Expr.Variable low },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable high, Right: Expr.Literal { Value: Integer upper } },
                    Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable end, Right: var nil }]
                || !lower.Value.IsZero || !upper.Equals(bound) || low.Name != length.Name || high.Name != length.Name
                || end.Name != tail.Name || !TryFoldSourceConstant(nil, out var empty) || empty is not Nil
                || !HasOnlyLocalCalls(function, 2, (_, call) => ReferenceEquals(call, recur)
                    || call.Arguments is [Expr.Bits { Segments: [] }, _]))
            {
                return null;
            }

            var variables = new HashSet<string>(StringComparer.Ordinal) { acc.Name, tail.Name };
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable field)
                {
                    return null;
                }

                if (!IsWildcard(field) && (!variables.Add(field.Name) || !fields.TryAdd(field.Name, i)))
                {
                    return null;
                }
            }

            var reads = new List<(int Field, Expr.Call Call)>();
            var results = new List<string>();
            foreach (var step in block.Items.SkipLast(2))
            {
                if (step is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable output,
                        Value: Expr.Call { Arguments: [Expr.Variable parameter] } project
                    }
                    || !fields.TryGetValue(parameter.Name, out int index) || !HasOrdinaryClosedTryTarget(project)
                    || IsWildcard(output) || !variables.Add(output.Name))
                {
                    return null;
                }

                reads.Add((index, project));
                results.Add(output.Name);
            }

            const int unit = BitSyntaxDefaults.BinaryUnit;
            if (reads.Count < 4 || results[1] != length.Name || !Append(last, true) || !Append(full, false))
            {
                return null;
            }

            var checks = PredicateConjuncts(test).ToArray();
            if (checks.Length != reads.Count - 1
                || checks[0] is not Expr.Call { Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable number] } integer
                || number.Name != results[0] || !owner.ResolvesErlangBif(integer))
            {
                return null;
            }

            var constants = new List<Term>();
            for (int i = 1; i < checks.Length; i++)
            {
                if (checks[i] is not Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable variable, Right: var value }
                    || variable.Name != results[i + 1] || !TryFoldSourceConstant(value, out var literal))
                {
                    return null;
                }

                constants.Add(literal);
            }

            if (!requireStackProof)
            {
                // The handler only needs the result proof. It does not change
                // the way the worker constructs or throws the rejection.
                return reject is Expr.Call { Function: AutoImportNames.Throw, Arguments.Count: 1 } first
                    && invalid is Expr.Call { Function: AutoImportNames.Throw, Arguments.Count: 1 } second
                    && owner.ResolvesErlangBif(first) && owner.ResolvesErlangBif(second) ? _ => { }
                : null;
            }

            if (ReadLiteralRejection(reject) is not { } invalidFields || ReadLiteralRejection(invalid) is not { } invalidWidth)
            {
                return null;
            }

            return Emit;

            bool Append(Expr.Bits bits, bool dynamic) =>
                bits.Segments is [
                { Type: BitSegmentTypes.Binary, Unit: unit, Size: null, Value: Expr.Variable buffer },
                {
                    Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Endian: BitByteOrders.Big, Signed: false,
                    Value: Expr.Variable value, Size: var width
                }]
                && buffer.Name == acc.Name && value.Name == results[0]
                && (dynamic ? width is Expr.Variable size && size.Name == length.Name
                    : width is Expr.Literal fixedWidth && fixedWidth.Value.Equals(bound));

            void Emit(int failure)
            {
                int done = Label();
                int badFields = Label();
                int badSize = Label();
                int more = Label();
                int frame = reads.Count + 1;
                int recordSlot = frame - 3;
                int inputSlot = frame - 2;
                int bufferSlot = frame - 1;
                int firstSlot = recordSlot - 1;
                int sizeSlot = firstSlot - 1;
                owner.EmitNonemptyList(1, done);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
                owner.LiteralOperand(tag);
                EmitFrameAllocation(4, frame);
                EmitFrameInitialization(0, recordSlot);
                SaveOutgoingX(2, recordSlot);
                SaveOutgoingX(3, inputSlot);
                SaveOutgoingX(0, bufferSlot);
                var at = location;
                for (int i = 0; i < reads.Count; i++)
                {
                    var read = reads[i];
                    if (i == 0)
                    {
                        owner.EmitTuplePart(2, read.Field, 0);
                    }
                    else
                    {
                        owner.EmitTuplePart(
                            recordSlot,
                            read.Field,
                            1,
                            YRegisterTag
                        );
                        SaveOutgoingX(0, Slot(i - 1));
                        owner.MoveToX0(XRegisterTag, 1);
                    }

                    at = EmitBranchCall(read.Call, at);
                }

                owner.Op(IsInteger, LabelTag, badFields);
                owner.Operand(YRegisterTag, firstSlot);
                for (int i = 0; i < constants.Count; i++)
                {
                    owner.Op(ExactEqualTest, LabelTag, badFields);
                    if (i == constants.Count - 1)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, Slot(i + 2));
                    }

                    owner.LiteralOperand(constants[i]);
                }

                owner.Op(IsGreaterOrEqual, LabelTag, badSize);
                owner.Operand(YRegisterTag, sizeSlot);
                owner.LiteralOperand(lower);
                owner.Op(IsGreaterOrEqual, LabelTag, badSize);
                owner.LiteralOperand(bound);
                owner.EmitTypedRegister(
                    sizeSlot,
                    AnyTypeBits,
                    lower: 0,
                    registerTag: YRegisterTag
                );
                owner.Op(IsNil, LabelTag, more);
                owner.Operand(YRegisterTag, inputSlot);
                Create(last, true);
                owner.EmitFrameReturn(frame);
                Mark(more);
                owner.Op(ExactEqualTest, LabelTag, badSize);
                Size();
                owner.LiteralOperand(bound);
                Create(full, false);
                ReloadOutgoingY(inputSlot, 1);
                EmitPreparedFrameTail(new EntryCall(
                    recur,
                    null,
                    [],
                    []
                ), at, frame);
                Mark(badSize);
                EmitLiteralRejection(invalidWidth, at, frame);
                Mark(badFields);
                EmitLiteralRejection(invalidFields, at, frame);
                Mark(done);
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);

                int Slot(int result) => result == reads.Count - 2 ? recordSlot : firstSlot - result;

                void Size() => owner.EmitTypedRegister(
                    sizeSlot,
                    NumberTypeBits,
                    0,
                    unit,
                    YRegisterTag
                );

                void Create(Expr.Bits bits, bool dynamic)
                {
                    owner.EmitArithmeticLine(bits.PreprocessorLine > 0 ? bits.PreprocessorLine : bits.SourceLine, ref at);
                    owner.BeginBinaryConstruction(
                        0,
                        0,
                        unit,
                        0,
                        2
                    );
                    owner.EmitBinarySegmentPrefix(
                        BinaryPrivateAppendSegment,
                        1,
                        unit,
                        BitByteOrders.Big
                    );
                    owner.EmitTypedRegister(
                        bufferSlot,
                        MatchableTypeBits,
                        registerTag: YRegisterTag,
                        unit: unit
                    );
                    owner.LiteralOperand(Term.A(BitSizeAtoms.All));
                    owner.EmitBinarySegmentPrefix(
                        BitSegmentTypes.Integer,
                        2,
                        BitSyntaxDefaults.NumericUnit,
                        BitByteOrders.Big
                    );
                    owner.EmitTypedRegister(firstSlot, IntegerTypeBits, registerTag: YRegisterTag);
                    if (dynamic)
                    {
                        Size();
                    }
                    else
                    {
                        owner.LiteralOperand(bound);
                    }
                }
            }
        }
    }
}
