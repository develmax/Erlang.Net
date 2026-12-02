using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedTupleArithmeticClauses(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [var unchanged, var updated]
                || unchanged.Guard is not null || unchanged.Body is not Expr.Variable returned
                || updated.Guard is null || updated.Body is not Expr.Tuple result
                || updated.Patterns is not [Pattern.Variable kind, .., Pattern.Tuple tuple]
                || unchanged.Patterns is not [Pattern.Literal { Value: Atom passthrough }, ..]
                || !HasUnconditionalParameters(unchanged with
                {
                    Patterns = [new Pattern.Variable(VariableScopeNames.Wildcard), .. unchanged.Patterns.Skip(1)]
                }))
            {
                return false;
            }

            int tupleRegister = function.Arity - 1;
            int width = result.Items.Count;
            if (width == 0 || width > tupleRegister || function.Arity >= FirstReservedXRegister
                || tuple.Items.Count != width
                || unchanged.Patterns[tupleRegister] is not Pattern.Variable original
                || original.Name == VariableScopeNames.Wildcard || original.Name != returned.Name)
            {
                return false;
            }

            string[] parameters = updated.Patterns.Take(tupleRegister).OfType<Pattern.Variable>()
                .Select(parameter => parameter.Name).ToArray();
            string[] bindings = tuple.Items.OfType<Pattern.Variable>().Select(field => field.Name).ToArray();
            if (parameters.Length != tupleRegister || bindings.Length != width
                || parameters.Concat(bindings).Any(name => name == VariableScopeNames.Wildcard)
                || parameters.Concat(bindings).Distinct(StringComparer.Ordinal).Count() != tupleRegister + width)
            {
                return false;
            }

            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(updated.Guard, kind.Name, keys)
                || keys.Count is < 2 or > MaximumFiniteAtomSetSize || keys.Contains(passthrough)
                || keys.Distinct().Count() != keys.Count)
            {
                return false;
            }

            var operations = new (Expr.Binary Expression, bool FieldFirst, int Peer, Term? Constant)[width];
            for (int field = 0; field < width; field++)
            {
                if (tuple.Items[field] is not Pattern.Variable binding || binding.Name == VariableScopeNames.Wildcard
                    || result.Items[field] is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
                    } operation)
                {
                    return false;
                }

                bool fieldFirst = operation.Left is Expr.Variable left && left.Name == binding.Name;
                if (!fieldFirst && (operation.Right is not Expr.Variable right || right.Name != binding.Name))
                {
                    return false;
                }

                Expr other = fieldFirst ? operation.Right : operation.Left;
                if (other is Expr.Variable variable)
                {
                    int register = Array.IndexOf(parameters, variable.Name);
                    if (register <= field || register >= tupleRegister || variable.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    operations[field] = (operation, fieldFirst, register, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(other, out Term constant))
                {
                    operations[field] = (operation, fieldFirst, -1, constant);
                }
                else
                {
                    return false;
                }
            }

            int arithmetic = Label();
            int accepted = Label();
            owner.EmitAtomTest(0, passthrough.Name, arithmetic);
            owner.MoveToX0(XRegisterTag, tupleRegister);
            owner.instructions.WriteByte(Return);
            Mark(arithmetic);
            owner.EmitTupleCheck(tupleRegister, width, failure);
            var order = Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true));
            owner.EmitMembershipSelect(0, failure, keys.Order(order).Select(key => ((Term)key, accepted)));
            Mark(accepted);

            var previous = location;
            for (int field = 0; field < width; field++)
            {
                var (operation, fieldFirst, peer, constant) = operations[field];
                owner.EmitTuplePart(tupleRegister, field, field);
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                int live = field + 1 == width ? Math.Max(width, peer + 1) : function.Arity;
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                if (fieldFirst)
                {
                    owner.Operand(XRegisterTag, field);
                    EmitPeer(peer, constant);
                }
                else
                {
                    EmitPeer(peer, constant);
                    owner.Operand(XRegisterTag, field);
                }

                owner.Operand(XRegisterTag, field);
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, width + 1);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.EmitTupleHeader(XRegisterTag, width);
            for (int field = 0; field < width; field++)
            {
                owner.Operand(XRegisterTag, field);
            }

            owner.instructions.WriteByte(Return);

            return true;

            void EmitPeer(int register, Term? constant)
            {
                if (constant is null)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else
                {
                    owner.LiteralOperand(constant);
                }
            }
        }

        private bool TryEmitPairedTupleBitwiseResult(Clause clause)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || clause.Guard is not null
                || clause.Patterns is not [Pattern.Tuple left, Pattern.Tuple right]
                || clause.Body is not Expr.Tuple result
                || result.Items.Count < 2 || result.Items.Count >= FirstReservedXRegister - 2
                || left.Items.Count != result.Items.Count || right.Items.Count != result.Items.Count)
            {
                return false;
            }

            int arity = result.Items.Count;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var operations = new Expr.Binary[arity];
            for (int index = 0; index < arity; index++)
            {
                if (left.Items[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } a
                    || right.Items[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } b
                    || !seen.Add(a.Name) || !seen.Add(b.Name)
                    || result.Items[index] is not Expr.Binary
                    {
                        Operator: ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor,
                        Left: Expr.Variable lhs,
                        Right: Expr.Variable rhs
                    } operation
                    || lhs.Name != a.Name || rhs.Name != b.Name)
                {
                    return false;
                }

                operations[index] = operation;
            }

            int failure = owner.nextLabel - 2;
            owner.EmitTupleCheck(0, arity, failure);
            owner.EmitTupleCheck(1, arity, failure);
            var previous = location;
            for (int index = 0; index < arity; index++)
            {
                bool last = index == arity - 1;
                int lhs = index == 0 ? 2 : last ? 0 : index + 3;
                int rhs = index == 0 ? 3 : last ? 1 : index + 2;
                int destination = last ? 0 : index + 2;
                int live = last ? arity + 1 : index + 4;
                if (index == 0)
                {
                    owner.EmitTuplePart(0, index, lhs);
                    owner.EmitTuplePart(1, index, rhs);
                }
                else
                {
                    owner.EmitTuplePart(1, index, rhs);
                    owner.EmitTuplePart(0, index, lhs);
                }

                Expr.Binary operation = operations[index];
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);

                owner.GcArithmetic(
                    GcBifTwo,
                    operation.Operator,
                    live,
                    destination,
                    (XRegisterTag, lhs, 0),
                    (XRegisterTag, rhs, 0)
                );
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, arity + 1);
            owner.Operand(BeamWire.UnsignedTag, arity + 1);
            owner.EmitTupleHeader(XRegisterTag, arity);
            for (int index = 0; index < arity - 1; index++)
            {
                owner.Operand(XRegisterTag, index + 2);
            }

            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitEntryTupleArithmeticResult(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause) || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Pattern.Tuple pattern, Value: Expr.Call read },
                        Expr.Tuple result
                    ]
                }
                || read is not { Module: null, DynamicRemote: false }
                || pattern.Items.Count >= FirstReservedXRegister - 1
                || pattern.Items.Any(item => item is not Pattern.Variable _)
                || result.Items.OfType<Expr.Binary>().ToArray() is not [var arithmetic]
                || arithmetic.Operator is not (ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
                    or ErlangOperators.IntegerDivide or ErlangOperators.Remainder)
                || !ReturnsTuple(
                    read,
                    pattern.Items.Count,
                    [],
                    exact: true
                ))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int field = 0; field < pattern.Items.Count; field++)
            {
                string name = ((Pattern.Variable)pattern.Items[field]).Name;
                if (name != VariableScopeNames.Wildcard && (parameters.Contains(name) || !fields.TryAdd(name, field)))
                {
                    return false;
                }
            }

            Expr[] inputs = [.. result.Items.Where(item => !ReferenceEquals(item, arithmetic)), arithmetic.Left, arithmetic.Right];
            if (inputs.Any(item => item is Expr.Variable variable
                    ? variable.Name == VariableScopeNames.Wildcard || !fields.ContainsKey(variable.Name) && !parameters.Contains(variable.Name)
                    : !AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return false;
            }

            int[] saved = inputs.OfType<Expr.Variable>().Select(variable => Array.IndexOf(parameters, variable.Name))
                .Where(index => index >= 0).Distinct().OrderDescending().ToArray();
            if (ReadEntrySelector(read, parameters, saved) is not { } selector)
            {
                return false;
            }

            string[] arithmeticFields = new[] { arithmetic.Left, arithmetic.Right }.OfType<Expr.Variable>()
                .Select(variable => variable.Name).Where(fields.ContainsKey).Distinct().ToArray();
            string[] deferredFields = inputs.OfType<Expr.Variable>().Select(variable => variable.Name)
                .Where(name => fields.ContainsKey(name) && !arithmeticFields.Contains(name)).Distinct().ToArray();
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            int nextRegister = 1;
            int trimmed = EmitEntrySelector(selector, read, parameters);
            foreach (string name in arithmeticFields)
            {
                owner.EmitTuplePart(0, fields[name], nextRegister);
                registers.Add(name, nextRegister++);
            }

            int live = nextRegister;
            string? reused = arithmeticFields.FirstOrDefault(name =>
                !result.Items.OfType<Expr.Variable>().Any(variable => variable.Name == name));
            int destination = deferredFields.Length == 0 && reused is null ? 0
                : reused is null ? nextRegister++ : registers[reused];
            var line = CallLocation(read, location);
            owner.EmitArithmeticLine(arithmetic.SourceLine, ref line);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, arithmetic.Operator, 2));
            PairFacts facts = pattern.Items.Count == 2 ? InferPairFacts(read) : PairFacts.Unknown;
            EmitOperand(arithmetic.Left, arithmeticInput: true);
            EmitOperand(arithmetic.Right, arithmeticInput: true);
            owner.Operand(XRegisterTag, destination);

            owner.Op(TestHeap, BeamWire.UnsignedTag, result.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, nextRegister);
            for (int index = 0; index < deferredFields.Length; index++)
            {
                string name = deferredFields[index];
                int register = index == deferredFields.Length - 1 ? 0 : nextRegister++;
                owner.EmitTuplePart(0, fields[name], register);
                registers.Add(name, register);
            }

            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (Expr item in result.Items)
            {
                EmitOperand(item, arithmeticInput: false);
            }

            owner.EmitFrameReturn(saved.Length - trimmed);

            return true;

            void EmitOperand(Expr expression, bool arithmeticInput)
            {
                if (ReferenceEquals(expression, arithmetic))
                {
                    owner.Operand(XRegisterTag, destination);
                }
                else if (expression is Expr.Variable variable)
                {
                    if (!registers.TryGetValue(variable.Name, out int register))
                    {
                        owner.Operand(YRegisterTag, Array.IndexOf(saved, Array.IndexOf(parameters, variable.Name)) - trimmed);
                    }
                    else if (arithmeticInput && fields[variable.Name] == 1 && (facts & PairFacts.Length) != 0)
                    {
                        owner.EmitTypedRegister(register, IntegerTypeBits,
                            lower: (facts & PairFacts.PositiveLength) == PairFacts.PositiveLength ? 1 : 0);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, register);
                    }
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(expression, out Term constant);
                    owner.LiteralOperand(constant);
                }
            }
        }
    }
}
