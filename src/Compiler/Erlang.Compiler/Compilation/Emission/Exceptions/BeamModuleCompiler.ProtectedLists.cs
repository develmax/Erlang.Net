using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryReadListProducer(Expr.Call call, out FunctionDefinition producer)
        {
            producer = null!;
            if (call is not { Module: null, DynamicRemote: false, Arguments.Count: 1 }
                || !localFunctions.TryGetValue((call.Function, 1), out var wrapper)
                || owner.IsDeclaredNative((call.Function, 1))
                || wrapper.Clauses is not [{ Body: Expr.Call { Module: null, DynamicRemote: false } tail }]
                || !localFunctions.TryGetValue((tail.Function, tail.Arguments.Count), out var result)
                || owner.IsDeclaredNative((result.Name, result.Arity)))
            {
                return false;
            }

            producer = result;

            return true;
        }

        private bool ProvesNonemptyListResult(Expr.Call call) =>
            TryReadListProducer(call, out var validator) && validator.Arity == 1 && HasProvenListSeed(validator)
            && validator.Clauses.All(row => row.Patterns is [
                AliasPattern { Left: Erlang.Pattern.List { Items.Count: > 0 }, Right: Erlang.Pattern.Variable original }]
                && !IsWildcard(original)
                && (row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body) is Expr.Variable value
                && value.Name == original.Name);

        private CountedListFold? ReadFoldResult(Expr.Call call) =>
            TryReadListProducer(call, out var producer) && producer.Arity == 3 ? ReadCountedListFold(producer) : null;

        private static bool IsListReverse(Expr.Call call) =>
            call is { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false, Arguments.Count: 1 };

        private bool TryEmitProtectedLists(Expr.Case decision, Erlang.Pattern.Variable input, out Action emit)
        {
            emit = null!;
            if (decision is not
                {
                    Value: Expr.Call prepare, Clauses: [_, ..,
                    { Patterns: [Erlang.Pattern.Variable value], Guard: null, Body: Expr.Call finish }]
                }
                || !MatchesVariables(prepare.Arguments, input) || !DistinctBindings(value, input)
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            if (decision.Clauses is [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal item], Tail: null }],
                    Guard: null, Body: Expr.Literal special
                }, _]
                && finish.Arguments is [Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Call drop] } reverse, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                        Guard: null, Body: Expr.List { Items: [Expr.Variable same, Expr.Literal pad], Tail: null }
                    },
                    { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: Expr.Variable unchanged }
                    ]
                }, Expr.Literal mode]
                && IsListReverse(reverse) && MatchesVariables(drop.Arguments, value)
                && TryResolveOrdinaryCallTarget(drop, out _) && single.Name == same.Name && unchanged.Name == other.Name
                && DistinctBindings(input, value, single) && DistinctBindings(input, value, other)
                && ReadFoldResult(prepare) is not null)
            {
                emit = () =>
                {
                    int convert = Label();
                    int ready = Label();
                    int done = Label();
                    var at = EmitBranchCall(prepare, location);
                    owner.Op(ExactEqualTest, LabelTag, convert);
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                    owner.LiteralOperand(new Cons(item.Value, Nil.Value));
                    owner.EmitConstant(special.Value, 0);
                    JumpTo(done);
                    Mark(convert);
                    at = EmitBranchCall(drop, at);
                    at = EmitBranchCall(reverse, at);
                    owner.EmitNonemptyList(0, ready);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.Op(IsNil, LabelTag, ready);
                    owner.EmitTypedRegister(2, ProperListTypeBits);
                    EmitOwnedRecordHeap(ConsHeapWords, 2);
                    owner.Op(PutList, XRegisterTag, 1);
                    owner.LiteralOperand(new Cons(pad.Value, Nil.Value));
                    owner.Operand(XRegisterTag, 0);
                    Mark(ready);
                    owner.EmitConstant(mode.Value, 1);
                    EmitBranchCall(finish, at);
                    Mark(done);
                };

                return true;
            }

            if (decision.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [var first, var second], Tail: null }],
                    Guard: null, Body: Expr.Literal shortValue
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [_, _, _], Tail: null } triple],
                    Guard: null, Body: Expr.Literal mediumValue
                }, _]
                || !IsWildcard(first) || !IsWildcard(second) || !triple.Items.All(IsWildcard)
                || !shortValue.Value.Equals(mediumValue.Value) || !ProvesNonemptyListResult(prepare)
                || finish.Arguments is not [Expr.List
                {
                    Items: [Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            Arguments: [Expr.Call
                            {
                                Function: AutoImportNames.Tl, DynamicRemote: false,
                                Arguments: [Expr.Call inner]
                            } tail]
                        } outer, Expr.Literal flag]
                    } build, Expr.Literal suffix], Tail: null
                }]
                || !MatchesVariables(inner.Arguments, value) || !IsListReverse(inner) || !IsListReverse(outer)
                || !owner.ResolvesErlangBif(tail) || !TryResolveOrdinaryCallTarget(build, out _))
            {
                return false;
            }

            emit = () =>
            {
                int shortList = Label();
                int convert = Label();
                int done = Label();
                var at = EmitBranchCall(prepare, location);
                owner.Op(GetTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitNonemptyList(1, convert);
                owner.Op(GetTail, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.EmitNonemptyList(1, shortList);
                owner.Op(GetTail, XRegisterTag, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Op(IsNil, LabelTag, convert);
                owner.EmitTypedRegister(1, ProperListTypeBits);
                Mark(shortList);
                owner.EmitConstant(shortValue.Value, 0);
                JumpTo(done);
                Mark(convert);
                at = EmitBranchCall(inner, at);
                owner.Op(GetTail, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(outer, at);
                owner.EmitConstant(flag.Value, 1);
                at = EmitBranchCall(build, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(new Cons(suffix.Value, Nil.Value));
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(finish, at);
                Mark(done);
            };

            return true;
        }

        private bool TryEmitBoundedDrop(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal literal], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable result }]
                || IsWildcard(original) || IsWildcard(tail) || original.Name != result.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, tail))
            {
                return false;
            }

            long? minimum = null;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                if (call.Arguments is not [Expr.Variable input])
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (clause.Body is not Expr.Try { Body: Expr.Case { Value: Expr.Call selector, Clauses: var branches } }
                        || !branches.Any(row => row.Patterns is [Erlang.Pattern.Variable binding] && binding.Name == input.Name
                            && !IsWildcard(binding) && HasUnshadowedInvocation(row, call))
                        || ReadFoldResult(selector) is not { } fold || TermOrderLowerBound(fold.Minimum) is not { } lower)
                    {
                        continue;
                    }

                    minimum = Math.Min(minimum ?? lower, lower);

                    return true;
                }

                return false;
            }
            ) || minimum is not { } bound)
            {
                return false;
            }

            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, finish);
            owner.EmitTypedRegister(1, AnyTypeBits, lower: bound);
            owner.LiteralOperand(literal.Value);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(recur, location);
            Mark(finish);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
