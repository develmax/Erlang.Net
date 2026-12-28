using L = Erlang.ListModuleNames;
using T = Erlang.BeamListArgument;

namespace Erlang;

internal static class BeamListCallFailureProof
{
    private const int MaximumLiteralCells = 1024;
    private const int MaximumArguments = 3;

    // OTP-29.2.1 beam_validator:validate_body_call/3, will_call_succeed/3
    // and beam_call_types:fails_on_conflict/3. This only drops a normal
    // continuation when a required type is disjoint or the return is none.
    // A registry override may still return. The interpreter admits try_case
    // only with the pending exceptional edge and its authentic saved trace.
    internal static bool Prove(
        BeamLinkedCode code,
        BeamLinkedFunction function,
        int callPc,
        int installation,
        int slot
    )
    {
        var instructions = code.Instructions;
        if (installation < function.FirstInstructionIndex || installation >= callPc
            || instructions[installation].Definition.Name != BeamTryNames.Install
            || callPc + 2 >= function.EndInstructionIndex
            || instructions[callPc + 1].Definition.Name != BeamLinkNames.Label
            || instructions[callPc + 2].Definition.Name != BeamTryNames.Case)
            return false;
        BeamOperand destination = instructions[callPc + 2].Operands[0];
        if (destination.Kind != BeamOperandParameters.Y || destination.Value != slot)
            return false;
        var call = instructions[callPc].Operands;
        var import = BeamExternalImports.Resolve(code, (int)call[1].Value);
        if (import.Module != L.Module || import.Arity is < 1 or > MaximumArguments || call[0].Value != import.Arity)
            return false;

        // Require one straight-line block. A type-table assertion, an
        // earlier overwritten literal or an unrelated predecessor never
        // furnishes a type for a register read here.
        Span<T> arguments = stackalloc T[MaximumArguments];
        arguments.Fill(T.Any);
        for (int pc = installation + 1; pc < callPc; ++pc)
        {
            var instruction = instructions[pc];
            if (instruction.Definition.Name is BeamLinkNames.Line or BeamOnLoadNames.InitY)
                continue;
            if (instruction.Definition.Name != BeamLinkNames.Move)
                return false;
            var operands = instruction.Operands;
            if (operands[1].Kind != BeamOperandParameters.X || operands[1].Value >= import.Arity)
                continue;
            BeamOperand value = operands[0];
            arguments[(int)operands[1].Value] = value.Kind switch
            {
                BeamOperandParameters.X when value.Value < import.Arity => arguments[(int)value.Value],
                BeamOperandParameters.Nil => T.Empty,
                BeamOperandParameters.Integer => T.NumberInteger,
                BeamOperandParameters.Atom => T.Other,
                BeamOperandParameters.LiteralValue => Classify(code.Structure.Literals[(int)value.Value]),
                _ => T.Any
            };
        }

        return Conflict(
            import,
            arguments[0],
            arguments[1],
            arguments[2]
        );
    }

    private static T Classify(Term value)
    {
        if (value is not Cons)
            return value switch
            {
                Nil => T.Empty,
                Integer => T.NumberInteger,
                FunctionTerm { Arity: 1 } => T.UnaryFunction,
                FunctionTerm => T.OtherFunction,
                Atom or FloatTerm or BitString or TupleTerm or MapTerm => T.Other,
                _ => T.Any
            };

        // lists_unzip_type/2 also intersects the joined element type
        // with an exact pair. Keep mixed or unknown element types broad.
        var first = ((Cons)value).Head;
        bool nonPair = first is Atom or Integer or FloatTerm or MapTerm or BitString or Nil or Cons;
        int remaining = MaximumLiteralCells;
        while (value is Cons cell)
        {
            if (remaining-- == 0)
                return T.Nonempty;
            nonPair &= cell.Head.GetType() == first.GetType();
            value = cell.Tail;
        }

        if (value is Nil)
            return nonPair ? T.NonPairCons : T.ProperCons;

        return Classify(value) == T.Any ? T.Nonempty : T.ImproperCons;
    }

    // beam_call_types:types(lists, ...), including operator aliases,
    // lists_map_type, lists_mapfold_type and the shared zip result shape.
    // Unknown imports and unrepresented refinements retain both edges.
    private static bool Conflict(
        BeamExternalImport import,
        T first,
        T second,
        T third
    )
        => (import.Function, import.Arity) switch
        {
            (L.Append or L.DropLast or L.Flatten or L.Reverse or L.Sort or L.UniqueSort, 1)
                or (L.Append, 2) => Disjoint(first, T.Proper),
            (L.Unzip, 1) => Disjoint(first, T.Empty | T.PairCons),
            (L.Subtract, 2) => Disjoint(first, T.Proper) || Disjoint(second, T.Proper),
            (L.All or L.Any or L.Member or L.DropWhile or L.TakeWhile or L.Search or L.SplitWith, 2)
                => Disjoint(second, T.List),
            (L.KeyMember, 3) => Disjoint(second, T.NumberInteger) || Disjoint(third, T.List),
            (L.KeyFind, 3) => Disjoint(third, T.List),
            (L.Prefix or L.Suffix, 2) => Disjoint(first, T.List) || Disjoint(second, T.List),
            (L.FoldLeft or L.FoldRight, 3) => Disjoint(third, T.Proper),
            (L.MapFoldLeft or L.MapFoldRight, 3) => Disjoint(third, T.Proper)
                || Disjoint(first, T.Function) && Disjoint(third, T.Empty),
            (L.Duplicate, 2) => Disjoint(first, T.NumberInteger),
            (L.Filter or L.Partition, 2) => Disjoint(second, T.Proper),
            (L.Map, 2) => Disjoint(first, T.UnaryFunction) || Disjoint(second, T.Proper),
            (L.Zip, 2) => Disjoint(first & second, T.Proper),
            (L.ZipWith, 3) => Disjoint(second & third, Disjoint(first, T.Function) ? T.Empty : T.Proper),
            _ => false
        };

    private static bool Disjoint(T actual, T required) => (actual & required) == T.None;
}
