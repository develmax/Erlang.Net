using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SingletonPairChoice(
            Atom Accepted,
            Atom Rejected,
            Atom Empty,
            Atom Many,
            int Width,
            Expr.Call Source
        );

        private SingletonPairChoice? ReadSingletonPairChoice(Expr.Call call) =>
            HasOrdinaryClosedTryTarget(call)
                ? ReadSingletonPairChoice(localFunctions[(call.Function, call.Arguments.Count)]) : null;

        private SingletonPairChoice? ReadSingletonPairChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call source, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple single], Tail: null }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom accepted }, Expr.Tuple result] }
                        },
                        {
                            Guard: null, Patterns: [var nil],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom rejected }, Expr.Literal { Value: Atom empty }] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [var first, var second], Tail: { } rest }],
                            Body: Expr.Tuple { Items: [Expr.Literal again, Expr.Literal { Value: Atom many }] }
                        }]
                    }
                } row]
                || row.Patterns.Any(IsWildcard) || !IndependentVariables(row.Patterns.Concat(single.Items)) || single.Items.Any(IsWildcard)
                || !IsEmptyListPattern(nil) || !IsWildcard(first) || !IsWildcard(second) || !IsWildcard(rest)
                || accepted.Equals(rejected) || !rejected.Equals(again.Value) || empty.Equals(many)
                || !MatchesVariables(result.Items, single.Items.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(source.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !HasOrdinaryClosedTryTarget(source)
                || !owner.HasRecursiveTupleListResult(
                    source,
                    localFunctions,
                    single.Items.Count,
                    null,
                    allowNonReturning: true
                ))
            {
                return null;
            }

            return new(
                accepted,
                rejected,
                empty,
                many,
                single.Items.Count,
                source
            );
        }

        private bool TryEmitSingletonPairChoice(FunctionDefinition function)
        {
            if (ReadSingletonPairChoice(function) is not { } result)
            {
                return false;
            }

            // All normal producer exits yield proper lists of exact-width
            // tuples. Reconstructing the matched tuple would be redundant.
            int multiple = Label();
            int empty = Label();
            EmitFrameAllocation(function.Arity, 0);
            EmitBranchCall(result.Source, location);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(IsNil, LabelTag, multiple);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitProtectedPair(AtomTag, owner.Intern(result.Accepted.Name), 1);
            owner.EmitFrameReturn(0);
            Mark(multiple);
            owner.EmitConstant(new TupleTerm([result.Rejected, result.Many]), 0);
            owner.EmitFrameReturn(0);
            Mark(empty);
            owner.EmitConstant(new TupleTerm([result.Rejected, result.Empty]), 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitSingletonFieldRetry(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal success, Erlang.Pattern.Tuple payload]
                            }], Body: Expr.Tuple { Items: [Expr.Literal sameTag, Expr.Variable field] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal rejected, Erlang.Pattern.Literal { Value: Atom retry }]
                            }], Body: Expr.Call fallback
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal other, Erlang.Pattern.Variable reason]
                            }], Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable preserved] }
                        }]
                    }
                } row]
                || !IndependentVariables(row.Patterns.Concat(payload.Items)) || !IndependentVariables(row.Patterns, reason)
                || IsWildcard(reason) || preserved.Name != reason.Name
                || ReadSingletonPairChoice(query) is not { } choice || payload.Items.Count != choice.Width
                || !choice.Accepted.Equals(success.Value) || !choice.Accepted.Equals(sameTag.Value)
                || !choice.Rejected.Equals(rejected.Value) || !choice.Rejected.Equals(other.Value) || !choice.Rejected.Equals(tag.Value)
                || !choice.Empty.Equals(retry) && !choice.Many.Equals(retry)
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int selected = Array.FindIndex(payload.Items.ToArray(), item =>
                item is Erlang.Pattern.Variable input && !IsWildcard(input) && input.Name == field.Name);
            if (selected < 0 || !DistinctBindings(inputs) || query.Arguments.Count > inputs.Length
                || !MatchesVariables(query.Arguments, inputs[..query.Arguments.Count]) || !MatchesVariables(fallback.Arguments, inputs))
            {
                return false;
            }

            int rejectedLabel = Label();
            int returnOriginal = Label();
            EmitBranchFrame(function.Arity, 0);
            var at = EmitBranchCall(query, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitAtomTest(1, choice.Accepted.Name, rejectedLabel);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(2, selected, 0);
            owner.EmitProtectedPair(AtomTag, owner.Intern(choice.Accepted.Name));
            owner.EmitFrameReturn(function.Arity);
            Mark(rejectedLabel);
            owner.EmitAtomTest(
                2,
                retry.Name,
                returnOriginal,
                AtomTypeBits
            );
            for (int i = function.Arity - 1; i >= 0; i--)
            {
                Load(function.Arity - 1 - i, i);
            }
            EmitRetiredBranch(fallback, function.Arity, at);
            Mark(returnOriginal);
            owner.EmitFrameReturn(function.Arity);

            return true;
        }
    }
}
