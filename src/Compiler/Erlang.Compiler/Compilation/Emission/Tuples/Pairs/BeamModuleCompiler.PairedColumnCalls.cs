using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitUnaryGeneratorCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper
                || function.IsStrictRecursiveListMapper || function.Arity != 1
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator { Strict: false }] }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item] }],
                    Body: Expr.List { Items: [Expr.Call mapped], Tail: Expr.Call { Module: null, Arguments.Count: 1 } recurse }
                }
                || recurse.Function != function.Name || IsWildcard(item)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            var stages = new List<ListMapperCall>();
            if (!AppendListMapperCalls(mapped, item.Name, stages) || stages.Count < 2)
            {
                return false;
            }

            for (int index = 0; index < stages.Count; index++)
            {
                var stage = stages[index];
                var call = stage.Call;
                if (stage.Arguments.Length != 1 || !BindColumnCall(ref call))
                {
                    return false;
                }

                stages[index] = stage with
                {
                    Call = call
                };
            }

            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var current = EmitListMapperCalls(stages, location);
            owner.EmitMappingResult(entry, current == location ? null : location);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitPairedColumnCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom pass }, Erlang.Pattern.Variable value]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable intermediate,
                                    Value: Expr.Call { Arguments: [Expr.Variable payload, ..] } produce
                                },
                                    Expr.Call consume]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom fail }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [
                                    var format, Expr.List { Tail: null, Items: [Expr.Variable original, Expr.Call convert] }]
                                } wrap]
                            } report
                        }]
                    } choice
                }]
                || !DistinctBindings(input, value, intermediate) || !DistinctBindings(input, reason)
                || pass.Equals(fail) || payload.Name != value.Name || original.Name != input.Name
                || !MatchesVariables(read.Arguments, input) || !MatchesVariables(consume.Arguments, intermediate)
                || !MatchesVariables(convert.Arguments, reason) || !TryFoldSourceConstant(format, out var template)
                || !BindColumnCall(ref read) || !BindColumnCall(ref produce) || !BindColumnCall(ref consume)
                || !BindColumnCall(ref convert) || !BindColumnCall(ref wrap) || !BindColumnCall(ref report))
            {
                return false;
            }

            var arguments = new List<(int, Term)>();
            foreach (var suffix in produce.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(suffix, out var literal))
                {
                    return false;
                }

                arguments.Add((arguments.Count + 1, literal));
            }

            int normal = Label();
            int error = Label();
            int fallback = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(read, location);
            owner.EmitTupleCheck(0, 2, fallback);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            bool okFirst = TermOrder.Compare(pass, fail, exact: true) > 0;
            owner.EmitMembershipSelect(1, fallback, okFirst ? [(fail, error), (pass, normal)] : [(pass, normal), (fail, error)]);
            foreach (int label in okFirst ? new[] { normal, error } : new[] { error, normal })
            {
                Mark(label);
                if (label == normal)
                {
                    owner.EmitOrderedTailMoves([(0, 2)], arguments);
                    EmitRangeTrim(1, 0);
                    var afterProducer = EmitBranchCall(produce, at);
                    EmitProtectedProjectionTail(consume, 0, afterProducer);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    var afterConvert = EmitBranchCall(convert, at);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 1);
                    EmitRangeTrim(1, 0);
                    owner.EmitConstant(template, 0);
                    var afterWrapper = EmitBranchCall(wrap, afterConvert);
                    EmitProtectedProjectionTail(report, 0, afterWrapper);
                }
            }

            EmitBinaryCaseFailure(choice, fallback, 0);

            return true;
        }
    }
}
