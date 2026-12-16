using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Common integer arguments precede the distinguishing column. The
        // receiver class remains live across the later field predicates.
        private bool TryEmitWxIndexedCommands(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 3 || function.Arity + 2 > BeamWire.MaximumArity
                || function.Clauses is not [var first, var second]
                || ReadWxClassUnionObject(first.Patterns[0]) is null || ReadWxClassUnionObject(second.Patterns[0]) is null)
                return false;

            int prefix = SharedPrefix(first, second);
            if (prefix == 0 || ReadWxCommandRow(
                function,
                first,
                true,
                prefix
            ) is not { } a
                || ReadWxCommandRow(
                    function,
                    second,
                    true,
                    prefix
                ) is not { } b || a.Converts == b.Converts
                || a.Options && b.Options)
                return false;

            int arity = function.Arity;
            EmitDetailRecordTest(
                0,
                4,
                Term.A("wx_ref"),
                failure
            );
            for (int i = 1; i <= prefix; i++)
                EmitWxFoldTypeTest(IsInteger, i, failure);

            owner.EmitTuplePart(0, 2, arity);
            int retry = Label();
            EmitArm(a, retry);
            Mark(retry);
            EmitArm(b, failure);

            return true;

            void EmitArm(WxCommandRow arm, int rejected)
            {
                if (arm.Width > 0)
                    EmitTupleArityGuard(prefix + 1, arm.Width, rejected);

                foreach (var test in arm.Tests)
                    EmitForwardGuard(test is ForwardGuard.FieldTest field ? field with { Scratch = arity + 1 } : test, rejected);

                EmitWxColumnCommand(arm, failure);
            }

            int SharedPrefix(Clause left, Clause right)
            {
                var x = IntegerColumns(left);
                var y = IntegerColumns(right);

                return x.Zip(y).Take(function.Arity - 2)
                    .TakeWhile((pair, index) => pair.First is ForwardGuard.Test { Opcode: IsInteger } test
                        && test.Register == index + 1 && pair.First == pair.Second).Count();
            }

            IEnumerable<ForwardGuard> IntegerColumns(Clause clause)
            {
                var plain = clause with
                {
                    Patterns = [new Erlang.Pattern.Variable(
                    ReadWxClassUnionObject(clause.Patterns[0])!.Value.Object), .. clause.Patterns.Skip(1)]
                };

                return clause.Guard is { } guard && ReadForwardParameters(plain) is { } inputs
                    && ReadForwardGuard(guard, inputs.Parameters, inputs.Fields) is { } parsed
                    ? FlattenForwardConjunction(parsed) : [];
            }
        }
    }
}
