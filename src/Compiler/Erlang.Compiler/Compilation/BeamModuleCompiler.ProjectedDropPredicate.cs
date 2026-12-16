using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedDropHead(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable, Erlang.Pattern.Variable] first, Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, MapPattern
                    {
                        Fields: [
                        { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable projected }]
                    },
                        Erlang.Pattern.Variable argument], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable predicate, Value: Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 1 }] } fun },
                        Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.DropWhile,
                                    DynamicRemote: false, Arguments: [Expr.Variable invoked, Expr.Variable input]
                                } call, Clauses: [
                                { Guard: null, Patterns: [var none], Body: var absent },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } rest }],
                                    Body: Expr.Variable value
                                }]
                            }]
                        }
                }]
                || !IsEmptyListPattern(nil) || !IndependentVariables(first.Skip(1)) || !IsEmptyListPattern(none)
                || !IsEffectWildcard(rest) || !DistinctBindings(
                    source,
                    projected,
                    argument,
                    predicate,
                    head
                )
                || invoked.Name != predicate.Name || input.Name != source.Name || value.Name != head.Name
                || !TryFoldSourceConstant(empty, out var early) || !TryFoldSourceConstant(absent, out var fallback))
            {
                return false;
            }

            var bindings = new[] { source, projected, argument }.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [argument.Name] = 2, [projected.Name] = 3 };
            if (!ClosureCaptures.Capture(fun, bindings).Keys.ToHashSet(StringComparer.Ordinal).SetEquals(registers.Keys))
            {
                return false;
            }

            int select = Label();
            int missing = Label();
            owner.EmitNilTest(XRegisterTag, 0, select);
            owner.EmitLiteralReturn(early);
            Mark(select);
            owner.Op(IsMap, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                failure,
                (key, XRegisterTag, 3)
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(registers.Count, 4, 1);
            var prior = entryCaptureOrder;
            var previous = variables;
            try
            {
                variables = new(StringComparer.Ordinal);
                entryCaptureOrder = registers;
                EmitGeneralClosure(
                    fun,
                    heapChecked: true,
                    destination: 1,
                    captureRegisters: registers
                );
            }
            finally
            {
                entryCaptureOrder = prior;
                variables = previous;
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(call, location);
            // lists:dropwhile can retain an improper tail, but every normal
            // return is either [] or the unconsumed input beginning with a cons.
            owner.EmitNonemptyList(0, missing);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
            Mark(missing);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool ReturnsCheckedBoolean(Expr.Call call)
        {
            if (HasPredicateResult(call) || HasProvenBooleanResult(call))
            {
                return true;
            }

            return HasOrdinaryClosedTryTarget(call)
                && localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(row =>
                    IsBooleanResult(row.Body) || HasBooleanOperatorResult(row.Body));
        }

        private static Expr[] ReadConjuncts(Expr input)
        {
            var items = new List<Expr>();
            Read(input);

            return items.ToArray();

            void Read(Expr item)
            {
                if (item is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
                {
                    Read(conjunction.Left);
                    Read(conjunction.Right);
                }
                else
                {
                    items.Add(item);
                }
            }
        }

        private void EmitBooleanChoice(int invalid, int yes, int no) =>
            owner.EmitMembershipSelect(0, invalid, [(Term.A(ErlangBooleanAtoms.False), no), (Term.A(ErlangBooleanAtoms.True), yes)]);

        private void EmitGuardValueError(int label, int frame, Expr.Call at)
        {
            Mark(label);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchedPair(Term.A(ErlangErrorReasons.BadArgument), 0);
            owner.EmitLine(CallLocation(at, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, frame);
        }

        private bool TryEmitProjectedHeadPredicate(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 2 } || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Variable item, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                                {
                                    Value: Expr.RecordAccess { Value: Expr.Variable receiver } field, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: { } rest }],
                                        Body: Expr.Variable chosen
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable retained }]
                                }
                            },
                        Expr.Unary { Operator: ErlangOperators.Not, Operand: var test }]
                        }
                    }]
                || !DistinctBindings(
                    item,
                    first,
                    second,
                    selected,
                    head
                ) || !DistinctBindings(
                    item,
                    first,
                    second,
                    selected,
                    original
                )
                || !IsEffectWildcard(rest) || item.Name != receiver.Name || head.Name != chosen.Name || original.Name != retained.Name
                || ReadConjuncts(test) is not [
                    Expr.Call { Arguments: [Expr.RecordAccess condition] } check,
                    Expr.Call { Arguments: [Expr.RecordAccess value, Expr.Variable collection] } contains,
                    Expr.Binary
                {
                    Operator: ErlangOperators.OrElse, Left: Expr.Call predicate, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable final, Right: Expr.Literal { Value: Atom empty }
                    }
                }]
                || !IsFoldField(
                    condition,
                    item.Name,
                    field.Name,
                    field.Arity
                )
                || !IsFoldField(
                    value,
                    item.Name,
                    field.Name,
                    field.Arity
                )
                || collection.Name != second.Name || !MatchesVariables(predicate.Arguments, selected, first) || final.Name != selected.Name
                || !BindActionCall(ref check) || !BindActionCall(ref contains) || !BindActionCall(ref predicate)
                || !ReturnsCheckedBoolean(contains) || !ReturnsCheckedBoolean(predicate))
            {
                return false;
            }

            int notList = Label();
            int resume = Label();
            int more = Label();
            int negative = Label();
            int invert = Label();
            int shortCut = Label();
            int invalid = Label();
            int wrong = Label();
            owner.EmitRecordTest(
                wrong,
                XRegisterTag,
                0,
                Term.A(field.Name),
                field.Arity
            );
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTuplePart(0, field.Index, 0);
            owner.EmitNonemptyList(0, notList);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 0);
            JumpTo(resume);
            Mark(notList);
            SaveOutgoingX(0, 0);
            Mark(resume);
            owner.EmitTuplePart(
                2,
                condition.Index,
                0,
                YRegisterTag
            );
            var at = EmitBranchCall(check, location);
            EmitBooleanChoice(invalid, more, shortCut);
            Mark(more);
            owner.EmitTuplePart(
                2,
                value.Index,
                0,
                YRegisterTag
            );
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(1, 3);
            at = EmitBranchCall(contains, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, negative);
            ReloadOutgoingY(3, 1);
            EmitFrameInitialization(3, 4);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(predicate, at);
            EmitColumnComparison(
                0,
                Term.A(ErlangBooleanAtoms.True),
                invert,
                ExactNotEqualTest
            );
            EmitTotalBinaryBif(ErlangOperators.ExactEqual, () => owner.Operand(YRegisterTag, 0), () => owner.LiteralOperand(empty));
            JumpTo(invert);
            Mark(negative);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            Mark(invert);
            EmitTotalBinaryBif(
                ErlangOperators.ExactEqual,
                () => owner.EmitTypedRegister(0, AtomTypeBits),
                () => owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False))
            );
            owner.EmitFrameReturn(4);
            Mark(shortCut);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
            owner.EmitFrameReturn(4);
            EmitGuardValueError(invalid, 4, check);
            EmitColumnRecordFailure(
                wrong,
                field,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
