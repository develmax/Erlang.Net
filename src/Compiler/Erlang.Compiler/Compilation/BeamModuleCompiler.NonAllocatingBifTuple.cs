using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedBifTuple(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable key] },
                        .., Pattern.Variable state],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal, Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Variable argument]
                        } read, Expr.Variable retained]
                    } tuple
                } first,
                {
                    Guard: null, Patterns: [.., Pattern.Variable other],
                    Body: Expr.Tuple { Items: [Expr.Literal left, Expr.Literal right, Expr.Variable returned] }
                } last]
                || !IndependentVariables(first.Patterns.Skip(1), key) || !IndependentVariables(last.Patterns)
                || IsWildcard(key) || IsWildcard(state) || IsWildcard(other)
                || argument.Name != key.Name || retained.Name != state.Name || returned.Name != other.Name
                || !owner.ResolvesErlangBif(read))
            {
                return false;
            }

            // get/1 is non-allocating and cannot fail. Place the heap test on the successful edge
            // while the input tuple is still intact, then reuse X0 for the key and result.
            int fallback = Label();
            int live = function.Arity;
            var parameters = first.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name).Prepend(key.Name).ToArray();
            if (!TryEmitPreparedBifOperands(
                tuple,
                parameters,
                beforeHeap: () => owner.EmitRecordTest(
                    fallback,
                    XRegisterTag,
                    0,
                    tag,
                    2
                ),
                afterHeap: () => owner.EmitTuplePart(0, 1, 0)
            ))
            {
                return false;
            }

            Mark(fallback);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, live);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            owner.LiteralOperand(left.Value);
            owner.LiteralOperand(right.Value);
            owner.Operand(XRegisterTag, live - 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitPreparedBifOperands(FunctionDefinition function)
        {
            if (function.Clauses.Count == 2 && CanUseEntryTypeFacts() && recursiveClosure is null)
            {
                return TryEmitProjectedBifTuple(function);
            }

            if (function.Clauses is not [{ Guard: null } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(pattern => pattern.Name).ToArray();
            if (clause.Body is Expr.Sequence { Items: [_, .., Expr.Call tail] } sequence)
            {
                return TryEmitPreparedBifTail(sequence, tail, parameters);
            }

            return TryEmitPreparedBifOperands(clause.Body, parameters);
        }

        private bool TryEmitPreparedBifTail(Expr.Sequence sequence, Expr.Call tail, string[] parameters)
        {
            if (ReadStraightCalls(sequence.Items.SkipLast(1).ToArray(), parameters) is not { } calls)
            {
                return false;
            }

            var prefix = new List<EntryCall>();
            string[] registers = parameters;
            foreach (var (call, result) in calls)
            {
                if (ReadEntryCall(call, registers) is not { } step)
                {
                    return false;
                }

                prefix.Add(step);
                registers = result is null ? [] : [result];
            }

            return TryEmitPreparedBifOperands(
                tail,
                registers,
                prefix,
                EntryCallLiveCount(prefix[0], parameters)
            );
        }

        private bool TryEmitPreparedBifOperands(
            Expr body,
            string[] parameters,
            IReadOnlyList<EntryCall>? prefix = null,
            int prefixLive = 0,
            Action? beforeHeap = null,
            Action? afterHeap = null
        )
        {
            Expr.Call? target = null;
            IReadOnlyList<Expr> operands;
            if (body is Expr.Tuple tuple)
            {
                operands = tuple.Items;
            }
            else if (body is Expr.List { Items: [Expr.Call head], Tail: Expr.Variable rest }
                && prefix is null && CanUseEntryTypeFacts())
            {
                operands = [head, rest];
            }
            else if (body is Expr.Call { DynamicRemote: false } call)
            {
                target = owner.ResolveImportedCall(call, entries);
                if (target.Module == ErlangModuleNames.Module
                    || (target.Module is null && !entries.ContainsKey((target.Function, target.Arguments.Count))))
                {
                    return false;
                }

                operands = target.Arguments;
            }
            else
            {
                return false;
            }

            var fields = new (int Register, Term? Literal)[operands.Count];
            var calls = new List<(int Field, Expr.Call Call, (int Register, Term? Literal)[] Arguments)>();
            var remainingReads = new int[parameters.Length];
            var occupied = new HashSet<int>();
            int live = 0;
            bool hasGcBif = false;
            for (int index = 0; index < operands.Count; index++)
            {
                Expr item = operands[index];
                if (TryReadOperand(item, out int register, out Term? literal))
                {
                    fields[index] = (register, literal);
                    if (register >= 0)
                    {
                        occupied.Add(register);
                    }

                    continue;
                }

                if (item is not Expr.Call { DynamicRemote: false } sourceCall)
                {
                    return false;
                }

                Expr.Call bif = owner.ResolveImportedCall(sourceCall, entries);
                if (bif.Module is not (null or ErlangModuleNames.Module) || !owner.ResolvesErlangBif(bif))
                {
                    return false;
                }

                bool gcBif = target is not null && !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                    && bif is { Function: AutoImportNames.Length, Arguments: [Expr.Variable] };
                hasGcBif |= gcBif;
                bool supported = gcBif || bif is
                { Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: [] }
                    or
                {
                    Function: AutoImportNames.Get or AutoImportNames.Hd or AutoImportNames.Tl
                        or AutoImportNames.Node or AutoImportNames.TupleSize, Arguments.Count: 1
                }
                    || IsElementGuardCall(bif)
                    || IsNonAllocatingBinaryGuardCall(bif);
                if (!supported)
                {
                    return false;
                }

                var arguments = new (int Register, Term? Literal)[bif.Arguments.Count];
                for (int argument = 0; argument < arguments.Length; argument++)
                {
                    if (!TryReadOperand(bif.Arguments[argument], out register, out literal))
                    {
                        return false;
                    }

                    arguments[argument] = (register, literal);
                    if (register >= 0)
                    {
                        remainingReads[register]++;
                    }
                }

                calls.Add((index, bif, arguments));
            }

            if (calls.Count == 0 || parameters.Length + calls.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            // At the single GC instruction, every X input is still from the
            // incoming call window. A later BIF region needs a fresh root computation.
            if (hasGcBif && (calls.Count != 1 || parameters.Length >= FirstReservedXRegister
                || fields.Length >= FirstReservedXRegister))
            {
                return false;
            }

            bool canFail = calls.Any(item => CanFail(item.Call));
            if (beforeHeap is not null && (canFail || target is not null || prefix is not null))
            {
                return false;
            }

            bool cons = body is Expr.List;
            int words = cons ? ConsHeapWords : fields.Length + 1;
            var previous = location;
            if (prefix is not null)
            {
                EmitFrameAllocation(prefixLive, 0);
                foreach (EntryCall step in prefix)
                {
                    EmitEntryCall(step, previous);
                    previous = CallLocation(step.Call, previous);
                }
            }
            else if (target is null && !canFail)
            {
                beforeHeap?.Invoke();
                EmitOwnedRecordHeap(words, live);
                afterHeap?.Invoke();
            }

            foreach (var (field, bif, arguments) in calls)
            {
                foreach (var (register, _) in arguments)
                {
                    if (register >= 0)
                    {
                        remainingReads[register]--;
                    }
                }

                int destination = target is not null && IsAvailable(field) ? field : 0;
                while (!IsAvailable(destination))
                {
                    destination++;
                }

                if (CanFail(bif))
                {
                    owner.EmitCallLine(bif, previous);
                    previous = CallLocation(bif, previous);
                }

                switch (arguments.Length)
                {
                    case 0:
                        EmitZeroGuardBif(bif.Function, destination);
                        break;
                    case 1:
                        if (hasGcBif)
                        {
                            owner.Op(GcBifOne, LabelTag, 0);
                            owner.Operand(BeamWire.UnsignedTag, live);
                            owner.Operand(
                                BeamWire.UnsignedTag,
                                owner.Import(ErlangModuleNames.Module, bif.Function, 1)
                            );
                        }
                        else
                        {
                            EmitUnaryGuardInstruction(bif.Function, 0);
                        }

                        WriteOperand(arguments[0].Register, arguments[0].Literal);
                        owner.Operand(XRegisterTag, destination);
                        break;
                    case 2:
                        owner.Op(BifTwo, LabelTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, bif.Function, 2));
                        WriteOperand(arguments[0].Register, arguments[0].Literal);
                        WriteOperand(arguments[1].Register, arguments[1].Literal);
                        owner.Operand(XRegisterTag, destination);
                        break;
                }

                fields[field] = (destination, null);
                occupied.Add(destination);
            }

            if (target is not null)
            {
                var moves = new List<(int Destination, int Source)>();
                var constants = new List<(int Destination, Term Value)>();
                for (int index = 0; index < fields.Length; index++)
                {
                    var (register, literal) = fields[index];
                    if (register < 0)
                    {
                        constants.Add((index, literal!));
                    }
                    else if (register != index)
                    {
                        moves.Add((index, register));
                    }
                }

                owner.EmitArgumentMoves(moves, constants);
                if (prefix is null)
                {
                    EmitRegisterTailTarget(target, fields.Length, hasGcBif ? previous : null);
                }
                else
                {
                    EmitPreparedFrameTail(new EntryCall(
                        target,
                        target.Module,
                        [],
                        []
                    ), previous, 0);
                }

                return true;
            }

            if (canFail)
            {
                EmitOwnedRecordHeap(words, occupied.Max() + 1);
            }

            if (cons)
            {
                owner.instructions.WriteByte(PutList);
            }
            else
            {
                owner.EmitTupleHeader(XRegisterTag, fields.Length);
            }
            foreach (var (register, literal) in fields)
            {
                WriteOperand(register, literal);
            }

            if (cons)
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.instructions.WriteByte(Return);

            return true;

            static bool CanFail(Expr.Call call) => call.Arguments.Count > 0
                && call.Function is not (AutoImportNames.Get or AutoImportNames.Min or AutoImportNames.Max);

            bool IsAvailable(int register) => !occupied.Contains(register)
                && (register >= remainingReads.Length || remainingReads[register] == 0);

            bool TryReadOperand(Expr expression, out int register, out Term? literal)
            {
                register = -1;
                literal = null;
                if (expression is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard)
                {
                    register = Array.IndexOf(parameters, variable.Name);
                    if (register >= 0)
                    {
                        live = Math.Max(live, register + 1);

                        return true;
                    }
                }

                if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    literal = constant;

                    return true;
                }

                return false;
            }

            void WriteOperand(int register, Term? literal)
            {
                if (register >= 0)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else
                {
                    owner.LiteralOperand(literal!);
                }
            }
        }
    }
}
