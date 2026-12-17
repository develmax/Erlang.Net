using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // safe_list reserves fun identities from the tail, but evaluates
        // closures left-to-right. Keep their X intervals open until the
        // corresponding tuple is built while unwinding the list spine.
        private bool TryEmitClosureProducts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable list,
                            Value: Expr.List { Items.Count: > 0, Tail: null } items
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                            Value: Expr.Call { Arguments: [Expr.Variable actual] } process
                        },
                            Expr.Call finish
                        ]
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || IsWildcard(list) || actual.Name != list.Name
                || !ReturnsCheckedAtom(process, expected) || ReadEntryCall(finish, []) is not { } tail)
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, list]) || inputs.Length >= FirstReservedXRegister)
            {
                return false;
            }

            var registers = inputs.Select((input, index) => (input.Name, index)).ToDictionary(item => item.Name, item => item.index);
            var visible = registers.ToDictionary(item => item.Key, _ => (Term)Nil.Value);
            var lastUse = Enumerable.Repeat(-1, inputs.Length).ToArray();
            var products = new List<(Term? Constant, int Index)[]>();
            var functions = new List<Expr.Fun>();
            int words = 0;
            foreach (var item in items.Items)
            {
                if (item is Expr.RecordConstruction { Wildcard: not null }
                    || ReadProviderTuple(item) is not { } product)
                {
                    return false;
                }

                var fields = new (Term? Constant, int Index)[product.Items.Count];
                int start = functions.Count;
                for (int i = 0; i < fields.Length; i++)
                {
                    if (product.Items[i] is Expr.Fun { SelfName: null } lambda)
                    {
                        var captures = ClosureCaptures.Capture(lambda, visible);
                        if (captures.Count + lambda.Clauses[0].Patterns.Count > BeamWire.MaximumArity
                            || functions.Count >= FirstReservedXRegister - inputs.Length)
                        {
                            return false;
                        }

                        foreach (string key in captures.Keys)
                        {
                            lastUse[registers[key]] = functions.Count;
                        }

                        words += captures.Count;
                        fields[i] = (null, functions.Count);
                        functions.Add(lambda);
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(product.Items[i], out var value))
                    {
                        fields[i] = (value, -1);
                    }
                    else
                    {
                        return false;
                    }
                }

                if (start == functions.Count)
                {
                    return false;
                }

                words += fields.Length + 1 + ConsHeapWords;
                products.Add(fields);
            }

            var used = new HashSet<int>();

            int Reserve(int index)
            {
                int register = 0;
                while (register < lastUse.Length && lastUse[register] > index || used.Contains(register))
                {
                    register++;
                }

                used.Add(register);

                return register;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(words, Array.FindLastIndex(lastUse, value => value >= 0) + 1, functions.Count);
            var destinations = new int[functions.Count];
            for (int index = 0; index < functions.Count; index++)
            {
                destinations[index] = Reserve(index);
                EmitGeneralClosure(
                    functions[index],
                    heapChecked: true,
                    destination: destinations[index],
                    captureRegisters: registers
                );
            }

            int? suffix = null;
            foreach (var fields in products.AsEnumerable().Reverse())
            {
                foreach (var field in fields)
                {
                    if (field.Index >= 0)
                    {
                        used.Remove(destinations[field.Index]);
                    }
                }

                int tuple = Reserve(functions.Count);
                owner.EmitTupleHeader(XRegisterTag, fields.Length, tuple);
                foreach (var field in fields)
                {
                    if (field.Constant is { } constant)
                    {
                        owner.LiteralOperand(constant);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, destinations[field.Index]);
                    }
                }

                used.Remove(tuple);
                if (suffix is int previous)
                {
                    used.Remove(previous);
                }

                int cons = Reserve(functions.Count);
                owner.instructions.WriteByte(PutList);
                owner.Operand(XRegisterTag, tuple);
                if (suffix is int rest)
                {
                    owner.Operand(XRegisterTag, rest);
                }
                else
                {
                    owner.LiteralOperand(Nil.Value);
                }

                owner.Operand(XRegisterTag, cons);
                suffix = cons;
            }

            var at = EmitBranchCall(process, location);
            owner.EmitOrderedTailMoves(tail.Moves, tail.Constants);
            EmitPreparedFrameTail(tail, at, 0);

            return true;
        }
    }
}
