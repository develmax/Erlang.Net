using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNumberedListBranches(FunctionDefinition function, int failure)
        {
            // In a singleton/cons split, get_list dominates the two calls but
            // neither call dominates the other. Keep both frames below is_nil.
            const int stateWidth = 3;
            int list = function.Arity - stateWidth;
            int index = list + 1;
            int accumulator = index + 1;
            int head = function.Arity;
            if (list < 2 || head > BeamOperandParameters.MaximumRegister
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || recursiveClosure is not null || owner.OnLoadFunction is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [var last, Expr.Tuple
                        {
                            Items: [Expr.Literal tag, Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                                DynamicRemote: false, Arguments: [var finalList]
                            } reverse]
                        }]
                    }
                } singleton,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [var more,
                        Expr.Call { Module: null, DynamicRemote: false } recur]
                    }
                } loop]
                || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || recur.Arguments[list] is not Expr.Variable rest
                || recur.Arguments[index] is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable counter, Right: Expr.Literal { Value: Integer step }
                } increment
                || step.Value <= 0
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !ReadBranch(
                    singleton,
                    last,
                    finalList,
                    out var finish,
                    out var finalMarker
                )
                || !ReadBranch(
                    loop,
                    more,
                    recur.Arguments[accumulator],
                    out var advance,
                    out var marker
                )
                || ReadPositiveRecursiveCounterMinimum(function, recur, index) is not long minimum)
            {
                return false;
            }

            bool ReadBranch(
                Clause clause,
                Expr first,
                Expr value,
                out Expr.Call action,
                out Term flag
            )
            {
                action = null!;
                flag = null!;
                bool repeated = ReferenceEquals(clause, loop);
                if (clause.Patterns[list] is not Pattern.List { Items: [Pattern.Variable item] } pattern
                    || clause.Patterns[index] is not Pattern.Variable number
                    || clause.Patterns[accumulator] is not Pattern.Variable accumulated
                    || first is not Expr.Match
                    {
                        Pattern: Pattern.Variable mapped, Value: Expr.Call
                        { Module: null, DynamicRemote: false } call
                    }
                    || call.Arguments.Count != function.Arity || !entries.ContainsKey((call.Function, call.Arguments.Count))
                    || call.Arguments[list] is not Expr.Variable argument || argument.Name != item.Name
                    || call.Arguments[index] is not Expr.Variable position || position.Name != number.Name
                    || call.Arguments[accumulator] is not Expr.Literal selector
                    || value is not Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Variable result] }], Tail: Expr.Variable tail
                    }
                    || tail.Name != accumulated.Name || key.Name != number.Name || result.Name != mapped.Name)
                {
                    return false;
                }

                var bindings = new List<Pattern.Variable> { item, number, accumulated, mapped };
                if (repeated)
                {
                    if (pattern.Tail is not Pattern.Variable remaining || rest.Name != remaining.Name || counter.Name != number.Name)
                    {
                        return false;
                    }

                    bindings.Add(remaining);
                }
                else if (pattern.Tail is not null)
                {
                    return false;
                }

                for (int i = 0; i < list; i++)
                {
                    if (clause.Patterns[i] is not Pattern.Variable parameter
                        || call.Arguments[i] is not Expr.Variable copy || copy.Name != parameter.Name
                        || repeated && (recur.Arguments[i] is not Expr.Variable forwarded || forwarded.Name != parameter.Name))
                    {
                        return false;
                    }
                    bindings.Add(parameter);
                }
                if (!DistinctBindings([.. bindings]))
                {
                    return false;
                }

                action = call;
                flag = selector.Value;

                return true;
            }

            int recursive = Label();
            owner.EmitNonemptyList(list, failure);
            owner.EmitListParts(
                list,
                XRegisterTag,
                head,
                XRegisterTag,
                list
            );
            if (owner.HasProjectedListEntry((function.Name, function.Arity), list))
            {
                owner.Op(IsNil, LabelTag, recursive);
                owner.EmitTypedRegister(list, ProperListTypeBits);
            }
            else
            {
                owner.EmitNilTest(XRegisterTag, list, recursive);
            }

            const int pairSize = 2;
            const int singletonFrame = 2;
            EmitFrameAllocation(head + 1, singletonFrame);
            SaveOutgoingX(accumulator, 0);
            SaveOutgoingX(index, 1);
            Invoke(finish, finalMarker);
            ConsPair(
                1,
                0,
                0,
                1
            );
            TrimDetailFrame(singletonFrame, 0);
            owner.EmitCallLine(reverse, CallLocation(finish, location));
            Call(reverse.Module, reverse.Function, reverse.Arguments.Count);
            EmitOwnedRecordHeap(pairSize + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, pairSize);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            Mark(recursive);
            // The recursive edge additionally keeps the tail and every
            // forwarded parameter. The head dies in the mapped call.
            int frame = function.Arity;
            const int tailSlot = 0;
            const int accumulatorSlot = 1;
            const int indexSlot = 2;
            EmitFrameAllocation(head + 1, frame);
            SaveOutgoingX(list, tailSlot);
            SaveOutgoingX(accumulator, accumulatorSlot);
            SaveOutgoingX(index, indexSlot);
            for (int i = list - 1; i >= 0; i--)
            {
                SaveOutgoingX(i, frame - 1 - i);
            }

            Invoke(advance, marker);
            var previous = CallLocation(advance, location);
            owner.EmitArithmeticLine(increment.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            owner.EmitTypedRegister(
                indexSlot,
                IntegerTypeBits,
                lower: minimum,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            ConsPair(
                indexSlot,
                accumulatorSlot,
                accumulator,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                tailSlot,
                XRegisterTag,
                list
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                index
            );
            for (int i = list - 1; i >= 0; i--)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    frame - 1 - i,
                    XRegisterTag,
                    i
                );
            }
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);

            return true;

            void Invoke(Expr.Call call, Term selector)
            {
                owner.EmitConstant(selector, accumulator);
                owner.MoveRegister(
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    list
                );
                owner.EmitCallLine(call, location);
                Call(null, call.Function, function.Arity);
            }

            void ConsPair(
                int key,
                int prior,
                int destination,
                int live
            )
            {
                EmitOwnedRecordHeap(pairSize + 1 + ConsHeapWords, live);
                owner.EmitTagMatchTuple(0, (YRegisterTag, key), (XRegisterTag, 0));
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, prior);
                owner.Operand(XRegisterTag, destination);
            }
        }

        private bool TryEmitCounteredTupleConsAccumulator(FunctionDefinition function, int failure)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.OnLoadFunction is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Pattern.Variable { Name: VariableScopeNames.Wildcard },
                            Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil },
                            Pattern.Variable { Name: VariableScopeNames.Wildcard },
                            Pattern.Variable emptyAccum
                        ],
                    Body: Expr.Variable returned
                },
                {
                    Guard: null,
                    Patterns: [
                            Pattern.Variable forwarded,
                            Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable tail },
                            Pattern.Variable counter,
                            Pattern.Variable accumulator
                        ],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [
                                Expr.Variable forwardedAgain,
                                Expr.Variable rest,
                                Expr.Binary
                        {
                            Operator: ErlangOperators.Plus,
                            Left: Expr.Variable count,
                            Right: Expr.Literal { Value: Integer step }
                        } increment,
                                Expr.List
                        {
                            Tail: Expr.Variable prior,
                            Items: [
                                        Expr.Tuple
                            {
                                Items: [
                                                Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable first] } conversion,
                                                Expr.Variable second
                                            ]
                            }
                                    ]
                        }
                            ]
                    } recur
                }
                ] || emptyAccum.Name == VariableScopeNames.Wildcard || returned.Name != emptyAccum.Name
                || !DistinctBindings(
                    forwarded,
                    tail,
                    counter,
                    accumulator
                )
                || recur.Function != function.Name || forwardedAgain.Name != forwarded.Name || rest.Name != tail.Name
                || count.Name != counter.Name || prior.Name != accumulator.Name || step.Value <= 0
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(conversion, out string? module))
            {
                return false;
            }

            var fields = tuple.Items.OfType<Pattern.Variable>().ToArray();
            if (fields.Length != tuple.Items.Count || !DistinctBindings(
                [forwarded, tail, counter, accumulator, .. fields.Where(field => field.Name != VariableScopeNames.Wildcard)]))
            {
                return false;
            }

            int inputField = Array.FindIndex(fields, field => field.Name == first.Name);
            int outputField = Array.FindIndex(fields, field => field.Name == second.Name);
            if (inputField < 0 || outputField < 0 || inputField == outputField)
            {
                return false;
            }

            if (ReadPositiveRecursiveCounterMinimum(function, recur, 2) is not long minimum)
            {
                return false;
            }

            const int frame = 5;
            const int forwardedRegister = 0;
            const int listRegister = 1;
            const int counterRegister = 2;
            const int accumulatorRegister = 3;
            const int headRegister = 4;
            const int tailRegister = 5;
            const int headSlot = 0;
            const int tailSlot = 1;
            const int counterSlot = 2;
            const int accumulatorSlot = 3;
            const int forwardedSlot = 4;
            const int pairHeapWords = 3;
            int empty = Label();

            owner.EmitNonemptyList(listRegister, empty);
            owner.EmitListParts(
                listRegister,
                XRegisterTag,
                headRegister,
                XRegisterTag,
                tailRegister
            );
            EmitTupleShapeTest(
                XRegisterTag,
                headRegister,
                tuple.Items.Count,
                failure
            );

            // All local entries are seeded with a positive integer and the only
            // recursive edge adds a positive literal. The sum can still allocate.
            var previous = location;
            owner.EmitArithmeticLine(increment.SourceLine, ref previous);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tailRegister + 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            owner.EmitTypedRegister(counterRegister, IntegerTypeBits, lower: minimum);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, listRegister);

            EmitFrameAllocation(tailRegister + 1, frame);
            SaveRoot(headRegister, headSlot);
            SaveRoot(tailRegister, tailSlot);
            SaveRoot(listRegister, counterSlot);
            SaveRoot(accumulatorRegister, accumulatorSlot);
            SaveRoot(forwardedRegister, forwardedSlot);

            owner.EmitTuplePart(headRegister, inputField, forwardedRegister);
            owner.EmitCallLine(conversion, previous);
            Call(module, conversion.Function, 1);

            // The unprojected head roots the second field across the call.
            owner.Op(TestHeap, BeamWire.UnsignedTag, pairHeapWords + ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(
                headSlot,
                outputField,
                listRegister,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, listRegister));
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, accumulatorSlot);
            owner.Operand(XRegisterTag, accumulatorRegister);
            RestoreRoot(tailSlot, listRegister);
            RestoreRoot(counterSlot, counterRegister);
            RestoreRoot(forwardedSlot, forwardedRegister);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, listRegister, failure);
            owner.MoveToX0(XRegisterTag, accumulatorRegister);
            owner.instructions.WriteByte(Return);

            return true;

            void SaveRoot(int source, int target) => owner.MoveRegister(
                XRegisterTag,
                source,
                YRegisterTag,
                target
            );

            void RestoreRoot(int source, int target) => owner.MoveRegister(
                YRegisterTag,
                source,
                XRegisterTag,
                target
            );
        }

        private long? ReadPositiveRecursiveCounterMinimum(FunctionDefinition function, Expr.Call recur, int counter)
        {
            long? lower = null;
            bool closed = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(call, recur);
                    }

                    if (call.Arguments[counter] is not Expr.Literal { Value: Integer seed }
                        || seed.Value <= 0 || seed.Value > long.MaxValue)
                    {
                        return false;
                    }

                    long value = (long)seed.Value;
                    lower = Math.Min(lower ?? value, value);

                    return true;
                }
            );

            return closed ? lower : null;
        }
    }
}
