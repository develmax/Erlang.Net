using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedConfiguration(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable address, Erlang.Pattern.Variable port, Erlang.Pattern.Variable config],
                    Body: Expr.Try
                    {
                        Body: Expr.Call query, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable mode], Body: Expr.Case
                                {
                                    Value: Expr.Call initialize,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Sequence
                                        {
                                            Items: [
                                    Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Literal { Value: Atom ready },
                                        Erlang.Pattern.Variable descriptor]
                                                }, Value: Expr.Call resolve
                                            } required, var option,
                                    Expr.Case
                                            {
                                                Value: Expr.Call open, Clauses: [
                                                {
                                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                    {
                                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom found }, Erlang.Pattern.Variable resource]
                                                    }],
                                                    Body: Expr.Sequence
                                                    {
                                                        Items: [
                                                Expr.Match
                                                        {
                                                            Pattern: Erlang.Pattern.Variable remaining, Value: Expr.Call
                                                            { Arguments: [Expr.Literal key, Expr.Variable settings] } remove
                                                        },
                                                Expr.Match
                                                        {
                                                            Pattern: Erlang.Pattern.Tuple
                                                            {
                                                                Items: [
                                                    Erlang.Pattern.Variable selected, var ignored]
                                                            }, Value: Expr.Call inspect
                                                        } pair,
                                                Expr.Tuple
                                                        {
                                                            Items: [Expr.Variable value, Expr.List
                                                            {
                                                                Items: [Expr.Tuple
                                                                {
                                                                    Items: [
                                                    Expr.Literal name, Expr.Variable number]
                                                                }], Tail: Expr.Variable rest
                                                            },
                                                    Expr.Variable result]
                                                        }]
                                                    }
                                                },
                                                {
                                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                    {
                                                        Items: [
                                            Erlang.Pattern.Literal { Value: Atom denied }, Erlang.Pattern.Variable reason]
                                                    }], Body: var failed
                                                }]
                                            } choice]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                    Erlang.Pattern.Literal { Value: Atom rejected }, Erlang.Pattern.Variable cause]
                                        }], Body: var invalid
                                    }]
                                } initial
                            }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            var any, Erlang.Pattern.Variable error, var stack]
                                }], Body: var exception
                            }]
                    }
                }]
                || !DistinctBindings(
                    address,
                    port,
                    config,
                    mode,
                    cause
                ) || !DistinctBindings(
                    address,
                    port,
                    config,
                    error
                )
                || !IsWildcard(any) || !IsWildcard(stack) || !IsWildcard(ignored)
                || !MatchesVariables(query.Arguments, config) || !MatchesVariables(initialize.Arguments, mode)
                || !MatchesVariables(resolve.Arguments, port) || ReadConstantOption(option, config) is not { } setting
                || !DistinctBindings(
                    address,
                    port,
                    config,
                    mode,
                    descriptor,
                    setting.Value,
                    resource,
                    remaining,
                    selected
                )
                || !DistinctBindings(
                    address,
                    port,
                    config,
                    mode,
                    descriptor,
                    setting.Value,
                    reason
                )
                || !MatchesVariables(
                    open.Arguments,
                    mode,
                    address,
                    port,
                    descriptor,
                    setting.Value
                ) || found.Equals(denied)
                || settings.Name != config.Name || !MatchesVariables(inspect.Arguments, mode, resource)
                || selected.Name != value.Name || selected.Name != number.Name || rest.Name != remaining.Name || result.Name != resource.Name
                || ReadNestedTagResult(failed, reason) is not { } failure || ReadNestedTagResult(invalid, cause) is not { } bad
                || ReadNestedTagResult(exception, error) is not { } caught
                || new[] { query, initialize, resolve, open, remove, inspect }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int continueWithOptions = Label();
            int create = Label();
            int reject = Label();
            int handler = Label();
            int wrongPair = Label();
            int malformed = Label();
            int missing = Label();
            int unexpected = Label();
            EmitBranchFrame(3, 1, 1);
            owner.Op(TryEnter, YRegisterTag, 4);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(query, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnd, YRegisterTag, 4);
            at = EmitBranchCall(initialize, at);
            owner.Op(IsTuple, LabelTag, continueWithOptions);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, unexpected);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(rejected);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitLookupTag(bad.Inner, 0);
            EmitLookupTag(bad.Outer, 0);
            owner.EmitFrameReturn(5);
            Mark(continueWithOptions);
            owner.EmitAtomTest(0, ok.Name, unexpected);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(resolve, at);
            SaveOutgoingX(0, 4);
            owner.Op(IsTaggedTuple, LabelTag, missing);
            if (CanUseEntryTypeFacts() && resolve.Module is null && !owner.IsDeclaredNative((resolve.Function, 1))
                && localFunctions.TryGetValue((resolve.Function, 1), out var producer)
                && ReadNestedOption(producer) is { Bypass: TupleTerm, Missing: TupleTerm })
            {
                owner.EmitTypedRegister(0, TupleTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(ready);
            at = EmitConstantOption(setting, 1, at);
            owner.EmitTuplePart(
                4,
                1,
                3,
                YRegisterTag
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.EmitSlotKills([2, 3, 4]);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(open, at);
            EmitTupleArityGuard(0, 2, malformed);
            EmitRegisterCaseTagSelection([(denied, reject), (found, create)], malformed, savedPayload: 4);
            Mark(create);
            ReloadOutgoingY(1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(remove, at);
            ReloadOutgoingY(0, 2);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(4, 1);
            EmitRangeTrim(3, 2);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(inspect, at);
            EmitTupleArityGuard(0, 2, wrongPair);
            EmitOwnedRecordHeap(3 + ConsHeapWords + 4, 1);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(name.Value);
            owner.Operand(XRegisterTag, 0);
            EmitWithSavedTail(1, 0, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(reject);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(failure.Inner);
            owner.Operand(YRegisterTag, 4);
            EmitLookupTag(failure.Outer, 0);
            owner.EmitFrameReturn(5);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 4);
            EmitNestedTagResult(caught, 1, 5);
            Mark(wrongPair);
            owner.EmitArithmeticLine(pair.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(malformed);
            EmitCaseEnd(CaseSourceLocation(choice));
            Mark(missing);
            if (required.SourceLine != 0)
            {
                owner.EmitLine(new(required.PreprocessorFile ?? location.File, required.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(unexpected);
            EmitCaseEnd(CaseSourceLocation(initial));

            return true;
        }
    }
}
