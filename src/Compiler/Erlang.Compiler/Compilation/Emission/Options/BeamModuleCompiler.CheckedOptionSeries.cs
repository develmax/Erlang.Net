using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedOptionInput(Expr.Call Call, Term Key, Term Default);

        private CheckedOptionInput? ReadCheckedOptionInput(Expr.Call call, string input)
        {
            if (call.Arguments is not [var key, Expr.Variable options, var fallback] || options.Name != input
                || !TryResolveOrdinaryCallTarget(call, out var module)
                || !TryFoldSourceConstant(key, out var tag) || !TryFoldSourceConstant(fallback, out var other))
            {
                return null;
            }

            return new(call with
            {
                Module = module
            }, tag, other);
        }

        private bool ProducesMembershipInteger(Expr.Call call) =>
            HasOrdinaryClosedTryTarget(call)
            && ReadMembershipDefault(localFunctions[(call.Function, call.Arguments.Count)]) is not null;

        private bool TryEmitCheckedOptionSeries(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call read },
                        Expr.Match { Pattern: Erlang.Pattern.Variable flag, Value: Expr.Call select },
                        Expr.Match { Pattern: Erlang.Pattern.Variable checkedValue, Value: Expr.Call convert },
                        Expr.Match
                        {
                            Pattern: var pattern,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Variable condition,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.ExactEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Integer limit }
                                    }
                                } gate]
                            } start
                        } match,
                        Expr.Call apply,
                        Expr.Call { Arguments.Count: 0 } result
                    ]
                    }
                }]
                || !DistinctBindings(
                    input,
                    left,
                    flag,
                    checkedValue
                )
                || !IsDirectStateBif(guard, AutoImportNames.IsList, input.Name)
                || ReadCheckedOptionInput(read, input.Name) is not { } first
                || ReadCheckedOptionInput(select, input.Name) is not { } second
                || !MatchesVariables(convert.Arguments, left) || !ProducesMembershipInteger(convert)
                || flag.Name != condition.Name || tested.Name != checkedValue.Name
                || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 0 } record
                || !TryResolveOrdinaryCallTarget(start, out var startModule)
                || !MatchesVariables(apply.Arguments, checkedValue) || !TryResolveOrdinaryCallTarget(apply, out var update)
                || !TryResolveOrdinaryCallTarget(result, out var tail))
            {
                return false;
            }

            // Keep the source until the second lookup. Its slot is then
            // available for the first result and finally the condition.
            EmitProjectionTest(IsList, 0, failure);
            EmitGeneralFrame(1, 1, 2);
            SaveOutgoingX(0, 1);
            owner.EmitOrderedTailMoves([(1, 0)], [(0, first.Key), (2, first.Default)]);
            var at = EmitBranchCall(first.Call, location);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            owner.EmitIndependentCallMoves([(0, second.Key), (2, second.Default)]);
            at = EmitBranchCall(second.Call, at);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(convert, at);
            SaveOutgoingX(0, 0);

            int yes = Label();
            int no = Label();
            int ready = Label();
            int invalid = Label();
            int mismatch = Label();
            owner.Op(SelectValue, YRegisterTag, 1);
            owner.EmitMembershipSelectTable(invalid, [(Term.A(ErlangBooleanAtoms.False), no), (Term.A(ErlangBooleanAtoms.True), yes)]);
            Mark(yes);
            EmitTotalBinaryBif(
                ErlangOperators.ExactEqual,
                () => owner.EmitTypedRegister(0, IntegerTypeBits),
                () => owner.LiteralOperand(limit)
            );
            JumpTo(ready);
            Mark(no);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            Mark(ready);

            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            var previous = EmitBranchCall(start with
            {
                Module = startModule
            }, at);
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                mismatch
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            previous = EmitBranchCall(apply with
            {
                Module = update
            }, previous);
            EmitPreparedFrameTail(new EntryCall(
                result,
                tail,
                [],
                []
            ), previous, 0);

            // Invalid andalso never reaches the trim. Use the original
            // condition in its error tuple, before invoking the consumer.
            Mark(invalid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(Term.A(ErlangErrorReasons.BadArgument));
            owner.Operand(YRegisterTag, 1);
            int gateLine = gate.PreprocessorLine != 0 ? gate.PreprocessorLine : gate.SourceLine;
            if (gateLine != 0 && gateLine != start.SourceLine)
            {
                owner.EmitLine(new(gate.PreprocessorFile ?? start.PreprocessorFile, gateLine));
            }
            else
            {
                owner.EmitCallLine(start, at);
            }
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 2);

            Mark(mismatch);
            if (match.SourceLine != 0 && match.SourceLine != start.SourceLine)
            {
                owner.EmitLine(new(match.PreprocessorFile ?? start.PreprocessorFile, match.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
