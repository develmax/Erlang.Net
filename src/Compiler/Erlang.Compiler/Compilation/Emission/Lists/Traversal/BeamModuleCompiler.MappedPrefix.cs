using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixPath(
            Expr.Call Outer,
            Expr.Call Join,
            Expr.Call Node,
            Term Prefix
        );

        private PrefixPath? ReadPrefixPath(Expr expression, Erlang.Pattern.Variable tail, Erlang.Pattern.Variable? context)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Call
                    {
                        Arguments: [
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.List
                            {
                                Items: [var prefix,
                        Expr.Call { Function: AutoImportNames.Node, Arguments.Count: 0 } node], Tail: null
                            },
                            Right: Expr.Variable rest
                        }]
                    } join, ..]
                } outer
                || tail.Name != rest.Name || !AttributeLiteral.TryNormalizeConstant(prefix, out var constant)
                || !owner.ResolvesErlangBif(node) || !TryResolveOrdinaryCallTarget(join, out _) || !TryResolveOrdinaryCallTarget(outer, out _)
                || (context is null ? outer.Arguments.Count != 1 : outer.Arguments is not [_, Expr.Variable arg] || arg.Name != context.Name))
            {
                return null;
            }

            return new(
                outer,
                join,
                node,
                constant
            );
        }

        private sealed record PrefixTail(
            Expr.Call Tail,
            Expr.Binary Append,
            Term Prefix,
            int Entry
        );

        private PrefixTail? ReadPrefixTail(
            Expr expression,
            Erlang.Pattern.Variable format,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable args
        )
        {
            if (expression is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable first } append,
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.List { Items: [Expr.Variable value], Tail: null },
                        Right: Expr.Variable last
                    }]
                } tail || first.Name != format.Name || last.Name != args.Name || value.Name != item.Name
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var constant) || !entries.TryGetValue((tail.Function, 2), out int entry))
            {
                return null;
            }

            return new(
                tail,
                append,
                constant,
                entry
            );
        }

        private bool TryEmitMappedPrefix(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable data, Erlang.Pattern.Variable format, Erlang.Pattern.Variable args],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable input, Value: Expr.Call
                                {
                                    Function: AutoImportNames.TupleToList,
                                    Arguments: [Expr.Call { Arguments.Count: 0 } source]
                                } convert
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable callback, Value: Expr.Fun { SelfName: null } closure },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Call { Module: null, DynamicRemote: false } map]
                                } flatten
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable key, Value: Expr.If
                                {
                                    Clauses: [
                                    { Guard: var check, Body: var withContext },
                                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var without }]
                                }
                            },
                        Expr.Case
                            {
                                Value: Expr.Call effect, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: var yes },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom error },
                                Erlang.Pattern.Variable reason]
                                    }], Body: var no
                                }]
                            } choice]
                        }
                    }]
                || !DistinctBindings(
                    context,
                    data,
                    format,
                    args,
                    input,
                    callback,
                    prepared,
                    key,
                    reason
                )
                || (!IsOrdinaryProducer(source) && source is not { Module: ErlangModuleNames.Module, Function: ErlangClockNames.Timestamp, DynamicRemote: false }) || !owner.ResolvesErlangBif(convert) || !MatchesVariables(map.Arguments, input, callback)
                || !localFunctions.TryGetValue((map.Function, 2), out var mapper) || mapper.StaticListClosureTarget is null
                || !TryResolveOrdinaryCallTarget(flatten, out _) || !IsUnaryBif(check, AutoImportNames.IsList, context)
                || ReadPrefixPath(withContext, prepared, context) is not { } included || ReadPrefixPath(without, prepared, null) is not { } omitted
                || !MatchesVariables(effect.Arguments, key, data) || !TryResolveOrdinaryCallTarget(effect, out _)
                || ReadPrefixTail(
                    yes,
                    format,
                    key,
                    args
                ) is not { } positive || ReadPrefixTail(
                    no,
                    format,
                    reason,
                    args
                ) is not { } negative)
            {
                return false;
            }

            int alternate = Label();
            int join = Label();
            int atom = Label();
            int failed = Label();
            EmitBranchFrame(4, 0);
            var previous = EmitBranchCall(source, location);
            previous = EmitBranchCall(convert, previous);
            owner.EmitClosureAllocation(0, 1, 1);
            EmitGeneralClosure(closure, heapChecked: true, destination: 1);
            previous = EmitBranchCall(map, previous);
            previous = EmitBranchCall(flatten, previous);
            owner.Op(IsList, LabelTag, alternate);
            owner.Operand(YRegisterTag, 3);
            EmitPath(included, true);
            JumpTo(join);
            Mark(alternate);
            EmitPath(omitted, false);
            Mark(join);
            ReloadOutgoingY(2, 1);
            owner.EmitSlotKills([2]);
            ReloadOutgoingY(3, 0);
            previous = EmitBranchCall(effect, previous);
            SaveOutgoingX(0, 2);
            EmitCheckedPairSelector(error, atom, failed);
            EmitLast(negative, true);
            Mark(atom);
            owner.EmitAtomTest(0, ok.Name, failed);
            EmitLast(positive, false);
            Mark(failed);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void EmitPath(PrefixPath path, bool useContext)
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, path.Node.Function, 0));
                owner.Operand(XRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                EmitBranchCons(() => owner.LiteralOperand(path.Prefix), 0, 0);
                if (!useContext)
                {
                    owner.EmitSlotKills([3]);
                }

                var at = EmitBranchCall(path.Join, previous);
                if (useContext)
                {
                    ReloadOutgoingY(3, 1);
                    owner.EmitSlotKills([3]);
                }

                EmitBranchCall(path.Outer, at);
                SaveOutgoingX(0, 3);
            }

            void EmitLast(PrefixTail plan, bool extract)
            {
                ReloadOutgoingY(1, 1);
                owner.EmitSlotKills([1, extract ? 3 : 2]);
                owner.EmitConstant(plan.Prefix, 0);
                var at = previous;
                owner.EmitArithmeticLine(plan.Append.SourceLine, ref at);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                if (extract)
                {
                    EmitSavedTuplePart(
                        2,
                        1,
                        XRegisterTag,
                        1
                    );
                }

                owner.Op(PutList, extract ? XRegisterTag : YRegisterTag, extract ? 1 : 3);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitTailLocal(owner.LocalCallTarget(plan.Tail.Function, 2, plan.Entry), 2, 4);
            }
        }

        private bool TryEmitJoinedBinaryGuards(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable data,
                    Erlang.Pattern.Variable state], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable flag, Value: Expr.Call { Arguments.Count: 0 } read },
                        Expr.Match { Pattern: Erlang.Pattern.Variable option, Value: Expr.Call { Arguments: [Expr.Literal key] } lookup },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var check, Right: var guard },
                                    Right: var firstBinary
                                }, Body: Expr.Call { Module: null, DynamicRemote: false } first
                            },
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var enabled, Right: var same },
                                    Right: var secondBinary
                                }, Body: Expr.Call { Module: null, DynamicRemote: false } second
                            },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [
                                    Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable original } append,
                                    Expr.Variable extra]
                                } fallback
                            }]
                        }]
                    }
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    data,
                    state,
                    flag,
                    option
                ) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !IsUnaryBif(check, AutoImportNames.IsList, option)
                || ComparedAtom(guard, state) is not { } required || !required.Equals(ComparedAtom(same, state))
                || ComparedAtom(enabled, flag) is not { } active || !IsUnaryBif(firstBinary, AutoImportNames.IsBinary, data)
                || !IsUnaryBif(secondBinary, AutoImportNames.IsBinary, data) || first.Function != second.Function
                || !MatchesVariables(
                    first.Arguments,
                    option,
                    data,
                    a,
                    b
                ) || !MatchesVariables(
                    second.Arguments,
                    option,
                    data,
                    a,
                    b
                )
                || !entries.TryGetValue((first.Function, 4), out int selected) || !entries.TryGetValue((fallback.Function, 2), out int tail)
                || original.Name != a.Name || extra.Name != b.Name || !AttributeLiteral.TryNormalizeConstant(prefix, out var literal))
            {
                return false;
            }

            int alternate = Label();
            int join = Label();
            int reject = Label();
            EmitBranchFrame(4, 1);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(lookup, at);
            owner.Op(IsList, LabelTag, alternate);
            owner.Operand(XRegisterTag, 0);
            Test(1, required);
            JumpTo(join);
            Mark(alternate);
            Test(0, active);
            Test(1, required);
            Mark(join);
            owner.Op(IsBinary, LabelTag, reject);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(4, 2);
            EmitTailLocal(owner.LocalCallTarget(first.Function, 4, selected), 4, 5);
            Mark(reject);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                YRegisterTag,
                3,
                YRegisterTag,
                4
            );
            EmitRangeTrim(4, 1);
            owner.EmitConstant(literal, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            ReloadOutgoingY(0, 1);
            EmitTailLocal(owner.LocalCallTarget(fallback.Function, 2, tail), 2, 1);

            return true;

            static Atom? ComparedAtom(Expr condition, Erlang.Pattern.Variable value) => condition is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual, Left: Expr.Variable x,
                Right: Expr.Literal { Value: Atom literal }
            } && x.Name == value.Name ? literal : null;

            void Test(int slot, Atom expected)
            {
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(YRegisterTag, slot);
                owner.LiteralOperand(expected);
            }
        }
    }
}
