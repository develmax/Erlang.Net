using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKeyedOptionDispatch(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return false;
            }

            return TryEmitPrefixedOptions(function, failure) || TryEmitGuardedOptions(function, failure);
        }

        private void EmitOptionTable(int register, int failure, IEnumerable<(Term Value, int Target)> arms)
        {
            var entries = arms.ToArray();
            owner.Op(SelectValue, XRegisterTag, register);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, entries.Length * 2);
            foreach (var (value, label) in entries)
            {
                owner.LiteralOperand(value);
                owner.Operand(LabelTag, label);
            }
        }

        private sealed record PrefixOption(
            Integer Start,
            Term[] Remaining,
            Expr.Call Decode,
            Term Name,
            Term Wrap,
            Term Value
        );

        private bool TryEmitPrefixedOptions(FunctionDefinition function, int failure)
        {
            var options = new List<PrefixOption>();
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        { Items: [Erlang.Pattern.Literal { Value: Integer start }, ..] prefix, Tail: Erlang.Pattern.Variable suffix }, var empty],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Literal wrap, var fixedValue,
                            Expr.Tuple { Items: [Expr.Literal key, Expr.Call decode] }]
                        }
                    }
                    || !IsEmptyListPattern(empty) || IsWildcard(suffix) || !MatchesVariables(decode.Arguments, suffix)
                    || !TryResolveOrdinaryCallTarget(decode, out _) || prefix.Any(term => term is not Erlang.Pattern.Literal)
                    || options.Any(option => option.Start.Equals(start)) || !AttributeLiteral.TryNormalizeConstant(fixedValue, out var constant))
                {
                    return false;
                }

                options.Add(new(
                    start,
                    prefix.Skip(1).Cast<Erlang.Pattern.Literal>().Select(value => value.Value).ToArray(),
                    decode,
                    key.Value,
                    wrap.Value,
                    constant
                ));
            }

            var layout = options.OrderByDescending(option => option.Start.Value).Select(option => (option, label: Label())).ToArray();
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitOptionTable(2, failure, layout.Reverse().Select(pair => ((Term)pair.option.Start, pair.label)));
            foreach (var (option, label) in layout)
            {
                Mark(label);
                foreach (Term value in option.Remaining)
                {
                    owner.EmitNonemptyList(3, failure);
                    owner.EmitListParts(
                        3,
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        3
                    );
                    EmitDecisionIndicator(2, value, failure);
                }

                owner.EmitNilTest(XRegisterTag, 1, failure);
                EmitFrameAllocation(4, 0);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(option.Decode, location);
                EmitOwnedRecordHeap(7, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(option.Name);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(option.Wrap);
                owner.LiteralOperand(option.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn();
            }

            return true;
        }

        private sealed record GuardedOptionArm(
            Atom Key,
            Expr.Call Convert,
            Atom Success,
            Atom Error,
            Atom Reason
        );

        private bool TryEmitGuardedOptions(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses.Count % 2 != 0 || function.Clauses.Count < 4)
            {
                return false;
            }

            var options = new List<GuardedOptionArm>();
            for (int i = 0; i < function.Clauses.Count; i += 2)
            {
                if (function.Clauses[i] is not
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input] },
                            Erlang.Pattern.Variable config], Guard: var guard,
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } convert, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable handle]
                                }],
                                Body: Expr.Tuple
                                {
                                    Items: [Expr.Literal wrap, Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal label, Expr.Variable output]
                                    }]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom failed }, Erlang.Pattern.Variable why]
                                }],
                                Body: Expr.Tuple { Items: [Expr.Literal status, Expr.Variable reason] }
                            }]
                        }
                    }
                    || function.Clauses[i + 1] is not
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal other, Erlang.Pattern.Variable variable] }, var ignored],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom error },
                                Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom wrong },
                                    Expr.Tuple { Items: [Expr.Literal name, Expr.Variable actual] }]
                            }]
                        }
                    }
                    || !IsWildcard(ignored) || IsWildcard(variable) || actual.Name != variable.Name
                    || !key.Equals(other.Value) || !key.Equals(label.Value) || !key.Equals(name.Value)
                    || !DistinctBindings(input, config, handle) || !DistinctBindings(input, config, why)
                    || !ok.Equals(wrap.Value) || ok.Equals(failed) || !failed.Equals(status.Value)
                    || output.Name != handle.Name || reason.Name != why.Name || !IsUnaryBif(guard, AutoImportNames.IsList, input)
                    || !MatchesVariables(convert.Arguments, input, config) || !TryResolveOrdinaryCallTarget(convert, out _)
                    || !localFunctions.TryGetValue((convert.Function, 2), out var target) || owner.IsDeclaredNative((convert.Function, 2))
                    || !target.Clauses.All(c => ReturnsPair(c.Body, ok, failed))
                    || options.Any(item => item.Key.Equals(key) || !item.Error.Equals(error) || !item.Reason.Equals(wrong)))
                {
                    return false;
                }

                options.Add(new(
                    key,
                    convert,
                    ok,
                    error,
                    wrong
                ));
            }

            var layout = options.OrderByDescending(option => option.Key.Name, StringComparer.Ordinal)
                .Select(option => (option, label: Label())).ToArray();
            int unchanged = Label();
            int invalid = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            EmitOptionTable(2, failure, layout.Reverse().Select(pair => ((Term)pair.option.Key, pair.label)));
            foreach (var (option, label) in layout)
            {
                Mark(label);
                owner.Op(IsList, LabelTag, invalid);
                owner.Operand(XRegisterTag, 3);
                EmitFrameAllocation(4, 0);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(option.Convert, location);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, option.Success.Name, unchanged);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitLookupTag(option.Key, 0);
                EmitLookupTag(option.Success, 0);
                owner.EmitFrameReturn();
            }
            Mark(unchanged);
            owner.EmitFrameReturn();
            Mark(invalid);
            EmitOwnedRecordHeap(6, 1);
            EmitLookupTag(options[0].Reason, 0);
            EmitLookupTag(options[0].Error, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            static bool ReturnsPair(Expr body, Atom first, Atom second) => body switch
            {
                Expr.Tuple { Items: [Expr.Literal tag, _] } => first.Equals(tag.Value) || second.Equals(tag.Value),
                Expr.Sequence sequence => ReturnsPair(sequence.Items[^1], first, second),
                Expr.Case choice => choice.Clauses.All(c => ReturnsPair(c.Body, first, second)),
                _ => false
            };
        }
    }
}
