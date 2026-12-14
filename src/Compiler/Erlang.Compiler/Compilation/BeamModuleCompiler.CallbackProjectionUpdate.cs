using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSelectedCallbackResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable value, var selector],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal tag, Expr.Call
                        {
                            Arguments: [Expr.FunctionReference callback, Expr.Variable initial, Expr.Call producer]
                        } invoke]
                    }
                },
                {
                    Guard: null, Patterns: [var first, Erlang.Pattern.Variable other, var last],
                    Body: Expr.Tuple { Items: [Expr.Literal alternate, Expr.Variable keep] }
                }]
                || !Unconstrained(ignored, value) || !Unconstrained(first, other, last)
                || initial.Name != value.Name || keep.Name != other.Name
                || ReadClosedListTree(selector) is not { } choice
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry)
                || !BindColumnCall(ref invoke) || !BindColumnCall(ref producer))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var argument in producer.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return false;
                }

                constants.Add(constant);
            }

            // Only the successful edge needs a frame. The callback and
            // accumulator both die as the next call consumes its inputs.
            int fallback = Label();
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(choice);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 1);
            owner.EmitDeclaredFunctionReference(
                callback,
                entry,
                0,
                YRegisterTag
            );
            for (int register = constants.Count - 1; register >= 0; register--)
            {
                owner.EmitConstant(constants[register], register);
            }

            var at = EmitBranchCall(producer, location);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(invoke, at);
            EmitResult(tag.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(fallback);
            EmitResult(alternate.Value, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitResult(Term marker, int register)
            {
                EmitOwnedRecordHeap(3, register + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, register);
            }

            static bool Unconstrained(params Pattern[] patterns) =>
                IndependentVariables(patterns.Where(p => !IsEffectWildcard(p)));
        }

        private bool TryEmitConditionalRecordUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable field] } predicate,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable argument] } effect,
                                    Expr.RecordUpdate
                                {
                                    Value: Expr.Variable original,
                                    Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable next, Expr.Variable prior] } replace } changed]
                                } update]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Variable keep }]
                    } decision
                }]
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable value } record
                || record.Field != changed.Index || !DistinctBindings(input, record.State, value)
                || original.Name != record.State.Name || keep.Name != original.Name
                || key.Name != input.Name || next.Name != input.Name || argument.Name != input.Name
                || field.Name != value.Name || prior.Name != value.Name
                || !BindColumnCall(ref predicate) || !BindColumnCall(ref effect) || !BindColumnCall(ref replace))
            {
                return false;
            }

            // Read the selected field while the original argument is still
            // in X1. All three roots survive the predicate, while only the
            // record survives the replacement call on the false branch.
            int positive = Label();
            int negative = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                Term.A(update.Name),
                update.Arity
            );
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(GetTupleElement, XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, record.Field);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(predicate, location);
            EmitBooleanSelector(positive, negative, invalid);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(3);
            Mark(negative);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(kind, 0);
            var after = EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(replace, after);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                update.Arity < RecordUpdateArityLimit,
                (record.Field, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision) ?? at);

            return true;
        }

        private bool TryEmitRecordFoldAlternative(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Literal { Value: Atom absent }, Erlang.Pattern.Variable passthrough],
                    Body: Expr.Variable unchanged
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument, AliasPattern branch, var carrier],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable original, Fields: [
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable initial, Expr.Variable values]
                            } fold
                        } changed]
                    } update
                }] || !IsEffectWildcard(ignored) || unchanged.Name != passthrough.Name
                || !TryReadPatternAlias(branch, out var pair, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !tuple.Items.All(IsEffectWildcard)
                || ReadSelectedRecordAlias(carrier, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    argument,
                    pair,
                    record.State,
                    field
                )
                || original.Name != record.State.Name || record.Field != changed.Index
                || initial.Name != field.Name || values.Name != field.Name
                || !BindColumnCall(ref fold) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [argument.Name] = Nil.Value,
                [pair.Name] = Nil.Value,
                [record.State.Name] = Nil.Value,
                [field.Name] = Nil.Value
            };
            var captures = ClosureCaptures.Capture(callback, bindings);
            if (captures.Count != 2 || !captures.ContainsKey(argument.Name) || !captures.ContainsKey(pair.Name))
            {
                return false;
            }

            // Tuple and atom alternatives are disjoint. Delay the frame
            // until the tuple and record checks have both succeeded.
            int fallback = Label();
            EmitProjectionTest(IsTuple, 1, fallback);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                Term.A(update.Name),
                update.Arity
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(captures.Count, function.Arity, 1);
            SaveOutgoingX(2, 0);
            EmitGeneralClosure(
                callback,
                heapChecked: true,
                captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [argument.Name] = 0,
                    [pair.Name] = 1
                }
            );
            owner.EmitTuplePart(2, record.Field, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(fold, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                update.Arity < RecordUpdateArityLimit,
                (record.Field, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(1);
            Mark(fallback);
            owner.EmitAtomTest(1, absent.Name, failure);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        // A closed callback does not clobber X1 at make_fun3. Keep the
        // producer's X0 through the record check and exchange it with the
        // projection only after the access succeeds. The effect may throw,
        // so the update remains strictly after it.
        private bool TryEmitCallbackProjectionUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable input]
                            } producer
                        },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.RecordAccess { Value: Expr.Variable source } projection,
                                    Expr.Variable value]
                        } effect,
                            Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [{ Value: Expr.Variable replacement } field]
                        } update]
                    }
                }]
                || !DistinctBindings(state, data, result) || source.Name != state.Name || target.Name != state.Name
                || input.Name != data.Name || replacement.Name != data.Name || value.Name != result.Name
                || projection.Name != update.Name || projection.Arity != update.Arity
                || projection.Index <= 0 || projection.Index >= update.Arity || field.Index <= 0 || field.Index >= update.Arity
                || !BindColumnCall(ref producer) || !BindColumnCall(ref effect) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [state.Name] = Nil.Value,
                [data.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, environment).Count != 0)
            {
                return false;
            }

            int bad = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            var at = EmitBranchCall(producer, location);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                1,
                Term.A(projection.Name),
                projection.Arity
            );
            owner.EmitTuplePart(
                1,
                projection.Index,
                1,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(effect, at);
            EmitOwnedRecordHeap(update.Arity + 1, 0);
            EmitStackRecordUpdate(
                update.Arity,
                1,
                update.Arity < RecordUpdateArityLimit,
                (field.Index, YRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (projection.SourceLine > 0 && projection.SourceLine != at.Line)
            {
                owner.EmitLine(new BeamSourceLocation(projection.PreprocessorFile ?? location.File, projection.SourceLine));
            }

            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
