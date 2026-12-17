using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConvertedPair(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom first }, Pattern.Variable input, Pattern.Variable payload],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable arg] } normalize,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal test], Body: Expr.Literal result },
                        {
                            Guard: null, Patterns: [Pattern.Variable key], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Pattern.Variable converted, Value: Expr.Call transform },
                                Expr.Tuple
                                {
                                    Items: [Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Literal prefix,
                                        Right: Expr.Variable mapped
                                    } append, Expr.Variable forwarded]
                                }]
                            }
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom second }, Pattern.Variable source, Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { DynamicRemote: false, Function: AutoImportNames.ListToExistingAtom, Arguments: [Expr.Variable checkedName] } check,
                        Expr.Match { Pattern: Pattern.Variable temporary, Value: Expr.Call replace },
                        Expr.Match { Pattern: Pattern.Variable name, Value: Expr.Call { Arguments: [Expr.Variable intermediate] } lower },
                        Expr.Tuple
                        {
                            Items: [Expr.Call
                            {
                                Arguments: [Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Literal start, Right: Expr.Variable suffix
                                } join]
                            } finish, Expr.Variable last]
                        }]
                    }
                }]
                || first.Equals(second) || !DistinctBindings(
                    input,
                    payload,
                    key,
                    converted
                ) || !DistinctBindings(
                    source,
                    data,
                    temporary,
                    name
                )
                || arg.Name != input.Name || mapped.Name != converted.Name || forwarded.Name != payload.Name
                || checkedName.Name != source.Name || intermediate.Name != temporary.Name || suffix.Name != name.Name || last.Name != data.Name
                || !owner.ResolvesErlangBif(check) || !TryResolveOrdinaryCallTarget(normalize, out _)
                || !TryResolveOrdinaryCallTarget(lower, out _) || !TryResolveOrdinaryCallTarget(finish, out _)
                || ReadConstantTransform(transform, key) is not { } direct || ReadConstantTransform(replace, source) is not { } saved)
            {
                return false;
            }

            int primary = Label();
            int other = Label();
            int remap = Label();
            EmitAtomMatrixSelection(
                0,
                failure,
                new[] { (Key: first, Target: primary), (Key: second, Target: other) }
                .OrderBy(pair => pair.Key, Comparer<Atom>.Create(CompareAtoms))
            );
            Mark(other);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(check, location);
            owner.EmitConstant(saved.Second, 2);
            owner.EmitConstant(saved.First, 1);
            owner.EmitConstant(saved.Last, 3);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            TrimConsumedInput(1);
            at = EmitBranchCall(replace, at);
            at = EmitBranchCall(lower, at);
            Complete(
                start,
                join,
                at,
                finish
            );
            Mark(primary);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(normalize, location);
            owner.Op(ExactEqualTest, LabelTag, remap);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(test.Value);
            owner.EmitConstant(result.Value, 0);
            owner.EmitFrameReturn(1);
            Mark(remap);
            owner.EmitConstant(direct.Second, 2);
            owner.EmitConstant(direct.Last, 3);
            owner.EmitConstant(direct.First, 1);
            at = EmitBranchCall(transform, at);
            Complete(
                prefix,
                append,
                at,
                null
            );

            return true;

            void Complete(
                Expr.Literal literal,
                Expr.Binary operation,
                BeamSourceLocation previous,
                Expr.Call? conversion
            )
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(literal.Value, 0);
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                EmitAppend();
                if (conversion is not null)
                {
                    EmitBranchCall(conversion, previous);
                }

                EmitOwnedRecordHeap(3, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private (Term First, Term Second, Term Last)? ReadConstantTransform(Expr.Call call, Pattern.Variable input)
        {
            if (call.Arguments is not [Expr.Variable argument, Expr.Literal first, Expr.Literal second, var options]
                || input.Name != argument.Name || !TryFoldSourceConstant(options, out var literal)
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            return (first.Value, second.Value, literal);
        }

        private bool TryEmitAppendTupleBranches(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Variable first, var literal, Expr.Call left] } } simple,
                {
                    Guard: null, Body: Expr.Tuple
                    {
                        Items: [Expr.Variable second,
                    Expr.RecordAccess { Value: Expr.Variable record } field, Expr.Call right]
                    }
                } checkedClause
            ] || !HasUnconditionalParameters(checkedClause)
                || !AttributeLiteral.TryNormalizeConstant(literal, out Term middle)
                || simple.Patterns.Any(pattern => pattern is not (Erlang.Pattern.Literal or Erlang.Pattern.Variable))
                || simple.Patterns.Where(pattern => pattern is Pattern.Literal).Count() != 1)
            {
                return false;
            }

            int selector = Array.FindIndex(simple.Patterns.ToArray(), pattern => pattern is Pattern.Literal);
            var test = (Pattern.Literal)simple.Patterns[selector];
            if (test.Value is not Atom || test.Value.Equals(Term.A(field.Name))
                || checkedClause.Patterns[selector] is not Pattern.Variable named || named.Name != record.Name
                || record.Name == VariableScopeNames.Wildcard
                || !HasUnconditionalParameters(simple with
                {
                    Patterns = simple.Patterns.Select((pattern, index) => index == selector
                    ? new Pattern.Variable(VariableScopeNames.Wildcard) : pattern).ToArray()
                })
                || ReadAppendTupleBranch(simple, first, left) is not { } firstPlan
                || ReadAppendTupleBranch(checkedClause, second, right) is not { } secondPlan)
            {
                return false;
            }

            int recordBranch = Label();
            int badRecord = Label();
            owner.Op(ExactEqualTest, LabelTag, recordBranch);
            owner.Operand(XRegisterTag, selector);
            owner.LiteralOperand(test.Value);
            EmitBranch(firstPlan, null);
            Mark(recordBranch);
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                selector,
                Term.A(field.Name),
                field.Arity
            );
            EmitBranch(secondPlan, field);
            Mark(badRecord);
            owner.EmitLine(field.SourceLine == 0 ? location : new(field.PreprocessorFile, field.SourceLine));
            owner.Op(BadRecord, XRegisterTag, selector);

            return true;

            void EmitBranch(AppendTupleBranch plan, Expr.RecordAccess? projection)
            {
                bool keepsRecord = projection is not null;
                int frame = keepsRecord ? 3 : 2;
                int appendSlot = keepsRecord ? 1 : 0;
                EmitFrameAllocation(plan.Live, frame);
                if (keepsRecord)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        selector,
                        YRegisterTag,
                        0
                    );
                }

                owner.MoveRegister(
                    XRegisterTag,
                    plan.Retained,
                    YRegisterTag,
                    appendSlot
                );
                owner.MoveRegister(
                    XRegisterTag,
                    plan.Returned,
                    YRegisterTag,
                    appendSlot + 1
                );
                EmitEntryCallArguments(plan.Inner);
                var previous = location;
                owner.EmitArithmeticLine(plan.InnerLine, ref previous);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);

                foreach (var step in plan.Steps)
                {
                    if (step.Prefix is { } prefix)
                    {
                        EmitAppendPrefixInX1(prefix);
                    }
                    else
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    }

                    if (step.Left is { } constant)
                    {
                        owner.EmitConstant(constant, 0);
                    }
                    else
                    {
                        Load(appendSlot);
                        if (keepsRecord)
                        {
                            owner.InitStackSlot(appendSlot);
                        }
                        else
                        {
                            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                            owner.Operand(BeamWire.UnsignedTag, 1);
                            frame--;
                        }
                    }

                    owner.EmitArithmeticLine(step.Line, ref previous);
                    Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
                }

                owner.EmitCallLine(plan.Consumer, previous);
                Call(plan.Consumer.Module, plan.Consumer.Function, 1);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 1);
                if (projection is not null)
                {
                    EmitSavedRecordField(0, projection.Index, 1);
                }

                owner.EmitTupleHeader(XRegisterTag, 3, 0);
                owner.Operand(YRegisterTag, frame - 1);
                if (keepsRecord)
                {
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.LiteralOperand(middle);
                }

                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(frame);
            }
        }

        private sealed record AppendTupleBranch(
            EntryCall Inner,
            int InnerLine,
            int Live,
            int Retained,
            int Returned,
            List<(Term? Left, Term[]? Prefix, int Line)> Steps,
            Expr.Call Consumer
        );

        private AppendTupleBranch? ReadAppendTupleBranch(Clause clause, Expr.Variable returned, Expr.Call consumer)
        {
            if (consumer is not { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false, Arguments: [var body] })
            {
                return null;
            }

            string[] parameters = clause.Patterns.Select(pattern =>
                (pattern as Pattern.Variable)?.Name ?? VariableScopeNames.Wildcard).ToArray();
            int returnedRegister = Array.IndexOf(parameters, returned.Name);
            if (returnedRegister < 0 || returned.Name == VariableScopeNames.Wildcard)
            {
                return null;
            }

            var steps = new List<(Term? Left, Term[]? Prefix, int Line)>();
            int retained = -1;
            while (body is Expr.Binary { Operator: ErlangOperators.Append } append
                && append.Right is Expr.Binary { Operator: ErlangOperators.Append })
            {
                Term? left = null;
                if (append.Left is Expr.Variable { Name: not VariableScopeNames.Wildcard } value)
                {
                    if (retained >= 0 || (retained = Array.IndexOf(parameters, value.Name)) < 0)
                    {
                        return null;
                    }
                }
                else if (AppendPrefix(append.Left) is not null
                    || !AttributeLiteral.TryNormalizeConstant(append.Left, out left))
                {
                    return null;
                }

                Term[]? prefix = null;
                body = append.Right;
                if (body is Expr.Binary
                    {
                        Operator: ErlangOperators.Append,
                        Right: Expr.Binary { Operator: ErlangOperators.Append } remainder
                    } folded
                    && AppendPrefix(folded.Left) is { Count: > 0 } items
                    && items.All(item => AttributeLiteral.TryNormalizeConstant(item, out _)))
                {
                    prefix = items.Select(item =>
                    {
                        AttributeLiteral.TryNormalizeConstant(item, out Term term);

                        return term;
                    }).ToArray();
                    body = remainder;
                }

                steps.Add((left, prefix, append.SourceLine));
            }

            if (retained < 0 || retained == returnedRegister
                || body is not Expr.Binary { Operator: ErlangOperators.Append } inner
                || AppendPrefix(inner.Left) is not null
                || ReadEntryCall(new Expr.Call(ErlangModuleNames.Module, ErlangOperators.Append, [inner.Left, inner.Right]),
                    parameters) is not { } first)
            {
                return null;
            }

            steps.Reverse();

            return new(
                first,
                inner.SourceLine,
                parameters.Length,
                retained,
                returnedRegister,
                steps,
                consumer
            );
        }

        private void EmitAppendPrefixInX1(IReadOnlyList<Term> prefix)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * prefix.Count);
            owner.Operand(BeamWire.UnsignedTag, 1);
            for (int index = prefix.Count - 1; index >= 0; index--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(prefix[index]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, index == 0 ? 1 : 0);
            }
        }
    }
}
