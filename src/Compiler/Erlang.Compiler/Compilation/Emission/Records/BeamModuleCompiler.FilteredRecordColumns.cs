using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitFilteredRecordColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var pattern], Body: var body }
                ])
            {
                return false;
            }

            Expr.Match? outer = null;
            if (pattern is Erlang.Pattern.Variable input && !IsWildcard(input)
                && body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Value: Expr.Variable root, Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable payload
                    ]
                        }
                    } binding,
                    Expr.Match { Value: Expr.Variable selected, Pattern: Erlang.Pattern.Tuple nested } inner, var constructed
                ]
                } sequence && input.Name == root.Name && payload.Name == selected.Name
                && DistinctBindings(input, payload) && IndependentVariables([first, second], input, payload)
                && !nested.Items.SelectMany(Semantics.Variables).Any(name =>
                    name == input.Name || name == first.Name || name == second.Name))
            {
                outer = binding;
                pattern = payload;
                body = sequence with
                {
                    Items = [inner, constructed]
                };
            }

            Expr.Match? check = null;
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            if (pattern is Erlang.Pattern.Variable source && !IsWildcard(source)
                && body is Expr.Sequence { Items: [Expr.Match { Value: Expr.Variable variable } match, var built] }
                && source.Name == variable.Name)
            {
                check = match;
                pattern = match.Pattern;
                body = built;
            }

            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count >= FirstReservedXRegister || body is not Expr.RecordConstruction { Wildcard: null })
            {
                return false;
            }

            List<(int Field, Term Value)> tests = [];
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                var item = tuple.Items[i];
                if (IsWildcard(item))
                {
                    continue;
                }

                if (item is Erlang.Pattern.Variable value && (check?.Value as Expr.Variable)?.Name != value.Name
                    && fields.TryAdd(value.Name, i))
                {
                    continue;
                }

                if (item is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    tests.Add((i, atom));
                }
                else if (IsEmptyListPattern(item))
                {
                    tests.Add((i, Nil.Value));
                }
                else
                {
                    return false;
                }
            }

            if (outer is null && !tests.Any(t => t.Value is Nil) || !tests.Any(t => t.Value is Atom)
                || ReadFieldConstruction(body, fields) is not { } product)
            {
                return false;
            }

            int invalid = 0;
            if (outer is not null)
            {
                invalid = Label();
                owner.EmitTupleCheck(0, 3, invalid);
                owner.EmitTuplePart(0, 2, 0);
            }

            int wrong = check is null ? failure : Label();
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                wrong
            );
            foreach (var test in tests)
            {
                owner.EmitTuplePart(0, test.Field, 1);
                if (test.Value is Nil)
                {
                    EmitProjectionTest(IsNil, 1, wrong);
                }
                else
                {
                    EmitColumnComparison(1, test.Value, wrong);
                }
            }

            // All failures precede projection. The source stays in X0
            // through the heap check and until its last field read.
            EmitOwnedRecordHeap(product.Width + 1, 1);
            var registers = new Dictionary<int, int>();
            for (int i = 0; i < product.Reads.Length; i++)
            {
                int destination = (i + 1) % product.Reads.Length;
                owner.EmitTuplePart(0, product.Reads[i], destination);
                registers.Add(product.Reads[i], destination);
            }

            product.Emit(registers);
            owner.instructions.WriteByte(Return);
            if (check is { } site)
            {
                EmitColumnMatchFailure(
                    wrong,
                    site,
                    XRegisterTag,
                    0
                );
            }

            if (outer is not null)
            {
                EmitColumnMatchFailure(
                    invalid,
                    outer,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }
    }
}
