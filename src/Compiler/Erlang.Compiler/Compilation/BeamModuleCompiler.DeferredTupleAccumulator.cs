using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredTupleAccumulator(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.OnLoadFunction is not null || function.Arity is < 3 or >= FirstReservedXRegister - 2
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not
                [
                { Guard: null, Body: Expr.Variable emptyResult } empty,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable firstResult, Value: Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Variable key, Expr.Variable other] }]
                                } convert
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable choiceResult, Value: Expr.Case
                                {
                                    Value: Expr.Variable tested,
                                    Clauses:
                                        [
                                        { Guard: null, Patterns: [var nil], Body: var emptyChoice },
                                        {
                                            Guard: null, Patterns: [Pattern.Variable alias], Body: Expr.Tuple
                                            {
                                                Items: [Expr.Variable chosen, Expr.Variable paired]
                                            }
                                        }
                                        ]
                                }
                            },
                                Expr.Match
                            {
                                Pattern: Pattern.Variable secondResult, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable deferred, Expr.Variable retained]
                                } expand
                            },
                                Expr.Call { Module: null, DynamicRemote: false } recur
                            ]
                    }
                } branch
                ]
                || branch.Patterns[0] is not Pattern.List { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable tail }
                || empty.Patterns[0] is not (Pattern.List { Items: [], Tail: null } or Pattern.Literal { Value: Nil })
                || empty.Patterns.Skip(1).SkipLast(1).Any(pattern =>
                    pattern is not (Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }))
                || empty.Patterns[^1] is not Pattern.Variable emptyAccumulator
                || emptyAccumulator.Name == VariableScopeNames.Wildcard || emptyResult.Name != emptyAccumulator.Name
                || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || recur.Arguments[0] is not Expr.Variable next || next.Name != tail.Name
                || branch.Patterns[^2] is not Pattern.Variable counter
                || branch.Patterns[^1] is not Pattern.Variable accumulator
                || recur.Arguments[^2] is not Expr.Binary
                {
                    Operator: ErlangOperators.Plus, Left: Expr.Variable count, Right: Expr.Literal { Value: Integer step }
                } increment || count.Name != counter.Name || step.Value <= 0
                || recur.Arguments[^1] is not Expr.List { Items: [var element], Tail: Expr.Variable previous }
                || previous.Name != accumulator.Name
                || ListEntryTest(nil) != IsNil
                || !AttributeLiteral.TryNormalizeConstant(emptyChoice, out Term absent) || absent is not Nil
                || tested.Name != key.Name || chosen.Name != alias.Name || paired.Name != other.Name || retained.Name != other.Name
                || !TryResolveOrdinaryCallTarget(convert, out string? convertModule)
                || !TryResolveOrdinaryCallTarget(expand, out string? expandModule)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            var parameters = branch.Patterns.Skip(1).OfType<Pattern.Variable>().ToArray();
            var fields = tuple.Items.OfType<Pattern.Variable>().ToArray();
            if (parameters.Length != function.Arity - 1 || fields.Length != tuple.Items.Count
                || !DistinctBindings([tail, firstResult, choiceResult, secondResult, alias, .. parameters,
                    .. fields.Where(field => field.Name != VariableScopeNames.Wildcard)])
                || !parameters.SkipLast(2).Select(parameter => parameter.Name)
                    .SequenceEqual(recur.Arguments.Skip(1).SkipLast(2).Select(value => (value as Expr.Variable)?.Name)))
            {
                return false;
            }

            int keyField = Field(key.Name);
            int otherField = Field(other.Name);
            int deferredField = Field(deferred.Name);
            Expr.Tuple? item = element switch
            {
                Expr.Tuple direct => direct,
                Expr.RecordConstruction { Wildcard: null } record => RecordExpressions.Create(record),
                _ => null
            };
            if (keyField < 0 || otherField < 0 || deferredField < 0 || keyField == otherField
                || deferredField == keyField || deferredField == otherField || item is null)
            {
                return false;
            }

            const int resultSlot = 0;
            const int otherSlot = 1;
            const int choiceSlot = 2;
            const int headSlot = 3;
            const int tailSlot = 4;
            const int accumulatorSlot = 5;
            const int counterSlot = 6;
            int frame = function.Arity + 4;
            int headRegister = function.Arity;
            int tailRegister = headRegister + 1;
            int counterRegister = function.Arity - 2;
            int accumulatorRegister = function.Arity - 1;

            var homes = new Dictionary<string, (int Tag, int Index)>(StringComparer.Ordinal)
            {
                [firstResult.Name] = (YRegisterTag, resultSlot),
                [choiceResult.Name] = (YRegisterTag, choiceSlot - 1),
                [secondResult.Name] = (XRegisterTag, 0),
                [counter.Name] = (YRegisterTag, counterSlot - 1)
            };
            for (int register = 1; register < counterRegister; register++)
            {
                homes.Add(parameters[register - 1].Name, (YRegisterTag, frame - register - 1));
            }

            var lateFields = item.Items.OfType<Expr.Variable>().Select(variable => variable.Name)
                .Where(name => !homes.ContainsKey(name)).Distinct(StringComparer.Ordinal).ToArray();
            if (lateFields is not [var late]
                || item.Items.Any(value => value is not Expr.Variable && !AttributeLiteral.TryNormalizeConstant(value, out _))
                || ReadPositiveRecursiveCounterMinimum(function, recur, counterRegister) is not long minimum)
            {
                return false;
            }

            int lateField = Field(late);
            if (lateField < 0 || lateField == keyField || lateField == otherField || lateField == deferredField)
            {
                return false;
            }

            homes.Add(late, (XRegisterTag, 2));

            int nilEntry = Label();
            int joined = Label();
            owner.EmitNonemptyList(0, nilEntry);
            owner.EmitListParts(
                0,
                XRegisterTag,
                headRegister,
                XRegisterTag,
                tailRegister
            );
            EmitTupleShapeTest(
                XRegisterTag,
                headRegister,
                fields.Length,
                failure
            );
            EmitFrameAllocation(tailRegister + 1, frame, heapWords: 3);
            owner.EmitSlotKills([resultSlot]);
            Save(headRegister, headSlot);
            Save(tailRegister, tailSlot);
            for (int register = accumulatorRegister; register >= 1; register--)
            {
                Save(register, frame - register);
            }

            ProjectIntoSlot(keyField, choiceSlot);
            ProjectIntoSlot(otherField, otherSlot);
            EmitPair();
            owner.EmitCallLine(convert, location);
            Call(convertModule, convert.Function, 1);
            Save(0, resultSlot);
            owner.Op(ExactNotEqualTest, LabelTag, joined);
            owner.Operand(YRegisterTag, choiceSlot);
            owner.LiteralOperand(Nil.Value);
            EmitHeap(3, 0);
            EmitPair();
            Save(0, choiceSlot);
            Mark(joined);
            owner.EmitTuplePart(
                headSlot,
                deferredField,
                0,
                YRegisterTag
            );
            Restore(otherSlot, 1);
            owner.MoveRegister(
                YRegisterTag,
                resultSlot,
                YRegisterTag,
                otherSlot
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, frame - 1);
            var at = CallLocation(convert, location);
            owner.EmitCallLine(expand, at);
            Call(expandModule, expand.Function, 2);
            at = CallLocation(expand, at);
            owner.EmitArithmeticLine(increment.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, increment.Operator, 2));
            owner.EmitTypedRegister(
                counterSlot - 1,
                IntegerTypeBits,
                lower: minimum,
                registerTag: YRegisterTag
            );
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            EmitHeap(item.Items.Count + 1 + ConsHeapWords, 2);
            owner.EmitTuplePart(
                headSlot - 1,
                lateField,
                2,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, item.Items.Count, 0);
            foreach (Expr value in item.Items)
            {
                if (value is Expr.Variable variable)
                {
                    var operand = homes[variable.Name];
                    owner.Operand(operand.Tag, operand.Index);
                }
                else if (AttributeLiteral.TryNormalizeConstant(value, out Term constant))
                {
                    owner.LiteralOperand(constant);
                }
            }

            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, accumulatorSlot - 1);
            owner.Operand(XRegisterTag, accumulatorRegister);
            for (int register = counterRegister - 1; register >= 2; register--)
            {
                Restore(frame - register - 1, register);
            }
            if (counterRegister > 1)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    counterRegister
                );
                Restore(frame - 2, 1);
            }
            Restore(tailSlot - 1, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, function.Arity);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame - 1);

            Mark(nilEntry);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, accumulatorRegister);
            owner.instructions.WriteByte(Return);

            return true;

            int Field(string name) => Array.FindIndex(fields, field => field.Name == name);

            void Save(int source, int slot) => owner.MoveRegister(
                XRegisterTag,
                source,
                YRegisterTag,
                slot
            );

            void Restore(int slot, int target) => owner.MoveRegister(
                YRegisterTag,
                slot,
                XRegisterTag,
                target
            );

            void ProjectIntoSlot(int field, int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, headRegister);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, slot);
            }

            void EmitPair()
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.Operand(YRegisterTag, choiceSlot);
                owner.Operand(YRegisterTag, otherSlot);
            }

            void EmitHeap(int words, int live)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, words);
                owner.Operand(BeamWire.UnsignedTag, live);
            }
        }
    }
}
