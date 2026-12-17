using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record WxCommandRow(
            FunctionDefinition Command,
            int Width,
            ForwardGuard[] Tests,
            bool Receiver,
            bool Options,
            WxTextCommand? Text,
            bool Converts
        );

        // Analyze the guard columns independently of the command. Class aliases,
        // environment extraction and the original mapper are checked before any
        // label allocation or registration of lifted functions.
        private WxCommandRow? ReadWxCommandRow(
            FunctionDefinition function,
            Clause clause,
            bool receiver,
            int prefix = 0
        )
        {
            int first = receiver ? 1 + prefix : 0;
            var reference = ReadWxClassUnionObject(clause.Patterns[0]);
            if (receiver != (reference is not null) || clause.Guard is not { } guard
                || clause.Body is not Expr.Sequence { Items.Count: > 0 } sequence)
            {
                return null;
            }

            var plain = reference is { } obj
                ? clause with { Patterns = [new Erlang.Pattern.Variable(obj.Object), .. clause.Patterns.Skip(1)] } : clause;
            if (ReadForwardParameters(plain) is not { } inputs || inputs.Shapes.Count > 1
                || ReadForwardGuard(guard, inputs.Parameters, inputs.Fields) is not { } parsed)
            {
                return null;
            }

            int width = 0;
            if (inputs.Shapes is [(var register, var count)])
            {
                if (register != first || count < 1 || inputs.Fields.Count != count)
                {
                    return null;
                }
                width = count;
            }

            var names = inputs.Parameters.Concat(inputs.Fields.Keys).ToHashSet(StringComparer.Ordinal);
            if (reference is { } bound && (bound.Type == VariableScopeNames.Wildcard || !names.Add(bound.Type)
                || ReadWxClassTest(sequence.Items[0], bound.Type) is null))
            {
                return null;
            }

            var tests = FlattenForwardConjunction(parsed).Skip(prefix).ToArray();
            if (tests.Length != function.Arity - first + Math.Max(0, width - 1))
            {
                return null;
            }
            for (int i = 0; i < tests.Length; i++)
            {
                if (i < width)
                {
                    if (tests[i] is not ForwardGuard.FieldTest { Opcode: IsInteger } field || field.Register != first || field.Index != i)
                    {
                        return null;
                    }
                    continue;
                }
                int argument = first + i - Math.Max(0, width - 1);
                if (!IsWxTextGuard(tests[i], argument) && (tests[i] is not ForwardGuard.Test
                    {
                        Opcode: IsInteger or IsBinary or IsList
                    } test || test.Register != argument))
                {
                    return null;
                }
            }

            int cursor = first - prefix;
            int converted = 0;
            while (sequence.Items.ElementAtOrDefault(cursor) is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable output,
                    Value: Expr.Call
                    {
                        Module: "unicode", Function: "characters_to_binary", DynamicRemote: false, Arguments: [Expr.Variable item]
                    }
                })
            {
                if (width != 0 || converted >= tests.Length || !IsWxTextGuard(tests[converted], cursor + prefix)
                    || item.Name != inputs.Parameters[cursor + prefix] || !BindOnce(names, output))
                {
                    return null;
                }
                converted++;
                cursor++;
            }
            bool options = false;
            if (sequence.Items.ElementAtOrDefault(cursor) is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable mapper, Value: Expr.Fun { SelfName: null } lambda
                })
            {
                if (sequence.Items.ElementAtOrDefault(cursor + 1) is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call { DynamicRemote: false }
                    }
                    || tests[^1] is not ForwardGuard.Test { Opcode: IsList }
                    || ClosureCaptures.Capture(lambda, names.ToDictionary(name => name, _ => (Term)Nil.Value)).Count != 0
                    || !ReadWxOptions(lambda.Clauses, out _, out _) || !BindOnce(names, mapper, mapped))
                {
                    return null;
                }
                options = true;
                cursor += 2;
            }

            if (sequence.Items.Count - cursor is not (1 or 2)
                || sequence.Items[cursor] is not Expr.Call { DynamicRemote: false, Arguments: [.., Expr.Case environment, _] }
                || !UsesFreshWxEnvironment(environment, names)
                || sequence.Items.Count > cursor + 1 && sequence.Items[^1] is not Expr.Call { DynamicRemote: false }
                || tests.Skip(converted).Any(test => test is ForwardGuard.Disjunction))
            {
                return null;
            }

            var command = function with { Clauses = [clause] };
            WxTextCommand? text = null;
            if (receiver)
            {
                if (prefix == 0 && converted > 0 && (options || function.Arity != 3)
                    || prefix > 0 && (converted > 1 || sequence.Items.Count - cursor != 2)
                    || !TryEmitWxObjectCommand(
                        command,
                        function.Arity,
                        validateOnly: true,
                        preparedReceiverGuards: true
                    ))
                {
                    return null;
                }
            }
            else if (converted > 0)
            {
                if (ReadWxTextCommand(clause) is not { Options: not null } conversion)
                {
                    return null;
                }
                text = conversion;
            }
            else if (options)
            {
                if (!TryEmitWxStaticScalarOptions(
                    command,
                    null,
                    validateOnly: true,
                    dimensionTuple: width > 0
                ))
                {
                    return null;
                }
            }
            else
            {
                // Field tests and the tuple shape are emitted by the group.
                // The command consumes the complete alias in its original X slot.
                var scalar = clause with
                {
                    Patterns = inputs.Parameters.Select(name => (Erlang.Pattern)new Erlang.Pattern.Variable(name)).ToArray(),
                    Guard = null
                };
                command = function with { Clauses = [scalar] };
                if (sequence.Items.Count != 2 || !TryEmitWxStaticCommand(command, validateOnly: true))
                {
                    return null;
                }
            }

            return new(
                command,
                width,
                tests,
                receiver,
                options,
                text,
                converted != 0
            );
        }

        private void EmitWxColumnCommand(WxCommandRow row, int failure)
        {
            if (row.Receiver)
            {
                TryEmitWxObjectCommand(
                    row.Command,
                    row.Command.Arity,
                    functionFailure: failure,
                    preparedReceiverGuards: true
                );
            }
            else if (row.Text is { } text)
            {
                EmitWxTextCommand(text, failure, preparedGuards: true);
            }
            else if (row.Options)
            {
                TryEmitWxStaticScalarOptions(
                    row.Command,
                    failure,
                    validateOnly: false,
                    dimensionTuple: row.Width > 0,
                    preparedGuards: true
                );
            }
            else
            {
                TryEmitWxStaticCommand(row.Command, failure);
            }
        }

        private bool TryEmitWxCommandColumns(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is < 2 or > 4 || function.Clauses.Count < 2)
            {
                return false;
            }

            var prefix = ReadGuardedLocalForward(function.Clauses[0]);
            var clauses = function.Clauses.Skip(prefix is null ? 0 : 1).ToArray();
            if (clauses.Length < 2)
            {
                return false;
            }

            bool receiver = ReadWxClassUnionObject(clauses[0].Patterns[0]) is not null;
            int first = receiver ? 1 : 0;
            ForwardGuard[] leading = [];
            if (prefix is not null)
            {
                if (!prefix.AddsEmptyList || prefix.Shapes.Count != 0)
                {
                    return false;
                }
                leading = FlattenForwardConjunction(prefix.Tests).ToArray();
                if (leading.Length != function.Arity || receiver && leading[0] is not ForwardGuard.Test
                    {
                        Opcode: IsTaggedTuple, Register: 0, Arity: 4, Tag.Name: "wx_ref"
                    }
                    || !leading.Skip(first).SequenceEqual(Enumerable.Range(first, function.Arity - first)
                        .Select(i => new ForwardGuard.Test(IsInteger, i))))
                {
                    return false;
                }
            }

            var rows = new List<WxCommandRow>();
            foreach (var clause in clauses)
            {
                if (ReadWxCommandRow(function, clause, receiver) is not { } row)
                {
                    return false;
                }
                rows.Add(row);
            }

            var tupleAt = rows.FindIndex(row => row.Width > 0);
            var textAt = rows.FindIndex(row => row.Converts);
            if (tupleAt < 0)
            {
                // The next text clause must retry the entire disjunction.
                if (!receiver || prefix is not null || rows is not [
                    { Tests: [_, ForwardGuard.Test { Opcode: IsInteger }], Converts: true },
                    { Tests: [_, ForwardGuard.Disjunction], Converts: true }
                ])
                {
                    return false;
                }
            }
            else if (rows.Skip(tupleAt).Any(row => row.Width != rows[tupleAt].Width)
                || receiver && textAt >= 0 || !receiver && textAt != tupleAt - 1
                || !receiver && rows.Count(row => row.Converts) != 1
                || prefix is not null && (receiver ? tupleAt != 0 : textAt != 0))
            {
                return false;
            }

            int arity = function.Arity;
            bool retained = receiver && prefix is null;
            if (receiver)
            {
                EmitDetailRecordTest(
                    0,
                    4,
                    Term.A("wx_ref"),
                    failure
                );
                if (retained)
                {
                    owner.EmitTuplePart(0, 2, arity);
                }
            }

            if (prefix is not null)
            {
                int commands = Label();
                foreach (var test in leading.Skip(first))
                {
                    EmitForwardGuard(test, commands);
                }
                owner.EmitConstant(Nil.Value, arity);
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, arity + 1);
                owner.Operand(LabelTag, prefix.Entry);
                Mark(commands);
            }

            int firstMapper = owner.closures.Count;
            int cursor = 0;
            while (cursor < rows.Count)
            {
                int start = cursor++;
                var initial = rows[start];
                // Keep text alternatives distinct: each short-circuiting guard
                // rejoins the next source clause through its own failure edge.
                while (!initial.Converts && cursor < rows.Count && !rows[cursor].Converts && rows[cursor].Width == initial.Width)
                {
                    cursor++;
                }
                int groupFailure = cursor == rows.Count ? failure : Label();
                int shared = 0;
                if (!initial.Converts)
                {
                    if (initial.Width > 0)
                    {
                        EmitTupleShapeTest(
                            XRegisterTag,
                            first,
                            initial.Width,
                            groupFailure
                        );
                    }
                    while (shared < initial.Tests.Length && rows.Skip(start + 1).Take(cursor - start - 1)
                        .All(row => row.Tests[shared] == initial.Tests[shared]))
                    {
                        var test = initial.Tests[shared];
                        if (test is ForwardGuard.FieldTest field && retained)
                        {
                            test = field with { Scratch = arity + 1 };
                        }
                        EmitForwardGuard(test, groupFailure);
                        shared++;
                    }
                    if (receiver && !retained)
                    {
                        // The initial forwarding clause does not use the class.
                        // Reuse the tuple scratch only after its final guard.
                        owner.EmitTuplePart(0, 2, arity);
                        retained = true;
                    }
                }

                for (int i = start; i < cursor; i++)
                {
                    var row = rows[i];
                    int next = i + 1 == cursor ? groupFailure : Label();
                    for (int k = shared; k < row.Tests.Length; k++)
                    {
                        var test = row.Tests[k];
                        if (test is ForwardGuard.FieldTest field && retained)
                        {
                            test = field with { Scratch = arity + 1 };
                        }
                        // The first text predicate excludes all following tuple
                        // shapes, so another text test can fail directly.
                        int miss = row.Text is not null && k > 0 && test is ForwardGuard.Disjunction
                            && cursor == tupleAt ? failure : next;
                        EmitForwardGuard(test, miss);
                    }
                    EmitWxColumnCommand(row, failure);
                    if (i + 1 < cursor)
                    {
                        Mark(next);
                    }
                }

                if (cursor < rows.Count)
                {
                    Mark(groupFailure);
                }
            }

            // As in TryEmitWxMappedTextOverload, the two mapped scalar
            // branches keep their Core definition order. The tuple group
            // instead belongs to a separate pattern alternative.
            if (!receiver && textAt > 0 && rows[textAt - 1].Options && rows[textAt].Options
                && owner.closures.Count == firstMapper + 2)
            {
                for (int i = firstMapper; i < owner.closures.Count; i++)
                {
                    owner.closures[i] = owner.closures[i] with { ForwardDefinitionOrder = true };
                }
            }

            return true;
        }
    }
}
