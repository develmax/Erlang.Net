using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSkippedBinaryPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [BitPattern
                    {
                        Segments: [..,
                        {
                            Value: Erlang.Pattern.Variable tail, Specification: var rest
                        }] fields
                    }],
                    Body: Expr.Variable answer
                },
                { Guard: null, Patterns: [var any], Body: var other }]
                || fields.Count < 2 || !IsWildcard(any) || IsWildcard(tail) || tail.Name != answer.Name
                || !HasBinaryRemainder(rest) || !TryFoldSourceConstant(other, out var fallback))
            {
                return false;
            }

            long skipped = 0;
            foreach (var part in fields.SkipLast(1))
            {
                if (!IsWildcard(part.Value) || FixedSize(part.Specification) is not int count || count == 0)
                {
                    return false;
                }

                skipped += (long)count * part.Specification.Unit;
                if (skipped > int.MaxValue)
                {
                    return false;
                }
            }

            int miss = Label();
            EmitBitMatchStart(0, miss);
            EmitBitMatchHeader(
                0,
                miss,
                9,
                (int)skipped,
                rest.Unit
            );
            owner.Operand(AtomTag, owner.Intern(SkipBits));
            owner.Operand(BeamWire.UnsignedTag, (int)skipped);
            EmitByteTailOperands(1, 0, rest.Unit);
            owner.instructions.WriteByte(Return);
            Mark(miss);
            owner.EmitLiteralReturn(fallback);

            return true;
        }

        // A non-allocating nullary guard BIF leaves all input registers
        // intact. Reserve the tuple once and write the BIF result to a free X.
        private bool TryEmitNullaryTupleTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: var args,
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: var fields }] } target
                }]
                || !IndependentVariables(args) || args.Any(IsWildcard) || args.Count >= FirstReservedXRegister
                || !BindColumnCall(ref target))
            {
                return false;
            }

            var inputs = args.Cast<Erlang.Pattern.Variable>().Select((v, i) => (v.Name, i))
                .ToDictionary(v => v.Name, v => v.i, StringComparer.Ordinal);
            var operands = new List<Action>();
            Expr.Call? bif = null;
            foreach (var item in fields)
            {
                if (item is Expr.Variable name && inputs.TryGetValue(name.Name, out int index))
                {
                    operands.Add(() => owner.Operand(XRegisterTag, index));
                }
                else if (bif == null && item is Expr.Call { Arguments: [], Function: AutoImportNames.Node or AutoImportNames.Self } call
                    && owner.ResolvesErlangBif(call))
                {
                    bif = call;
                    operands.Add(() => owner.Operand(XRegisterTag, args.Count));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    operands.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }
            }

            if (bif == null)
            {
                return false;
            }

            EmitOwnedRecordHeap(fields.Count + 1, args.Count);
            EmitZeroGuardBif(bif.Function, args.Count);
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var emit in operands)
            {
                emit();
            }

            EmitPreparedTail(target, location);

            return true;
        }
    }
}
