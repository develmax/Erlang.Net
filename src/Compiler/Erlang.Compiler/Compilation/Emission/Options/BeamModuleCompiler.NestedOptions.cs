using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedOption(
            Expr.Call Format,
            Term Prefix,
            Expr.Binary Append,
            Expr.Call Build,
            Expr.Call Lookup,
            Atom Found,
            Expr.Call Convert,
            Atom Valid,
            Atom Error,
            Term Detail,
            Term Missing,
            Term Special,
            Term Bypass
        );

        private NestedOption? ReadNestedOption(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: var initial },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                            {
                                Arguments: [
                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                    Right: Expr.Call format
                                } append]
                            } build
                        },
                    Expr.Case
                        {
                            Value: Expr.Call query, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom ok },
                            Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable item] }] }]
                                }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Catch { Operand: Expr.Call parse }, Clauses: [
                                    {
                                        Guard: var guard, Patterns: [Erlang.Pattern.Variable converted], Body: Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Literal { Value: Atom success }, Expr.Variable result]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [var any], Body: Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Literal { Value: Atom error }, Expr.Tuple
                                            {
                                                Items: [
                                        Expr.Literal detail, Expr.Variable rejected]
                                            }]
                                        }
                                    }]
                                }
                            },
                            { Guard: null, Patterns: [var other], Body: var fallback }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    bound,
                    item,
                    converted
                ) || !MatchesVariables(format.Arguments, input)
                || !MatchesVariables(query.Arguments, bound) || !MatchesVariables(parse.Arguments, item)
                || !IsUnaryBif(guard, AutoImportNames.IsInteger, converted) || converted.Name != result.Name
                || !IsWildcard(any) || !IsWildcard(other) || rejected.Name != item.Name
                || !AttributeLiteral.TryNormalizeConstant(fallback, out var missing)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var bypass)
                || new[] { format, build, query, parse }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            return new(
                format,
                prefix.Value,
                append,
                build,
                query,
                ok,
                parse,
                success,
                error,
                detail.Value,
                missing,
                key.Value,
                bypass
            );
        }

        private bool TryEmitNestedOptions(FunctionDefinition function)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }
            if (function.Arity == 1 && ReadNestedOption(function) is { } option)
            {
                int normal = Label();
                int handler = Label();
                int invalid = Label();
                int missing = Label();
                EmitDecisionIndicator(0, option.Special, normal);
                owner.EmitConstant(option.Bypass, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(normal);
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 2);
                var at = EmitBranchCall(option.Format, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(option.Prefix, 0);
                owner.EmitArithmeticLine(option.Append.SourceLine, ref at);
                EmitAppend();
                at = EmitBranchCall(option.Build, at);
                at = EmitBranchCall(option.Lookup, at);
                owner.EmitCatchTagTest(0, option.Found.Name, missing);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitNonemptyList(0, missing);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitNonemptyList(1, missing);
                owner.EmitListParts(
                    1,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitNilTest(XRegisterTag, 1, missing);
                owner.EmitNilTest(XRegisterTag, 0, missing);
                EnterCatch(1, handler);
                ReloadOutgoingY(0, 0);
                EmitBranchCall(option.Convert, at);
                EndCatch(1, handler);
                owner.Op(IsInteger, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                EmitTaggedRegisterResult(option.Valid);
                owner.EmitFrameReturn(2);
                Mark(invalid);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(option.Detail);
                owner.Operand(YRegisterTag, 0);
                EmitLookupTag(option.Error, 0);
                owner.EmitFrameReturn(2);
                Mark(missing);
                owner.EmitConstant(option.Missing, 0);
                owner.EmitFrameReturn(2);

                return true;
            }

            return TryEmitForwardedOption(function);
        }

        private bool TryEmitForwardedOption(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters,
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable selected]
                        } query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable result] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.OrElse,
                                    Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable input, Right: Expr.Literal limit },
                                    Right: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable actual, Right: Expr.Literal ignored }
                                },
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                    Body: Expr.Call { Module: null, DynamicRemote: false } yes
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                    Body: Expr.Call { Module: null, DynamicRemote: false } no
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable unchanged }]
                    }
                }]
                || !IndependentVariables(parameters) || fallback.Name != unchanged.Name || result.Name != actual.Name
                || !localFunctions.TryGetValue((query.Function, 1), out var producer) || owner.IsDeclaredNative((query.Function, 1))
                || ReadNestedOption(producer) is not { } source || source.Error.Equals(ok) || !source.Valid.Equals(ok)
                || source.Missing is not TupleTerm { Items: [var first, Atom] } || !ok.Equals(first)
                || source.Bypass is not TupleTerm { Items: [var second, Atom] } || !ok.Equals(second)
                || !TryResolveOrdinaryCallTarget(query, out _)
                || !entries.TryGetValue((yes.Function, function.Arity), out int yesEntry)
                || !entries.TryGetValue((no.Function, function.Arity), out int noEntry))
            {
                return false;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            int arg = Array.FindIndex(args, a => a.Name == selected.Name);
            int test = Array.FindIndex(args, a => a.Name == input.Name);
            if (arg < 0 || test < 0 || !DistinctBindings([.. args, result]) || !DistinctBindings([.. args, fallback])
                || !MatchesVariables(yes.Arguments, args) || !MatchesVariables(no.Arguments, args))
            {
                return false;
            }

            int accept = Label();
            int end = Label();
            EmitBranchFrame(args.Length, 0);
            if (arg != 0)
            {
                owner.MoveToX0(XRegisterTag, arg);
            }
            EmitBranchCall(query, location);
            owner.Op(IsTaggedTuple, LabelTag, end);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(ok);
            owner.Op(NumericNotEqualTest, LabelTag, accept);
            owner.Operand(YRegisterTag, args.Length - 1 - test);
            owner.LiteralOperand(limit.Value);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, accept);
            owner.EmitTypedRegister(0, AtomTypeBits | IntegerTypeBits);
            owner.LiteralOperand(ignored.Value);
            Forward(no, noEntry);
            Mark(accept);
            Forward(yes, yesEntry);
            Mark(end);
            owner.EmitFrameReturn(args.Length);

            return true;

            void Forward(Expr.Call call, int entry)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    ReloadOutgoingY(i, args.Length - 1 - i);
                }

                EmitTailLocal(owner.LocalCallTarget(call.Function, args.Length, entry), args.Length, args.Length);
            }
        }
    }
}
