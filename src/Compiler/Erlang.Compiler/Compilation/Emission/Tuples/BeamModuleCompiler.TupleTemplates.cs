using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleTemplate(
            Atom First,
            (Atom Key, Term Body)[] Cases,
            Term Header,
            Term Suffix,
            Term Operator,
            Term Operand,
            Expr.Call Abort,
            Atom Invalid
        );

        private TupleTemplate? ReadTupleTemplate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable input],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b },
                    Body: Expr.Case
                    {
                        Value: Expr.Variable tested, Clauses: [_, _, ..,
                        { Patterns: [Erlang.Pattern.Variable value], Guard: var condition, Body: var construct },
                        {
                            Guard: null, Patterns: [var any], Body: Expr.Call
                            {
                                Function: AutoImportNames.Exit,
                                Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable bad] }]
                            } abort
                        }] branches
                    }
                }]
                || !DistinctBindings(
                    first,
                    second,
                    input,
                    value
                ) || !IsWildcard(any) || tested.Name != input.Name || bad.Name != input.Name
                || !IsUnaryBif(a, AutoImportNames.IsAtom, first) || !IsUnaryBif(b, AutoImportNames.IsAtom, second)
                || !IsUnaryBif(condition, AutoImportNames.IsInteger, value) || !owner.ResolvesErlangBif(abort)
                || ReadClosedForwardedAtom(function, 0) is not { } module)
            {
                return null;
            }

            var cases = new SortedDictionary<Atom, Term>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var branch in branches.SkipLast(2))
            {
                if (branch is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] }
                    || ReadBody(branch.Body, null) is not { } clause
                    || !AttributeLiteral.TryNormalizeConstant(clause.Result, out var body, clause.Values)
                    || body is not (Nil or Cons) || !cases.TryAdd(key, body))
                {
                    return null;
                }
            }

            if (ReadBody(construct, value.Name) is not
                {
                    Special: { } name, Result: Expr.List
                    {
                        Tail: null, Items: [
                    Expr.Tuple { Items: [var prefix, Expr.Variable part, var end] }]
                    }
                } row
                || part.Name != name || !AttributeLiteral.TryNormalizeConstant(prefix, out var head, row.Values)
                || !AttributeLiteral.TryNormalizeConstant(end, out var suffix, row.Values))
            {
                return null;
            }

            return new(
                module,
                cases.Reverse().Select(pair => (pair.Key, pair.Value)).ToArray(),
                head,
                suffix,
                row.Operator!,
                row.Operand!,
                abort,
                tag
            );

            (Expr Result, Dictionary<string, Term> Values, string? Special, Term? Operator, Term? Operand)? ReadBody(Expr body, string? dynamicName)
            {
                var values = new Dictionary<string, Term>(StringComparer.Ordinal);
                var used = new HashSet<string>(StringComparer.Ordinal) { first.Name, second.Name, input.Name };
                if (dynamicName is not null)
                {
                    used.Add(dynamicName);
                }
                string? special = null;
                Term? op = null;
                Term? argument = null;
                if (body is Expr.Sequence { Items.Count: > 0 } sequence)
                {
                    foreach (var item in sequence.Items.SkipLast(1))
                    {
                        if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var expression }
                            || IsWildcard(binding) || !used.Add(binding.Name))
                        {
                            return null;
                        }
                        if (AttributeLiteral.TryNormalizeConstant(expression, out var constant, values))
                        {
                            values.Add(binding.Name, constant);
                        }
                        else if (special is null && dynamicName is not null && expression is Expr.List
                        {
                            Tail: null,
                            Items: [Expr.Tuple { Items: [Expr.Literal operation, Expr.Literal operand, Expr.Variable field] }]
                        }
                            && field.Name == dynamicName)
                        {
                            special = binding.Name;
                            op = operation.Value;
                            argument = operand.Value;
                        }
                        else
                        {
                            return null;
                        }
                    }
                    body = sequence.Items[^1];
                }

                return body is Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right, var result] }
                    && left.Name == first.Name && right.Name == second.Name ? (result, values, special, op, argument) : null;
            }
        }

        private bool TryEmitTupleTemplate(FunctionDefinition function, int failure)
        {
            if (ReadTupleTemplate(function) is not { } template)
            {
                return false;
            }

            var rows = template.Cases.Select(row => (row.Key, row.Body, Target: Label())).ToArray();
            int numeric = Label();
            int invalid = Label();
            owner.Op(IsAtom, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.EmitMembershipSelect(2, numeric, rows.Reverse().Select(row => ((Term)row.Key, row.Target)));
            foreach (var row in rows)
            {
                Mark(row.Target);
                EmitOwnedRecordHeap(4, 2);
                Complete(() => owner.LiteralOperand(row.Body));
            }
            Mark(numeric);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            EmitOwnedRecordHeap(3 * 4 + 2 * ConsHeapWords, 3);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(template.Operator);
            owner.LiteralOperand(template.Operand);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(template.Header);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(template.Suffix);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            Complete(() => owner.Operand(XRegisterTag, 0));
            Mark(invalid);
            EmitOwnedRecordHeap(3, 3);
            EmitLookupTag(template.Invalid, 2);
            EmitPreparedTail(template.Abort, location);

            return true;

            void Complete(Action emit)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(template.First);
                owner.Operand(XRegisterTag, 1);
                emit();
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
