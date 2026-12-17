using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedPairRoute(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, var options] } open, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom error },
                            Erlang.Pattern.Variable problem]
                                }], Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal outer, Expr.Tuple
                                    {
                                        Items: [Expr.Variable context, Expr.Call format]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.Variable handle]
                                }], Body: Expr.Try
                                {
                                    After: null, Clauses.Count: 0, Body: var body,
                                    Catches: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } exception, var stack]
                                            }],
                                            Body: Expr.Sequence
                                            {
                                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable path, Value: Expr.Call map },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable intermediate, Value: var constructed }, var result]
                                            }
                                        }]
                                }
                            }]
                        } choice
                    }]
                || kind.Name is not (ErlangExceptionClasses.Throw or ErlangExceptionClasses.Exit or ErlangExceptionClasses.Error)
                || error.Equals(ok) || !IsWildcard(stack) || exception.Items.Count >= FirstReservedXRegister
                || !DistinctBindings(input, problem) || !DistinctBindings(
                    input,
                    handle,
                    path,
                    intermediate
                )
                || !IndependentVariables(
                    exception.Items.Skip(1),
                    input,
                    handle,
                    path,
                    intermediate
                )
                || !LocalFunctionEntries.Walk(result).Any(value => value is Expr.Variable use && use.Name == intermediate.Name)
                || !MatchesVariables(format.Arguments, problem) || !MatchesVariables(map.Arguments, input)
                || context.Name != input.Name || source.Name != input.Name || !TryFoldSourceConstant(options, out var flags))
                return false;

            while (body is Expr.Block block)
                body = block.Body;

            if (body is not Expr.Call { Arguments: [Expr.Variable stream, ..] } read || stream.Name != handle.Name
                || !new[] { open, format, map, read }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            var args = new List<Term>();
            foreach (var value in read.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(value, out var arg))
                    return false;

                args.Add(arg);
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [path.Name] = 0 };
            var fields = new List<int>();
            for (int i = 1; i < exception.Items.Count; i++)
            {
                if (exception.Items[i] is Erlang.Pattern.Variable key && !IsWildcard(key))
                {
                    fields.Add(i);
                    inputs.Add(key.Name, fields.Count);
                }
            }

            if (ReadCallArgumentConstructions(
                [result],
                -1,
                new Dictionary<string, int>(),
                inputs: inputs,
                bindings: [(intermediate.Name, constructed)]
            ) is not { } recover)
                return false;

            int failure = Label();
            int rejected = Label();
            int propagate = Label();
            int caught = Label();
            int accepted = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(flags, 1);
            var at = EmitBranchCall(open, location);
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitTagPair(
                1,
                ok,
                accepted,
                error,
                rejected,
                failure
            );
            Mark(accepted);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            if (args.Count > 0)
                owner.EmitConstant(args[0], 1);

            owner.MoveToX0(XRegisterTag, 2);
            for (int i = 1; i < args.Count; i++)
                owner.EmitConstant(args[i], i + 1);

            EmitBranchCall(read, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 1);
            SaveOutgoingX(1, 1);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            EmitDetailRecordTest(
                1,
                exception.Items.Count,
                tag,
                propagate
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitBranchCall(map, at);
            EmitOwnedRecordHeap(recover.Constructions.Sum(item => item.HeapWords), 1);
            for (int i = 0; i < fields.Count; i++)
                EmitSavedRecordField(0, fields[i], i + 1);

            EmitCallArgumentConstructions(recover, -1, heapChecked: true);
            owner.EmitFrameReturn(1);
            EmitUncaughtException(propagate);
            Mark(rejected);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(format, at);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            EmitMatchPair(outer.Value);
            owner.EmitFrameReturn(2);
            EmitBooleanCaseFailure(failure, CaseSourceLocation(choice));

            return true;
        }
    }
}
