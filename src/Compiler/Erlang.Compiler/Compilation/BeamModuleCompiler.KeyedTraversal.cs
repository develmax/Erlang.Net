using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record KeyedTraversal(
        Atom Tag,
        Atom Excluded,
        Integer? Limit,
        Expr.Call Action,
        Pattern.Variable? Capture,
        Expr.Binary? Arithmetic
    );

    private readonly Dictionary<(string Name, int Arity), KeyedTraversal> keyedTraversals = [];

    private KeyedTraversal? ReadKeyedTraversal(Expr.ListComprehension expression, bool discarded)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || expression.Items is not [var item]
            || expression.Qualifiers is not [
                ComprehensionQualifier.Generator
            {
                Strict: false, Source: Expr.Call { DynamicRemote: false },
                Pattern: Pattern.Tuple { Items: [var keyPattern, var valuePattern] }
            },
                ComprehensionQualifier.Filter
            {
                Expression: Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call { Function: AutoImportNames.IsAtom, DynamicRemote: false, Arguments: [Expr.Variable tested] } test,
                    Right: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable candidate, Right: Expr.Literal { Value: Atom excluded }
                    }
                }
            },
                ..
            ] || expression.Qualifiers.Count > 3 || !ResolvesErlangBif(test))
        {
            return null;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        if (valuePattern is not (Pattern.Variable or Pattern.Any))
        {
            return null;
        }

        string valueName = valuePattern is Pattern.Variable variable ? variable.Name : VariableScopeNames.Wildcard;
        Pattern.Variable? alias = null;
        if (keyPattern is AliasPattern pair)
        {
            (alias, keyPattern) = pair.Right is Pattern.Variable right
                ? (right, pair.Left) : (pair.Left as Pattern.Variable, pair.Right);
            if (alias is null || alias.Name == VariableScopeNames.Wildcard || !names.Add(alias.Name))
            {
                return null;
            }
        }
        if (keyPattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable key] }
            || key.Name == VariableScopeNames.Wildcard || !names.Add(key.Name) || tested.Name != key.Name || candidate.Name != key.Name
            || valueName != VariableScopeNames.Wildcard && !names.Add(valueName))
        {
            return null;
        }

        Integer? boundary = null;
        if (expression.Qualifiers.Count == 3)
        {
            if (expression.Qualifiers[2] is not ComprehensionQualifier.Filter qualifier)
            {
                return null;
            }
            var condition = qualifier.Expression;
            if (!discarded)
            {
                if (condition is not Expr.Unary { Operator: ErlangOperators.Not } negation)
                {
                    return null;
                }

                condition = negation.Operand;
            }
            if (condition is not Expr.Binary
                {
                    Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable actual, Right: Expr.Literal { Value: Integer bound }
                } || actual.Name != valueName || valueName == VariableScopeNames.Wildcard)
            {
                return null;
            }

            boundary = bound;
        }

        if (discarded)
        {
            return alias is not null
                && item is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable whole, Expr.Variable capture] } effect
                && whole.Name == alias.Name && capture.Name != VariableScopeNames.Wildcard && !names.Contains(capture.Name)
                && effect.Module is not null and not ErlangModuleNames.Module
                ? new(
                    tag,
                    excluded,
                    boundary,
                    effect,
                    new Pattern.Variable(capture.Name),
                    null
                )
                : null;
        }

        // The negated filter dominates the map expression. The matching
        // positive comparison cannot succeed a second time for this row.
        if (boundary is null || item is not Expr.Tuple
            {
                Items: [
            Expr.Variable projected, Expr.Call
                {
                    DynamicRemote: false, Module: null, Arguments: [Expr.If
                    {
                        Clauses: [
                        {
                            Patterns.Count: 0, Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.LessOrEqual,
                                Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer limit }
                            }
                        },
                        {
                            Patterns.Count: 0, Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus or ErlangOperators.Plus, Left: Expr.Variable source,
                                Right: Expr.Literal { Value: Integer }
                            } arithmetic
                        }
                    ]
                    }]
                } convert
        ]
            } || checkedValue.Name != valueName || source.Name != valueName || projected.Name != key.Name
            || !limit.Equals(boundary))
        {
            return null;
        }

        return new(
            tag,
            excluded,
            boundary,
            convert,
            null,
            arithmetic
        );
    }

    private (Expr.Call Call, FunctionDefinition Helper, BeamSourceLocation Location)? PlanKeyedTraversal(
        Expr.ListComprehension comprehension,
        BeamSourceLocation location,
        string name,
        bool discarded,
        Expr? append,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> declarations
    )
    {
        if (append is not null || ReadKeyedTraversal(comprehension, discarded) is not { } row
            || !TryReadRecursiveListFilter(comprehension.Qualifiers, out var filter)
            || filter is null || !ComprehensionGuard.IsTest(filter, sourceModule)
            || comprehension.Qualifiers[0] is not ComprehensionQualifier.Generator generator
            || row.Arithmetic is not null && !declarations.ContainsKey((row.Action.Function, 1)))
        {
            return null;
        }

        Pattern.Variable[] captures = row.Capture is { } capture ? [capture] : [];
        var mapped = row.Arithmetic is null ? comprehension.Items[0]
            : ((Expr.Tuple)comprehension.Items[0]) with
            {
                Items = [((Expr.Tuple)comprehension.Items[0]).Items[0], row.Action with { Arguments = [row.Arithmetic] }]
            };
        int line = generator.GeneratorLine != 0 ? generator.GeneratorLine
            : comprehension.PreprocessorLine != 0 ? comprehension.PreprocessorLine : comprehension.Source?.Line ?? location.Line;
        var at = new BeamSourceLocation(generator.GeneratorFile ?? comprehension.PreprocessorFile ?? location.File, line);
        var helper = BuildRecursiveMapping(
            name,
            generator.Pattern,
            mapped,
            captures,
            filter: (filter, true),
            discardResult: discarded
        ) with
        {
            HasProperListResult = true,
            IsRecursiveListMapper = true
        };
        var call = new Expr.Call(null, name, [generator.Source, .. captures.Select(argument => new Expr.Variable(argument.Name))])
        {
            SourceLine = at.Line,
            PreprocessorFile = at.File
        };

        if (declarations.ContainsKey((name, helper.Arity)))
        {
            return null;
        }

        return (call, helper, at);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitKeyedTraversal(FunctionDefinition function)
        {
            var signature = (function.Name, function.Arity);
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || !function.IsRecursiveListMapper
                || !(owner.layoutProbeSource ?? owner).keyedTraversals.TryGetValue(signature, out var row)
                || !TryResolveOrdinaryCallTarget(row.Action, out var module))
            {
                return false;
            }

            int arity = function.Arity;
            int entry = entries[signature];
            int skip = Label();
            int empty = Label();
            int invalid = Label();
            bool map = row.Arithmetic is not null;
            int head = arity;
            int key = head + (map || row.Limit is not null ? 1 : 0);
            int field = map ? key : key + 1;
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                0
            );
            EmitTupleArityGuard(head, 2, skip);
            owner.EmitTuplePart(head, 0, key);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                key,
                row.Tag,
                2
            );
            owner.EmitTuplePart(key, 1, field);
            owner.Op(IsAtom, LabelTag, skip);
            owner.Operand(XRegisterTag, field);
            owner.Op(ExactNotEqualTest, LabelTag, skip);
            owner.EmitTypedRegister(field, AtomTypeBits);
            owner.LiteralOperand(row.Excluded);
            if (row.Limit is { } bound)
            {
                owner.EmitTuplePart(head, 1, head);
                owner.Op(map ? IsLess : IsGreaterOrEqual, LabelTag, skip);
                owner.LiteralOperand(bound);
                owner.Operand(XRegisterTag, head);
            }

            if (row.Arithmetic is { Right: Expr.Literal offset } op)
            {
                var previous = location;
                owner.EmitArithmeticLine(op.SourceLine, ref previous);
                EmitCheckedArithmetic(op.Operator, field + 1);
                owner.EmitTypedRegister(head, AnyTypeBits, lower: TermOrderLowerBound(row.Limit!));
                owner.LiteralOperand(offset.Value);
                owner.Operand(XRegisterTag, head);
                EmitFrameAllocation(field + 1, 2);
                SaveOutgoingX(field, 0);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, head);
                previous = EmitBranchCall(row.Action with { Module = module }, previous);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                if (previous != location)
                {
                    owner.EmitLine(location);
                }
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                owner.EmitFrameReturn(2);
            }
            else
            {
                int saved = row.Limit is null ? 0 : 1;
                EmitFrameAllocation(key + 1, 2);
                SaveOutgoingX(saved, 0);
                SaveOutgoingX(1 - saved, 1);
                owner.MoveToX0(XRegisterTag, key);
                EmitBranchCall(row.Action with { Module = module }, location);
                ReloadOutgoingY(1 - saved, 1);
                ReloadOutgoingY(saved, 0);
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, entry);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            Mark(skip);
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, arity);
            owner.Operand(LabelTag, entry);
            owner.EmitMappingEnd(empty, invalid, map ? null : location);

            return true;
        }
    }
}
