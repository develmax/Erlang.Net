using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        internal static bool IsSizedMapper(Erlang.Pattern item, Expr body) =>
            item is Erlang.Pattern.Variable parameter && !IsWildcard(parameter)
            && body is Expr.Bits
            {
                Segments: [
                {
                    Type: BitSegmentTypes.Integer, IsStringLiteral: false, Size: null or Expr.Literal { Value: Integer { Value.Sign: > 0 } },
                    Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.ByteSize, Arguments: [Expr.Variable measured] }
                },
                { Type: BitSegmentTypes.Binary, IsStringLiteral: false, Size: null, Value: Expr.Variable data }]
            }
            && measured.Name == parameter.Name && data.Name == parameter.Name;

        private bool TryEmitSizedMapper(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !function.IsRecursiveListMapper || function.Arity != 1
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var item] }],
                    Body: Expr.List { Items: [Expr.Bits bits] }
                }
                || !IsSizedMapper(item, bits) || bits.Segments[0].Value is not Expr.Call count || !owner.ResolvesErlangBif(count)
                || ReadDynamicFields(bits) is not { } fields || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(count, location);
            EmitSizeInstruction(count.Function, 0, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            var at = EmitDynamicFields(
                fields,
                3,
                1,
                0,
                CallLocation(count, location),
                i =>
            {
                if (i == 0)
                {
                    owner.EmitTypedRegister(
                        2,
                        IntegerTypeBits,
                        0,
                        MaximumBitSize
                    );
                }
                else
                {
                    owner.EmitTypedRegister(1, MatchableTypeBits);
                }
            }
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            if (at != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitMappedListEnvelope(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data], Body: Expr.Call
                    {
                        Arguments: [Expr.List
                        {
                            Tail: null, Items: [
                        Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Call prepare, ..] } source] } map, ..]
                        } list]
                    } finish
                }]
                || IsWildcard(data) || !MatchesVariables(prepare.Arguments, data) || source.Arguments.Count >= FirstReservedXRegister
                || new[] { prepare, source, map, finish }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }
            var args = new List<Term>();
            var tail = new List<Term>();
            foreach (var item in source.Arguments.Skip(1).Concat(list.Items.Skip(1)))
            {
                if (!TryFoldSourceConstant(item, out var value))
                {
                    return false;
                }
                (args.Count < source.Arguments.Count - 1 ? args : tail).Add(value);
            }

            EmitFrameAllocation(1, 0);
            var at = EmitBranchCall(prepare, location);
            for (int i = args.Count - 1; i >= 0; --i)
            {
                owner.EmitConstant(args[i], i + 1);
            }
            at = EmitBranchCall(source, at);
            at = EmitBranchCall(map, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(tail.ToArray()));
            owner.Operand(XRegisterTag, 0);
            EmitRetiredBranch(finish, 0, at);

            return true;
        }
    }
}
