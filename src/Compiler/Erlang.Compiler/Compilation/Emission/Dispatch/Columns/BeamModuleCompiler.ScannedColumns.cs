using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool BindColumnCall(ref Expr.Call call)
        {
            if (call is { Function: AutoImportNames.ListToAtom or AutoImportNames.BinaryToList, Arguments.Count: 1 }
                && owner.ResolvesErlangBif(call))
            {
                call = call with
                {
                    Module = ErlangModuleNames.Module
                };

                return true;
            }

            return BindActionCall(ref call) && (call.Module is not null || HasOrdinaryClosedTryTarget(call));
        }

        private bool ReadSplitConstants(Expr.Call split, out List<(int, Term)> constants)
        {
            constants = [];
            foreach (var arg in split.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(arg, out var literal))
                {
                    return false;
                }

                constants.Add((constants.Count + 1, literal));
            }

            return true;
        }

        // A second cons rules out the singleton alternative even when
        // the remaining tail is improper. Keep the original selector in
        // X0 until the length tests have succeeded.
        private bool TryEmitScannedColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, ..] } split, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable text], Tail: null }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable tokens, ..] } shape,
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: Expr.Variable value, Right: var suffix
                                        } append]
                                    } scan
                                } first,
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable result] },
                                    Value: Expr.Call parse
                                } second,
                                    Expr.Tuple { Items: [Expr.Call convert, Expr.Variable output] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable other], Tail: null }],
                            Body: Expr.Tuple { Items: [Expr.Call simple, var defaultValue] }
                        }]
                    } choice
                }]
                || IsWildcard(input) || input.Name != source.Name || !DistinctBindings(
                    input,
                    key,
                    text,
                    tokens,
                    result
                )
                || !DistinctBindings(input, other) || shape.Items.Skip(2).Any(p => !IsWildcard(p))
                || text.Name != value.Name || output.Name != result.Name || !TryFoldSourceConstant(suffix, out var tail)
                || !TryFoldSourceConstant(defaultValue, out var fallback)
                || !MatchesVariables(parse.Arguments, tokens) || !MatchesVariables(convert.Arguments, key)
                || !MatchesVariables(simple.Arguments, other)
                || !BindColumnCall(ref split) || !BindColumnCall(ref scan) || !BindColumnCall(ref parse)
                || !BindColumnCall(ref convert) || !BindColumnCall(ref simple))
            {
                return false;
            }

            if (!ReadSplitConstants(split, out var constants))
            {
                return false;
            }

            int one = Label();
            int wrongResult = Label();
            int wrongTokens = Label();
            int improper = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            owner.EmitIndependentCallMoves(constants);
            var at = EmitBranchCall(split, location);
            owner.EmitNonemptyList(0, improper);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                XRegisterTag,
                1
            );
            owner.EmitNonemptyList(1, one);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, improper);
            owner.EmitConstant(tail, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var next = EmitBranchCall(FoldAppendCall(append), at);
            next = EmitBranchCall(scan, next);
            EmitDetailRecordTest(
                0,
                shape.Items.Count,
                ok,
                wrongTokens
            );
            owner.EmitTuplePart(0, 1, 0);
            next = EmitBranchCall(parse, next);
            SaveOutgoingX(0, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                wrongResult
            );
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            EmitBranchCall(convert, next);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(one);
            owner.EmitNilTest(XRegisterTag, 1, improper);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(simple, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(fallback);
            owner.EmitFrameReturn(0);
            EmitBinaryDetailBadMatch(wrongResult, second, parse);
            EmitBinaryDetailBadMatch(wrongTokens, first, scan);
            EmitBinaryCaseFailure(choice, improper, 0);

            return true;
        }

        // End the protected region at the return from the selector. Both
        // branches and the result consumers execute outside the try block.
        private bool TryEmitProtectedResultColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call { Arguments.Count: 0 } prepare },
                    Expr.Try
                        {
                            After: null,
                            Body: Expr.Call { Arguments: [Expr.Variable argument, Expr.Call { Arguments.Count: 0 } build, var setting] } invoke,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable value, _, ..] } shape],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple
                                        { Items: [Erlang.Pattern.Variable command, Erlang.Pattern.Variable options] },
                                        Value: Expr.Call process
                                    } split,
                                    Expr.Case
                                    {
                                        Value: Expr.Call { Arguments: [Expr.Call convert] } finish,
                                        Clauses: [
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                                            { Items: [Erlang.Pattern.Literal { Value: Atom reason }, Erlang.Pattern.Variable msg] }],
                                            Body: Expr.Tuple { Items: [Expr.Literal returned, Expr.Variable same] }
                                        },
                                        {
                                            Guard: null, Patterns: [Erlang.Pattern.Variable other],
                                            Body: Expr.Tuple { Items: [Expr.Variable selected, Expr.Variable accepted] }
                                        }]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable error] }],
                                Body: Expr.Tuple { Items: [var errorTag, Expr.Call describe] }
                            }],
                            Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom exceptionClass },
                                Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                    Erlang.Pattern.Literal { Value: Atom exceptionTag }, Erlang.Pattern.Variable caught]
                                    }, var anyStack]
                                }],
                                Body: Expr.Tuple { Items: [var caughtTag, Expr.Variable extracted] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                var anyClass, Erlang.Pattern.Variable why, Erlang.Pattern.Variable trace]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                    Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable text, Value: Expr.Call
                                        { Arguments: [var template, Expr.List { Tail: null } arguments] } format
                                    },
                                    Expr.Tuple { Items: [var fallbackTag, Expr.Call flatten] }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    context,
                    value,
                    command,
                    options,
                    msg
                ) || !DistinctBindings(
                    context,
                    value,
                    command,
                    options,
                    other
                )
                || !DistinctBindings(context, error) || !DistinctBindings(context, caught)
                || !DistinctBindings(
                    context,
                    why,
                    trace,
                    text
                ) || !IsWildcard(anyStack) || !IsWildcard(anyClass)
                || shape.Items.Skip(2).Any(p => !IsWildcard(p)) || argument.Name != context.Name || caught.Name != extracted.Name
                || !reason.Equals(returned.Value) || msg.Name != same.Name || selected.Name != command.Name || accepted.Name != other.Name
                || !MatchesVariables(process.Arguments, value) || !MatchesVariables(convert.Arguments, options)
                || !MatchesVariables(describe.Arguments, error) || !MatchesVariables(arguments.Items, why, trace)
                || !MatchesVariables(flatten.Arguments, text) || !TryFoldSourceConstant(setting, out var settings)
                || !TryFoldSourceConstant(errorTag, out var failureResult) || !TryFoldSourceConstant(caughtTag, out var knownResult)
                || !TryFoldSourceConstant(fallbackTag, out var formattedResult) || !TryFoldSourceConstant(template, out var pattern)
                || !BindColumnCall(ref prepare) || !BindColumnCall(ref build) || !BindColumnCall(ref invoke)
                || !BindColumnCall(ref process) || !BindColumnCall(ref finish) || !BindColumnCall(ref convert)
                || !BindColumnCall(ref describe) || !BindColumnCall(ref format) || !BindColumnCall(ref flatten))
            {
                return false;
            }

            int ok = Label();
            int keep = Label();
            int failed = Label();
            int handler = Label();
            int general = Label();
            int mismatch = Label();
            int unmatched = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(prepare, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            at = EmitBranchCall(build, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(settings, 2);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            var boundary = EmitBranchCall(invoke, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitTupleArityDispatch(unmatched, [(2, failed), (shape.Items.Count, ok)]);
            Mark(ok);
            Unpack(success);
            at = EmitBranchCall(process, boundary);
            owner.EmitTupleCheck(0, 2, mismatch);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            owner.EmitTuplePart(0, 1, 0);
            at = EmitBranchCall(convert, at);
            EmitBranchCall(finish, at);
            EmitDetailRecordTest(
                0,
                2,
                reason,
                keep
            );
            owner.EmitFrameReturn(2);
            Mark(keep);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            Mark(failed);
            Unpack(failure);
            EmitBranchCall(describe, boundary);
            Wrap(failureResult, 2, false);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            SaveOutgoingX(1, 1);
            owner.EmitAtomTest(
                0,
                exceptionClass.Name,
                general,
                AtomTypeBits
            );
            EmitDetailRecordTest(
                1,
                2,
                exceptionTag,
                general
            );
            Wrap(knownResult, 2, true);
            Mark(general);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(pattern, 0);
            at = EmitBranchCall(format, location);
            EmitBranchCall(flatten, at);
            Wrap(formattedResult, 0, false);
            EmitBinaryDetailBadMatch(mismatch, split, process);
            Mark(unmatched);
            owner.EmitLine(CallLocation(invoke, location));
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;

            void Unpack(Atom tag)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, tag.Name, unmatched);
                owner.EmitTuplePart(0, 1, 0);
            }

            void Wrap(Term key, int slots, bool project)
            {
                EmitOwnedRecordHeap(3, project ? 0 : 1);
                if (project)
                {
                    owner.EmitTuplePart(
                        1,
                        1,
                        0,
                        YRegisterTag
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
