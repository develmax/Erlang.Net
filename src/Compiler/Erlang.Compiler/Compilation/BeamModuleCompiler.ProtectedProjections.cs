using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // A try-of comprehension belongs to the success continuation, outside
    // the catch. Extract only closed, non-strict generators over the result.
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractProtectedProjection(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
            || function.Clauses is not [
            {
                Body: Expr.Try
                {
                    After: null,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Variable result], Body: Expr.ListComprehension
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] }] } mapped],
                            Qualifiers: [ComprehensionQualifier.Generator
                            {
                                Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable field, AliasPattern alias] } pair,
                                Source: Expr.Variable input, GeneratorLine: > 0
                            } generator]
                        } query
                    } branch]
                } expression
            } row]
            || result.Name != input.Name || !DistinctBindings(result) || row.Patterns.Any(p => p is not Pattern.Variable)
            || row.Patterns.OfType<Pattern.Variable>().Any(v => v.Name == result.Name)
            || !DistinctBindings(field) || field.Name != key.Name
            || LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
                .Count(e => e is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension) != 1)
            return null;

        Pattern.Variable? bound;
        Pattern? shape;
        if (alias.Right is Pattern.Variable right)
        {
            bound = right;
            shape = alias.Left;
        }
        else
        {
            bound = alias.Left as Pattern.Variable;
            shape = alias.Right;
        }

        if (bound is null || !DistinctBindings(bound, field) || bound.Name != argument.Name
            || shape is not Pattern.List { Items: [var head], Tail: Pattern.Variable tail }
            || head is not Pattern.Variable { Name: VariableScopeNames.Wildcard } || tail.Name != VariableScopeNames.Wildcard)
            return null;

        string name = MappingName(
            function.Name,
            function.Arity,
            0,
            0
        );
        if (declared.Contains((name, 1)))
            return null;

        var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
        var helper = BuildRecursiveMapping(
            name,
            pair,
            mapped,
            []
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true,
            RecursiveGenerator = query
        };
        var apply = new Expr.Call(null, name, [input]) { SourceLine = at.Line, PreprocessorFile = at.File };
        var parent = function with
        {
            Clauses = [row with { Body = expression with { Clauses = [branch with { Body = apply }] } }]
        };
        declared.Add((name, 1));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(name, 1)]);

        return (parent, [(helper, at)]);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedProjections(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity < 1 || function.Arity >= FirstReservedXRegister)
                return false;

            if (function.IsRecursiveListMapper && function.Arity == 1 && !function.IsStrictRecursiveListMapper)
                return TryEmitProtectedGenerator(function);

            return TryEmitTupleInTry(function, failure) || TryEmitProtectedReconstruction(function, failure);
        }

        private bool TryEmitTupleInTry(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Tuple tuple] } call,
                        After: null,
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace] }],
                            Body: var fallback
                        }]
                    } protect
                } row
                ]
                || !IsWildcard(reason) || !IsWildcard(trace) || !TryResolveOrdinaryCallTarget(call, out _)
                || !TryFoldSourceConstant(fallback, out var value) || tuple.Items.Count < 2
                || !IndependentVariables(row.Patterns))
                return false;

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs))
                return false;

            byte? check = null;
            if (row.Guard is not null)
            {
                if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, inputs[0]))
                    check = IsList;
                else if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsPid, inputs[0]))
                    check = IsPid;
                else
                    return false;
            }

            Expr.Call? success = null;
            if (protect.Clauses.Count != 0)
            {
                if (protect.Clauses is not
                    [{ Guard: null, Patterns: [Erlang.Pattern.Variable output], Body: Expr.Call finish }]
                    || IsWildcard(output) || inputs.Any(v => v.Name == output.Name)
                    || !MatchesVariables(finish.Arguments, output) || !TryResolveOrdinaryCallTarget(finish, out _))
                    return false;

                success = finish;
            }

            var terms = new List<Action>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable v)
                {
                    int index = Array.FindIndex(inputs, input => input.Name == v.Name);
                    if (index < 0)
                        return false;

                    terms.Add(() => owner.Operand(XRegisterTag, index));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                    terms.Add(() => owner.LiteralOperand(constant));
                else
                    return false;
            }

            if (check.HasValue)
                EmitProjectionTest(check.Value, 0, failure);

            // All tuple fields are already bound or literals. Nothing that
            // can raise an Erlang exception has crossed the try boundary.
            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(inputs.Length, 1, terms.Count + 1);
            owner.EmitTupleHeader(XRegisterTag, terms.Count);
            foreach (var term in terms)
                term();

            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(call, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            if (success is null)
                owner.EmitFrameReturn(1);
            else
                EmitProtectedProjectionTail(success, 1, at);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(1);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private void EmitProtectedProjectionTail(Expr.Call target, int slots, BeamSourceLocation previous)
        {
            if (target.Module is null && entries.TryGetValue((target.Function, target.Arguments.Count), out int entry))
                EmitTailLocal(owner.LocalCallTarget(target.Function, target.Arguments.Count, entry), target.Arguments.Count, slots);
            else
                EmitBranchTail(target, slots, previous);
        }

        private bool TryEmitProtectedGenerator(FunctionDefinition function)
        {
            if (!function.HasNilTerminatedMapperResult || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var element], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.List { Items: [Expr.Tuple mapped], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest))
                return false;

            if (element is Erlang.Pattern.Variable input && DistinctBindings(input, rest)
                && function.Clauses.Count == 3 && function.Clauses[^1].Body is Expr.Call)
            {
                // No effect or partial operation may cross the recursive call.
                var chain = new List<Expr.Tuple>();
                Expr cursor = mapped;
                int words = 2;
                while (cursor is Expr.Tuple tuple && tuple.Items.Count >= 2 && tuple.Items.SkipLast(1).All(v => v is Expr.Literal))
                {
                    words += tuple.Items.Count + 1;
                    chain.Add(tuple);
                    cursor = tuple.Items[^1];
                }

                if (chain.Count < 2 || cursor is not Expr.Variable held || held.Name != input.Name)
                    return false;

                int end = Label();
                EmitProjectionTest(IsNonemptyList, 0, end);
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(words, 1);
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    var layer = chain[i];
                    owner.EmitTupleHeader(XRegisterTag, layer.Items.Count, 1);
                    foreach (var prefix in layer.Items.SkipLast(1).Cast<Expr.Literal>())
                        owner.LiteralOperand(prefix.Value);

                    if (i == chain.Count - 1)
                        owner.Operand(YRegisterTag, 0);
                    else
                        owner.Operand(XRegisterTag, 1);
                }

                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
                EmitRecursiveListMappingEnd(function, end);

                return true;
            }

            if (function.Clauses.Count != 4 || function.Clauses[^1].Body is not Expr.Call
                || function.Clauses[1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable suffix }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                }
                || !IsWildcard(ignored) || skip.Function != function.Name || !MatchesVariables(skip.Arguments, suffix)
                || element is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, AliasPattern alias] }
                || !TryReadPatternAlias(alias, out var bound, out var shape) || !DistinctBindings(key, bound, rest)
                || shape is not Erlang.Pattern.List { Items: [var h], Tail: Erlang.Pattern.Variable t } || !IsWildcard(h) || !IsWildcard(t)
                || mapped.Items is not [Expr.Variable first, Expr.Call call] || first.Name != key.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || !MatchesVariables(call.Arguments, bound))
                return false;

            int rejected = Label();
            int empty = Label();
            EmitProjectList(
                0,
                1,
                0,
                empty
            );
            EmitTupleArityGuard(1, 2, rejected);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitProjectionTest(IsNonemptyList, 1, rejected);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitBranchCall(call, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(2);
            Mark(rejected);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitProtectedReconstruction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Literal table, Expr.Variable first, Expr.Variable second] } request,
                        Clauses: [], After: null,
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal reason, var trace] }],
                                Body: var recovery
                            }]
                    }
                } row
                ]
                || !IsWildcard(trace) || !TryResolveOrdinaryCallTarget(request, out _))
                return false;

            if (row.Patterns is [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                && DistinctBindings(a, b) && first.Name == a.Name && second.Name == b.Name
                && recovery is Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple pair] }] } retry
                && MatchesVariables(pair.Items, a, b) && TryResolveOrdinaryCallTarget(retry, out _))
            {
                int handler = Label();
                int propagate = Label();
                EmitFrameAllocation(2, 3);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                Enter(2, handler);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ProtectedCall(2, handler, propagate);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                EmitProtectedProjectionTail(retry, 3, location);
                Propagate(propagate);

                return true;
            }

            if (row.Patterns is not [AliasPattern outer] || !TryReadPatternAlias(outer, out var all, out var input)
                || input is not Erlang.Pattern.Tuple { Items: [AliasPattern inner, Erlang.Pattern.Variable n] }
                || !TryReadPatternAlias(inner, out var key, out var tuple)
                || tuple is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable id] }
                || !DistinctBindings(
                    all,
                    n,
                    key,
                    id
                ) || !IndependentVariables(
                    [ignored],
                    all,
                    n,
                    key,
                    id
                )
                || first.Name != key.Name || second.Name != n.Name
                || recovery is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call test },
                        Right: Expr.Call { Arguments: [Expr.Literal options, Expr.Variable checkedValue] } condition
                    },
                    Right: var continuation
                } gate
                || !IsUnaryEntryTest(test, AutoImportNames.IsPid, id) || checkedValue.Name != id.Name
                || !TryResolveOrdinaryCallTarget(condition, out _))
                return false;

            if (continuation is Expr.Block block)
                continuation = block.Body;

            if (continuation is not Expr.Sequence { Items: [Expr.Call effect, Expr.Variable result] }
                || result.Name != n.Name || !TryResolveOrdinaryCallTarget(effect, out _) || !MatchesVariables(effect.Arguments, all))
                return false;

            int caught = Label();
            int no = Label();
            int invalid = Label();
            int yes = Label();
            int raise = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitTupleArityGuard(1, 2, failure);
            EmitFrameAllocation(2, 4);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            SaveRequestField(0, 1, 0);
            Enter(3, caught);
            ReloadOutgoingY(0, 2);
            ProtectedCall(3, caught, raise);
            owner.EmitTuplePart(
                1,
                1,
                0,
                YRegisterTag
            );
            EmitProjectionTest(IsPid, 0, yes);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(1, 2);
            owner.EmitConstant(options.Value, 0);
            var at = EmitBranchCall(condition, location);
            owner.EmitAtomSelection(
                0,
                invalid,
                ErlangBooleanAtoms.False,
                no,
                ErlangBooleanAtoms.True,
                yes
            );
            Mark(no);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(Term.A(ErlangErrorReasons.BadArgument), 0);
            owner.EmitArithmeticLine(gate.SourceLine, ref at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 4);
            Mark(yes);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Propagate(raise);

            return true;

            void Enter(int token, int handler)
            {
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, handler);
            }

            void ProtectedCall(int token, int handler, int propagate)
            {
                owner.EmitConstant(table.Value, 0);
                EmitBranchCall(request, location);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.EmitFrameReturn(token + 1);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, token);
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    propagate,
                    AtomTypeBits
                );
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(reason.Value);
            }

            void Propagate(int label)
            {
                Mark(label);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
