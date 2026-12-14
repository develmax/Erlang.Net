using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ValidatedSuffix(
            long Key,
            Expr.Call Measure,
            Expr.Call Validate,
            Term? Extra,
            Expr.Call Convert
        );

        private bool TryEmitValidatedPrefixes(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 1 || function.Arity > 16 || function.Clauses.Count < 4)
            {
                return false;
            }

            int width = 0;
            int field = -1;
            List<ValidatedSuffix> direct = [], nested = [];
            Integer? prefix = null;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || row.Patterns.Count != function.Arity
                    || row.Body is not Expr.Sequence
                    {
                        Items: [
                        var validation,
                        Expr.Call { Arguments: [Expr.Variable payload, var seed] } convert
                    ]
                    }
                    || !HasOrdinaryClosedTryTarget(convert)
                    || !IsNilExpression(seed))
                {
                    return false;
                }

                Pattern pattern = row.Patterns[0];
                var other = row.Patterns.Skip(1);
                var rows = direct;
                if (pattern is Erlang.Pattern.Tuple tuple)
                {
                    int position = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.List);
                    if (position < 0 || field >= 0 && (field != position || tuple.Items.Count != width))
                    {
                        return false;
                    }

                    width = tuple.Items.Count;
                    field = position;
                    pattern = tuple.Items[field];
                    other = other.Concat(tuple.Items.Where((_, i) => i != position));
                    rows = nested;
                }

                if (pattern is not Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Integer first }, Erlang.Pattern.Literal { Value: Integer second }],
                        Tail: Erlang.Pattern.Variable tail
                    } || !IndependentVariables(other, tail) || IsWildcard(tail)
                    || prefix is not null && first.Value != prefix.Value
                    || TermOrderLowerBound(second) is not long key || rows.Any(r => r.Key == key)
                    || tail.Name != payload.Name || row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().Any(IsWildcard)
                    || ReadMeasuredCheck(
                        validation,
                        other.Append(tail).Cast<Erlang.Pattern.Variable>().ToArray(),
                        row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray()
                    ) is not { } check
                    || !IsDirectStateBif(check.Measure, AutoImportNames.Length, tail.Name))
                {
                    return false;
                }

                prefix = first;
                rows.Add(new ValidatedSuffix(
                    key,
                    check.Measure,
                    check.Call,
                    check.Extra,
                    convert
                ));
            }

            if (prefix is null || direct.Count < 2 || nested.Count < 2)
            {
                return false;
            }

            int alternate = Label();
            int temp = function.Arity;
            owner.EmitNonemptyList(0, alternate);
            owner.EmitListParts(
                0,
                XRegisterTag,
                temp,
                XRegisterTag,
                temp + 1
            );
            Dispatch(direct, temp, temp + 1);
            Mark(alternate);
            owner.EmitTupleCheck(0, width, failure);
            owner.EmitTuplePart(0, field, temp);
            EmitProjectList(
                temp,
                temp + 1,
                temp,
                failure
            );
            Dispatch(nested, temp + 1, temp);

            return true;

            void Dispatch(List<ValidatedSuffix> rows, int key, int rest)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, key);
                owner.LiteralOperand(prefix);
                EmitProjectList(
                    rest,
                    key,
                    rest,
                    failure
                );
                var blocks = rows.OrderByDescending(r => r.Key).Select(r => (Row: r, Entry: Label())).ToArray();
                EmitLiteralBranches(key, failure, blocks.Select(b => ((Term)Term.I(b.Row.Key), b.Entry)).ToArray());
                foreach (var (row, label) in blocks)
                {
                    Mark(label);
                    owner.EmitCallLine(row.Measure, default);
                    EmitReductionLength(
                        0,
                        rest + 1,
                        rest,
                        0
                    );
                    EmitFrameAllocation(rest + 1, 1);
                    SaveOutgoingX(rest, 0);
                    if (row.Extra is { } constant)
                    {
                        owner.EmitConstant(constant, temp);
                    }

                    EmitBranchCall(row.Validate, CallLocation(row.Measure, location));
                    owner.EmitConstant(Nil.Value, 1);
                    ReloadOutgoingY(0, 0);
                    EmitProtectedProjectionTail(row.Convert, 1, location);
                }
            }
        }

        private bool IsLengthCheckedCursor(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, call) => call.Arguments is [Expr.Variable input]
                && caller.Clauses.Any(row =>
                    row.Body is Expr.Case { Value: Expr.Catch { Operand: var operation } }
                    && ReferenceEquals(operation, call)
                    && row.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: var measure }
                    }
                    && IsDirectStateBif(measure, AutoImportNames.Length, input.Name))
            );

        private bool TryEmitPrefixPadding(FunctionDefinition function, int failure)
        {
            int n = function.Clauses.Count;
            if (function.Arity != 1 || n < 2 || n > 64 || !CanEmitClosedTryTuple(function)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.Call { Arguments: [Expr.Variable whole, var initial] } full
                } || !TryReadPatternAlias(alias, out var original, out var pattern) || IsWildcard(original)
                || pattern is not Erlang.Pattern.List { Items: var elements, Tail: null }
                || elements.Count != n || !IndependentVariables(elements, original) || whole.Name != original.Name
                || !IsNilExpression(initial) || !HasOrdinaryClosedTryTarget(full))
            {
                return false;
            }

            List<(Expr.Call Call, List<Term> Prefix)> shorter = [];
            for (int i = 1; i < n; i++)
            {
                if (function.Clauses[i] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: var fields, Tail: null }],
                        Body: Expr.Call { Arguments: [Expr.List { Items: var values, Tail: null }, var seed] } call
                    }
                    || !HasOrdinaryClosedTryTarget(call) || !IsNilExpression(seed)
                    || fields.Count != n - i || values.Count != n || !IndependentVariables(fields)
                    || fields.Any(IsWildcard) || !MatchesVariables(values.Skip(i).ToArray(), fields.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                List<Term> prefix = [];
                foreach (var item in values.Take(i))
                {
                    if (!TryFoldSourceConstant(item, out var literal))
                    {
                        return false;
                    }

                    prefix.Add(literal);
                }

                shorter.Add((call, prefix));
            }

            if (!IsLengthCheckedCursor(function))
            {
                return false;
            }

            // Success of length/1 on every incoming edge rules out improper tails.
            // A failed cons test after k cells therefore identifies the k-item row.
            int[] labels = shorter.Select(_ => Label()).ToArray();
            owner.EmitNonemptyList(0, failure);
            for (int i = 0; i < n; i++)
            {
                if (i != 0)
                {
                    owner.EmitNonemptyList(1, labels[n - i - 1]);
                }

                owner.Op(GetTail, XRegisterTag, i == 0 ? 0 : 1);
                owner.Operand(XRegisterTag, 1);
            }

            owner.Op(IsNil, LabelTag, failure);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            EmitPreparedTail(full, location);
            for (int i = 0; i < shorter.Count; i++)
            {
                var (call, prefix) = shorter[i];
                Mark(labels[i]);
                EmitOwnedRecordHeap(prefix.Count * ConsHeapWords, 1);
                foreach (var item in prefix.AsEnumerable().Reverse())
                {
                    EmitBranchCons(() => owner.LiteralOperand(item), 0, 0);
                }

                owner.EmitConstant(Nil.Value, 1);
                EmitPreparedTail(call, location);
            }

            return true;
        }
    }
}
