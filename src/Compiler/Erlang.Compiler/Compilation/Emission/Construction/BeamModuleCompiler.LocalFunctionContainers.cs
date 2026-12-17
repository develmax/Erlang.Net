using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedFunctionPairs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.RecordAccess condition, Right: var nil },
                                    Body: var empty
                                },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.List
                                    {
                                        Tail: null, Items: [Expr.Tuple
                                        {
                                            Items: [var title,
                                  Expr.Call { Arguments: [Expr.RecordAccess field] } convert]
                                        }]
                                    }
                                }]
                            },
                            Right: Expr.List { Tail: null, Items: var items }
                        } append
                    }]
                || IsWildcard(input) || !ReadsField(condition, input) || !ReadsField(field, input)
                || condition.Name != field.Name || condition.Arity != field.Arity || condition.Index != field.Index
                || !IsNilExpression(nil) || !IsNilExpression(empty) || !TryFoldSourceConstant(title, out var key)
                || !TryResolveOrdinaryCallTarget(convert, out _) || items.Count < 2 || items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var keys = new List<Term>();
            var references = new List<(int Position, Expr.FunctionReference Function, int Entry)>();
            var projections = new List<(int Position, int Index)>();
            foreach (var item in items)
            {
                if (item is not Expr.Tuple { Items: [var label, var value] } || !TryFoldSourceConstant(label, out var name))
                {
                    return false;
                }

                switch (value)
                {
                    case Expr.FunctionReference fun when entries.TryGetValue((fun.Name, fun.Arity), out var entry):
                        references.Add((keys.Count, fun, entry));
                        break;
                    case Expr.RecordAccess access when ReadsField(access, input) && access.Name == field.Name && access.Arity == field.Arity:
                        projections.Add((keys.Count, access.Index));
                        break;
                    default:
                        return false;
                }
                keys.Add(name);
            }

            if (references.Count == 0)
            {
                return false;
            }

            // The false edge of the guard evaluates the same access in a
            // value context, so both paths require this checked record.
            int bad = Label();
            int join = Label();
            EmitDetailRecordTest(
                0,
                field.Arity,
                Term.A(field.Name),
                bad
            );
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, field.Index, 0);
            owner.Op(ExactNotEqualTest, LabelTag, join);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            var at = EmitBranchCall(convert, location);
            const int pairWords = 3 + ConsHeapWords;
            EmitOwnedRecordHeap(pairWords, 1);
            EmitSingletonPair(key, 0);

            Mark(join);
            owner.EmitClosureAllocation(keys.Count * pairWords, 1, references.Count);
            // Keep X0 live for append. Sink the projections into the last
            // construction block, preserving the order of lambda entries.
            var occupied = new bool[keys.Count + 1];
            occupied[0] = true;
            var values = new int[keys.Count];
            foreach (var reference in references)
            {
                if (reference.Position == references[^1].Position)
                {
                    foreach (var projection in projections)
                    {
                        int slot = Reserve();
                        values[projection.Position] = slot;
                        owner.EmitTuplePart(
                            0,
                            projection.Index,
                            slot,
                            YRegisterTag
                        );
                    }
                }
                int result = Reserve();
                values[reference.Position] = result;
                owner.EmitDeclaredFunctionReference(reference.Function, reference.Entry, result);
            }

            int? tail = null;
            for (int index = keys.Count - 1; index >= 0; index--)
            {
                int value = values[index];
                occupied[value] = false;
                int pair = Reserve();
                owner.EmitTupleHeader(XRegisterTag, 2, pair);
                owner.LiteralOperand(keys[index]);
                owner.Operand(XRegisterTag, value);
                occupied[pair] = false;
                if (tail is int previous)
                {
                    occupied[previous] = false;
                }

                int list = Reserve();
                EmitBranchCons(() => owner.Operand(XRegisterTag, pair), tail, list);
                tail = list;
            }

            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppendTail(1);
            Mark(bad);
            owner.EmitLine(new(field.PreprocessorFile ?? location.File, field.SourceLine));
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;

            int Reserve()
            {
                int register = Array.IndexOf(occupied, false);
                occupied[register] = true;

                return register;
            }
        }
    }

    private bool TryEmitLocalFunctionContainer(Clause clause, IReadOnlyDictionary<(string Name, int Arity), int> entries)
    {
        if (clause.Guard is not null || !HasUnconditionalParameters(clause))
        {
            return false;
        }
        if (clause.Body is Expr.FunctionReference direct && entries.TryGetValue((direct.Name, direct.Arity), out int directEntry))
        {
            EmitClosureAllocation(0, 0, 1);
            EmitDeclaredFunctionReference(direct, directEntry, 0);
            instructions.WriteByte(Return);

            return true;
        }
        if (clause.Patterns.Count != 0)
        {
            return TryEmitLocalFunctionTuple(clause, entries);
        }
        if (clause.Body is not (Expr.Tuple or Expr.List))
        {
            return false;
        }
        if (clause.Body is Expr.List { Tail: null } list && TryEmitLocalFunctionPairs(list, entries))
        {
            return true;
        }
        if (ReadFunctionContainer(clause.Body) is not { } container)
        {
            return false;
        }

        var references = LocalFunctionEntries.Walk(clause.Body).OfType<Expr.FunctionReference>().ToArray();
        if (references is not [var reference] || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
        {
            return false;
        }

        EmitClosureAllocation(container.Words, 0, 1);
        EmitDeclaredFunctionReference(reference, entry, 0);
        EmitFunctionContainer(container.Steps, 0);
        instructions.WriteByte(Return);

        return true;
    }

    private void EmitFunctionContainer(IReadOnlyList<(bool Tuple, Term?[] Fields)> steps, int register)
    {
        foreach (var (tuple, fields) in steps)
        {
            if (tuple)
            {
                EmitTupleHeader(XRegisterTag, fields.Length, register);
            }
            else
            {
                instructions.WriteByte(PutList);
            }
            foreach (Term? field in fields)
            {
                if (field is null)
                {
                    Operand(XRegisterTag, register);
                }
                else
                {
                    LiteralOperand(field);
                }
            }
            if (!tuple)
            {
                Operand(XRegisterTag, register);
            }
        }
    }

    private bool TryEmitLocalFunctionTuple(Clause clause, IReadOnlyDictionary<(string Name, int Arity), int> entries)
    {
        if (clause.Body is not Expr.Tuple tuple
            || tuple.Items.OfType<Expr.FunctionReference>().ToArray() is not [var reference]
            || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
            || tuple.Items.Any(item => item is not Expr.FunctionReference && !IsCallOperand(item)))
        {
            return false;
        }

        var retained = tuple.Items.OfType<Expr.Variable>()
            .Select(variable => ArgumentRegister(clause, variable.Name)).ToHashSet();
        int destination = 0;
        while (retained.Contains(destination))
        {
            destination++;
        }
        if (destination >= FirstReservedXRegister)
        {
            return false;
        }

        EmitClosureAllocation(tuple.Items.Count + 1, retained.DefaultIfEmpty(-1).Max() + 1, 1);
        EmitDeclaredFunctionReference(reference, entry, destination);
        EmitTupleHeader(XRegisterTag, tuple.Items.Count);
        foreach (Expr item in tuple.Items)
        {
            if (item is Expr.FunctionReference)
            {
                Operand(XRegisterTag, destination);
            }
            else if (item is Expr.Variable variable)
            {
                Operand(XRegisterTag, ArgumentRegister(clause, variable.Name));
            }
            else
            {
                AttributeLiteral.TryNormalizeConstant(item, out Term constant);
                LiteralOperand(constant);
            }
        }
        instructions.WriteByte(Return);

        return true;
    }

    private bool TryEmitLocalFunctionPairs(Expr.List list, IReadOnlyDictionary<(string Name, int Arity), int> entries)
    {
        if (list.Items.Count < 2 || list.Items.Count > FirstReservedXRegister)
        {
            return false;
        }

        var pairs = new List<(Term Key, Expr.FunctionReference Reference, int Entry)>();
        foreach (Expr item in list.Items)
        {
            if (item is not Expr.Tuple { Items: [var key, Expr.FunctionReference reference] }
                || !AttributeLiteral.TryNormalizeConstant(key, out Term literal)
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
            {
                return false;
            }
            pairs.Add((literal, reference, entry));
        }

        EmitClosureAllocation(pairs.Count * (3 + ConsHeapWords), 0, pairs.Count);
        for (int register = 0; register < pairs.Count; register++)
        {
            EmitDeclaredFunctionReference(pairs[register].Reference, pairs[register].Entry, register);
        }
        for (int register = pairs.Count - 1; register >= 0; register--)
        {
            EmitTupleHeader(XRegisterTag, 2, register);
            LiteralOperand(pairs[register].Key);
            Operand(XRegisterTag, register);
            Op(PutList, XRegisterTag, register);
            if (register == pairs.Count - 1)
            {
                LiteralOperand(Nil.Value);
            }
            else
            {
                Operand(XRegisterTag, register + 1);
            }
            Operand(XRegisterTag, register);
        }
        instructions.WriteByte(Return);

        return true;
    }

    private void EmitDeclaredFunctionReference(
        Expr.FunctionReference reference,
        int entry,
        int register,
        int registerTag = XRegisterTag
    )
    {
        int index = closures.FindIndex(closure => closure is { Body: null, General: null } && closure.Entry == entry);
        if (index < 0)
        {
            index = closures.Count;
            closures.Add(new(
                reference.Name,
                null,
                default,
                0,
                null,
                reference.Arity
            )
            { Entry = entry });
        }
        Op(MakeFun, BeamWire.UnsignedTag, index);
        Operand(registerTag, register);
        instructions.WriteByte(ExtendedListOperand);
        Operand(BeamWire.UnsignedTag, 0);
    }

    private static (int Words, List<(bool Tuple, Term?[] Fields)> Steps)? ReadFunctionContainer(Expr expression)
    {
        var steps = new List<(bool Tuple, Term?[] Fields)>();
        int words = 0;

        bool Read(Expr node)
        {
            if (node is Expr.FunctionReference)
            {
                return true;
            }

            IReadOnlyList<Expr>? items = node switch
            {
                Expr.Tuple tuple => tuple.Items,
                Expr.List { Tail: null } list => list.Items,
                _ => null
            };
            if (items is null)
            {
                return false;
            }

            var fields = new Term?[items.Count];
            int dynamicIndex = -1;
            for (int index = 0; index < items.Count; index++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(items[index], out fields[index]))
                {
                    if (dynamicIndex >= 0 || !Read(items[index]))
                    {
                        return false;
                    }
                    dynamicIndex = index;
                    fields[index] = null;
                }
            }
            if (dynamicIndex < 0)
            {
                return false;
            }

            if (node is Expr.Tuple)
            {
                steps.Add((true, fields));
                words += fields.Length + 1;
            }
            else
            {
                Term tail = Cons.From(fields.Skip(dynamicIndex + 1).Select(field => field!));
                steps.Add((false, [null, tail]));
                for (int index = dynamicIndex - 1; index >= 0; index--)
                {
                    steps.Add((false, [fields[index], null]));
                }
                words += (dynamicIndex + 1) * ConsHeapWords;
            }

            return true;
        }

        return Read(expression) ? (words, steps) : null;
    }
}
