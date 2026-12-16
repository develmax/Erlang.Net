using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedMapSeeds(FunctionDefinition function, int failure)
        {
            return CanEmitClosedTryTuple(function) && owner.receiveScratchRegisters is null
                && (TryEmitTupleMapSeed(function, failure) || TryEmitTaggedMapFold(function, failure) || TryEmitPairedRequestSeed(function));
        }

        private bool TryEmitTupleMapSeed(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable last] }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call { Arguments: [var action, Expr.Variable source] } prepare },
                            Expr.Match { Pattern: Erlang.Pattern.Variable map, Value: Expr.Map { Base: null } build },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call { Arguments: [Expr.Variable seed, Expr.Variable extra] } consume
                        },
                            Expr.Tuple { Items: [.., Expr.Variable output] } product
                        ]
                    }
                }
            ]
                || !DistinctBindings(
                    first,
                    second,
                    last,
                    token,
                    map,
                    result
                ) || first.Name != source.Name
                || seed.Name != map.Name || extra.Name != last.Name || result.Name != output.Name
                || !AttributeLiteral.TryNormalizeConstant(action, out var prefix)
                || !TryResolveOrdinaryCallTarget(prepare, out var setupModule)
                || !TryResolveOrdinaryCallTarget(consume, out var target))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var part in product.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(part, out var value))
                {
                    return false;
                }
                constants.Add(value);
            }

            var values = new Dictionary<Atom, (int Tag, int Register, Term? Constant)>();
            bool hasSelf = false;
            Expr.Call? factory = null;
            foreach (var field in build.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom key } || values.ContainsKey(key))
                {
                    return false;
                }

                if (field.Value is Expr.Variable variable)
                {
                    if (variable.Name == first.Name)
                    {
                        values.Add(key, (YRegisterTag, 2, null));
                    }
                    else if (variable.Name == second.Name)
                    {
                        values.Add(key, (XRegisterTag, 1, null));
                    }
                    else if (variable.Name == token.Name)
                    {
                        values.Add(key, (YRegisterTag, 0, null));
                    }
                    else
                    {
                        return false;
                    }
                }
                else if (field.Value is Expr.Call { DynamicRemote: false, Arguments.Count: 0 } functionCall)
                {
                    if (functionCall.Function == AutoImportNames.Self && owner.ResolvesErlangBif(functionCall) && factory is null)
                    {
                        hasSelf = true;
                        values.Add(key, (YRegisterTag, 1, null));
                    }
                    else if (hasSelf && factory is null && TryResolveOrdinaryCallTarget(functionCall, out var module))
                    {
                        factory = functionCall with { Module = module };
                        values.Add(key, (XRegisterTag, 0, null));
                    }
                    else
                    {
                        return false;
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(field.Value, out var literal))
                {
                    values.Add(key, (0, 0, literal));
                }
                else
                {
                    return false;
                }
            }

            if (factory is null || !values.Values.Any(v => v.Tag == XRegisterTag && v.Register == 1))
            {
                return false;
            }

            owner.EmitTupleCheck(0, 3, failure);
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(0, 3);
            EmitRangeProjection(0, 0, 2);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(prefix, 0);
            var at = EmitBranchCall(prepare with { Module = setupModule }, location);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Self, 0));
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(factory, at);
            EmitSavedRecordField(3, 1, 1);
            EmitMapInstruction(
                false,
                0,
                null,
                2,
                values.Count
            );
            foreach (var (key, operand) in values.OrderBy(p => p.Key, MapKeyOrder))
            {
                owner.LiteralOperand(key);
                if (operand.Constant is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(operand.Tag, operand.Register);
                }
            }

            EmitSavedRecordField(3, 2, 1);
            EmitRangeTrim(4, 0);
            EmitBranchCall(consume with { Module = target }, at);
            EmitOwnedRecordHeap(product.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, product.Items.Count);
            foreach (var constant in constants)
            {
                owner.LiteralOperand(constant);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool HasOnlyMapFoldSeeds(FunctionDefinition function, Expr.Call next, Expr.Call skip)
        {
            bool seed = false;

            return HasOnlyLocalCalls(
                function,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(call, next) || ReferenceEquals(call, skip))
                {
                    return true;
                }

                if (call.Arguments[0] is Expr.Map or Expr.Literal { Value: MapTerm })
                {
                    seed = true;

                    return true;
                }

                if (call.Arguments[0] is not Expr.Variable source || owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is not Expr.Sequence sequence || !HasUnshadowedInvocation(row, call))
                    {
                        continue;
                    }

                    // Only earlier assignments in the same outer sequence dominate this invocation.
                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(e => ReferenceEquals(e, call)))
                        {
                            break;
                        }

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Map or Expr.Literal { Value: MapTerm } }
                            && bound.Name == source.Name)
                        {
                            seed = true;

                            return true;
                        }
                    }
                }

                return false;
            }
            ) && seed;
        }

        private bool TryEmitTaggedMapFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable original, var nil], Body: Expr.Variable finish },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.List { Items: [var shape], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: null, Arguments: [Expr.Map { Base: Expr.Variable source } update, Expr.Variable tail]
                    } next
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable other, Erlang.Pattern.List { Items: [var wildcard], Tail: Erlang.Pattern.Variable remaining }],
                    Body: Expr.Call { DynamicRemote: false, Module: null } skip
                }
            ]
                || IsWildcard(original) || finish.Name != original.Name || !IsEmptyListPattern(nil)
                || !IsEffectWildcard(wildcard) || !DistinctBindings(other, remaining) || !MatchesVariables(skip.Arguments, other, remaining)
                || source.Name != input.Name || tail.Name != rest.Name || !DistinctBindings(input, rest)
                || next.Function != function.Name || skip.Function != function.Name
                || ReadEventRecord(shape) is not { Alias: null, Fields.Count: > 0 } tuple
                || tuple.Fields.ContainsKey(input.Name) || tuple.Fields.ContainsKey(rest.Name)
                || tuple.Fields.Count + 2 >= FirstReservedXRegister || update.Fields.Any(f => f.Exact)
                || ReadDirectMapFields(update) is not { Count: > 0 } fields || fields.Count != update.Fields.Count
                || fields.Values.Any(field => field is not Expr.Variable v || !tuple.Fields.ContainsKey(v.Name))
                || !HasOnlyMapFoldSeeds(function, next, skip))
            {
                return false;
            }

            int ignored = Label();
            int empty = Label();
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitRecordTest(
                ignored,
                XRegisterTag,
                2,
                tuple.Tag,
                tuple.Count
            );
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var (name, index) in tuple.Fields.OrderBy(pair => pair.Value))
            {
                int destination = registers.Count + 1 == tuple.Fields.Count ? 2 : registers.Count + 3;
                owner.EmitTuplePart(2, index, destination);
                registers.Add(name, destination);
            }

            EmitMapInstruction(
                false,
                0,
                0,
                registers.Count + 2,
                fields.Count
            );
            foreach (var (key, value) in fields)
            {
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, registers[((Expr.Variable)value).Name]);
            }

            EmitRegisterTailTarget(next, 2, location);
            Mark(ignored);
            EmitRegisterTailTarget(skip, 2, location);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitPairedRequestSeed(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable token,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments.Count: 0 } make
                        },
                            Expr.Case choice
                        ]
                    }
                } row
            ] || !HasUnconditionalParameters(row) || function.Arity == 0 || !owner.ResolvesErlangBif(make))
            {
                return false;
            }

            var arguments = row.Patterns.Cast<Erlang.Pattern.Variable>().Reverse().ToArray();
            var bound = arguments.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            if (!DistinctBindings([.. arguments, token]) || !bound.Add(token.Name)
                || ReadPairInspection(choice, bound) is not { } inspected
                || inspected.Otherwise is not { Patterns: [Erlang.Pattern.Variable unchanged], Body: Expr.Variable rejected }
                || rejected.Name != unchanged.Name || bound.Contains(unchanged.Name) || IsWildcard(unchanged)
                || inspected.Read.Arguments is not [
                    var prefix, Expr.Tuple
                {
                    Items: [Expr.Call { DynamicRemote: false, Function: AutoImportNames.Self, Arguments.Count: 0 } self,
                            Expr.Variable first, Expr.Variable option]
                }, var suffix
                ]
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var before) || !AttributeLiteral.TryNormalizeConstant(suffix, out var after)
                || !owner.ResolvesErlangBif(self) || first.Name != token.Name || option.Name != arguments[0].Name
                || inspected.Body is not Expr.Call { Arguments: [Expr.Variable target, Expr.Tuple request, var last] } tail
                || request.Items.Count == 0 || target.Name != inspected.Value.Name || !AttributeLiteral.TryNormalizeConstant(last, out var end)
                || !TryResolveOrdinaryCallTarget(tail, out var module))
            {
                return false;
            }

            arguments[0] = token;
            var fields = new List<(int Slot, Term? Literal)>();
            foreach (var item in request.Items)
            {
                if (item is Expr.Variable variable && arguments.Any(v => v.Name == variable.Name))
                {
                    fields.Add((Array.FindIndex(arguments, v => v.Name == variable.Name), null));
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out var literal))
                {
                    fields.Add((-1, literal));
                }
                else
                {
                    return false;
                }
            }

            int identity = Label();
            EmitBranchFrame(arguments.Length, 0);
            Call(ErlangModuleNames.Module, AutoImportNames.MakeRef, 0);
            EmitOwnedRecordHeap(4, 1);
            EmitReceiverSelf(1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(after, 2);
            owner.EmitConstant(before, 0);
            var at = EmitBranchCall(inspected.Read, location);
            owner.EmitRecordTest(
                identity,
                XRegisterTag,
                0,
                inspected.Tag,
                2
            );
            EmitOwnedRecordHeap(fields.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            foreach (var (slot, constant) in fields)
            {
                if (constant is not null)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(YRegisterTag, slot);
                }
            }

            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(end, 2);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), at, arguments.Length);
            Mark(identity);
            owner.EmitFrameReturn(arguments.Length);

            return true;
        }
    }
}
