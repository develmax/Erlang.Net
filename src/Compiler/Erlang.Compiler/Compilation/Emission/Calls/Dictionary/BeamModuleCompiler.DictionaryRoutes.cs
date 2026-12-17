using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListTest(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || !CanUseEntryTypeFacts())
            {
                return false;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [var empty], Body: Expr.Literal initial },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable unused }],
                    Body: Expr.Variable read
                }]
                && IsEmptyListPattern(empty) && IndependentVariables(tuple.Items.Skip(1), unused)
                && ReadTupleListProjection(tuple, read) is { Tag: { } tag, Field: int position } shape)
            {
                int nil = Label();
                owner.EmitNonemptyList(0, nil);
                owner.Op(GetHead, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    tag,
                    shape.Arity
                );
                owner.EmitTuplePart(1, position, 0);
                owner.instructions.WriteByte(Return);
                Mark(nil);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                owner.EmitLiteralReturn(initial.Value);

                return true;
            }

            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable threshold, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple record],
                        Tail: Erlang.Pattern.Variable tail
                    }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual
                        or ErlangOperators.Less or ErlangOperators.Greater, Left: Expr.Variable a, Right: Expr.Variable b
                    } order,
                    Body: Expr.Call next
                },
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable fallback], Body: Expr.Variable original }]
                || !IndependentVariables([ignored], fallback) || !DistinctBindings(threshold, tail)
                || !IndependentVariables(record.Items.Skip(1), threshold, tail) || original.Name != fallback.Name
                || IsWildcard(fallback) || !MatchesVariables(next.Arguments, threshold, tail)
                || !TryResolveOrdinaryCallTarget(next, out _) || (a.Name == threshold.Name) == (b.Name == threshold.Name)
                || ReadTupleListProjection(record, a.Name == threshold.Name ? b : a) is not { Tag: { } name, Field: int offset } row)
            {
                return false;
            }

            bool reversed = order.Operator is ErlangOperators.Greater or ErlangOperators.LessOrEqual;
            bool strict = order.Operator is ErlangOperators.Less or ErlangOperators.Greater;
            bool projectedFirst = (a.Name != threshold.Name) != reversed;
            int keep = Label();
            owner.EmitNonemptyList(1, keep);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                2,
                name,
                row.Arity
            );
            owner.EmitTuplePart(2, offset, 2);
            owner.Op(strict ? IsLess : IsGreaterOrEqual, LabelTag, keep);
            owner.Operand(XRegisterTag, projectedFirst ? 2 : 0);
            owner.Operand(XRegisterTag, projectedFirst ? 0 : 2);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            EmitPreparedTail(next, location);
            Mark(keep);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitDictionaryRoutes(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.IsInlineFailure || function.Arity != 2 || !CanUseEntryTypeFacts())
            {
                return false;
            }

            if (function.Clauses is [
                { Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Literal equal },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable arg, Erlang.Pattern.Variable ignored],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } read, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: Expr.Literal same },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Call
                            {
                                Arguments: [
                                Expr.Fun { SelfName: null } predicate,
                                Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal other] } get]
                            } consume
                        }]
                    }
                }]
                && !IsWildcard(a) && a.Name == b.Name && !IsWildcard(arg) && IndependentVariables([ignored], arg)
                && IsWildcard(any) && TermOrder.Compare(equal.Value, same.Value, exact: true) == 0
                && owner.ResolvesErlangBif(read) && owner.ResolvesErlangBif(get)
                && TryResolveOrdinaryCallTarget(consume, out _))
            {
                var bindings = new Dictionary<string, Term>(StringComparer.Ordinal) { [arg.Name] = Nil.Value };
                if (!IsWildcard(ignored))
                {
                    bindings.Add(ignored.Name, Nil.Value);
                }
                try
                {
                    var captures = ClosureCaptures.Capture(predicate, bindings);
                    if (captures.Count != 1 || !captures.ContainsKey(arg.Name))
                    {
                        return false;
                    }
                }
                catch (NotSupportedException)
                {
                    return false;
                }

                int done = Label();
                int test = Label();
                owner.Op(ExactNotEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitDictionaryLookup(1, key.Value);
                owner.Op(ExactEqualTest, LabelTag, test);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(sentinel.Value);
                Mark(done);
                owner.EmitLiteralReturn(equal.Value);
                Mark(test);
                var prior = variables;
                variables = new Dictionary<string, int>(StringComparer.Ordinal);
                EmitGeneralClosure(predicate, captureRegisters: new Dictionary<string, int>(StringComparer.Ordinal) { [arg.Name] = 0 });
                variables = prior;
                owner.EmitDictionaryLookup(1, other.Value);
                EmitPreparedTail(consume, location);

                return true;
            }

            if (function.Clauses.Count < 2)
            {
                return false;
            }
            var routes = new Dictionary<Atom, Action>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value],
                        Body: Expr.Call { Arguments: [Expr.Variable argument, Expr.Literal literal, Expr.Call source] } next
                    }
                    || routes.ContainsKey(tag) || IsWildcard(value) || argument.Name != value.Name
                    || !TryResolveOrdinaryCallTarget(next, out _))
                {
                    return false;
                }
                if (source is { Function: AutoImportNames.Get, Arguments: [Expr.Literal lookup] }
                    && owner.ResolvesErlangBif(source))
                {
                    routes.Add(
                        tag,
                        () =>
                    {
                        owner.EmitDictionaryLookup(2, lookup.Value);
                        owner.MoveToX0(XRegisterTag, 1);
                        owner.EmitConstant(literal.Value, 1);
                        EmitPreparedTail(next, location);
                    }
                    );
                }
                else if (source.Arguments is [Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal input] } nested]
                    && owner.ResolvesErlangBif(nested) && TryResolveOrdinaryCallTarget(source, out _))
                {
                    routes.Add(
                        tag,
                        () =>
                    {
                        EmitFrameAllocation(2, 1);
                        SaveOutgoingX(1, 0);
                        owner.EmitDictionaryLookup(0, input.Value);
                        var at = EmitBranchCall(source, location);
                        owner.EmitConstant(literal.Value, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                        ReloadOutgoingY(0, 0);
                        EmitBranchTail(next, 1, at);
                    }
                    );
                }
                else
                {
                    return false;
                }
            }

            var branches = routes.OrderByDescending(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            owner.EmitMembershipSelect(0, failure, branches.Reverse().Select(pair => ((Term)pair.Key, pair.Entry)));
            foreach (var branch in branches)
            {
                Mark(branch.Entry);
                branch.Value();
            }

            return true;
        }
    }
}
