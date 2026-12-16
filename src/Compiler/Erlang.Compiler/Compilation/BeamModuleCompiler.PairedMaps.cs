using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record PairLoop(
        string Name,
        int Arity,
        Expr.Call? Transform,
        bool Iterator = false,
        int KeyWidth = 0,
        int KeyField = 0,
        int ValueWidth = 0,
        int ValueField = 0
    );

    private readonly Dictionary<(string Name, int Arity), (PairLoop[] Loops, int Index)> pairLoops = [];

    private sealed partial class GeneralEmitter
    {
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractPairedMaps(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
            )
        {
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not
                [{ Guard: null, Body: Expr.Sequence sequence } clause]
                || !HasUnconditionalParameters(clause) || clause.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable)
                || sequence.Items.Count < 2)
            {
                return null;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, parameters))
            {
                return null;
            }

            var expressions = LocalFunctionEntries.Walk(clause.Body).ToArray();
            if (expressions.Any(node => node is Expr.Fun or Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                or Expr.BinaryComprehension))
            {
                return null;
            }

            var maps = expressions.OfType<Expr.MapComprehension>().ToArray();
            if (maps.Length == 0 || expressions.Any(node => node is Expr.ListComprehension))
            {
                return null;
            }

            var steps = sequence.Items.ToArray();
            var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
            var loops = new List<PairLoop>();
            for (int i = 0; i < steps.Length - 1; i++)
            {
                if (steps[i] is not Expr.Match { Pattern: Pattern.Variable binding } step || !BindOnce(names, binding))
                {
                    return null;
                }

                if (step.Value is not Expr.MapComprehension map)
                {
                    continue;
                }

                if (map is not
                    {
                        Fields: [
                        {
                            Exact: false, Key: Expr.Variable key,
                            Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable head, Expr.Variable capture] } apply
                        }],
                        Qualifiers: [ComprehensionQualifier.Generator
                        {
                            Strict: false, Pattern: Erlang.Pattern.Variable item, Source: Expr.Variable source
                        } generator]
                    }
                    || map.SourceLine <= 0 || generator.GeneratorLine <= 0
                    || item.Name != key.Name || item.Name != head.Name || item.Name == VariableScopeNames.Wildcard
                    || names.Contains(item.Name) || !parameters.Any(parameter => parameter.Name == source.Name)
                    || !parameters.Any(parameter => parameter.Name == capture.Name) || source.Name == capture.Name
                    || apply.Module == ErlangModuleNames.Module || !compiler.CanUseRecursiveListOperand(apply, localFunctions)
                    || apply.Module is null && (!localFunctions.ContainsKey((apply.Function, 2))
                        || compiler.IsDeclaredNative((apply.Function, 2))))
                {
                    return null;
                }

                string name = MappingName(
                    function.Name,
                    function.Arity,
                    loops.Count,
                    loops.Count
                );
                if (declared.Contains((name, 2)))
                {
                    return null;
                }

                var pairs = BuildRecursiveMapping(
                    name,
                    item,
                    new Expr.Tuple([key, apply]),
                    [new Pattern.Variable(capture.Name)]
                );
                var file = generator.GeneratorFile ?? map.PreprocessorFile ?? location.File;
                var collect = new Expr.Call(null, name, [source, capture])
                {
                    SourceLine = generator.GeneratorLine,
                    PreprocessorFile = file
                };
                var build = new Expr.Call(MapModuleNames.Module, MapModuleNames.FromList, [collect])
                {
                    SourceLine = map.SourceLine,
                    PreprocessorFile = file
                };
                steps[i] = step with { Value = build };
                helpers.Add((pairs, new BeamSourceLocation(file, generator.GeneratorLine)));
                loops.Add(new PairLoop(name, pairs.Arity, apply));
            }

            if (loops.Count != maps.Length)
            {
                return null;
            }

            var parent = function with { Clauses = [clause with { Body = sequence with { Items = steps } }] };
            RegisterPairLoops(
                compiler,
                function,
                declared,
                loops.ToArray()
            );

            return (parent, helpers);
        }

        private static void RegisterPairLoops(
            BeamModuleCompiler compiler,
            FunctionDefinition function,
            HashSet<(string Name, int Arity)> declared,
            PairLoop[] loops
        )
        {
            var parent = (function.Name, function.Arity);
            compiler.pairLoops.Add(parent, (loops, -1));
            for (int index = 0; index < loops.Length; index++)
            {
                var loop = loops[index];
                declared.Add((loop.Name, loop.Arity));
                compiler.pairLoops.Add((loop.Name, loop.Arity), (loops, index));
            }

            compiler.recursiveDefinitionOrder.Add(parent,
                loops.Select(loop => (loop.Name, (int?)loop.Arity)).ToArray());
        }

        private bool TryEmitPairedMap(FunctionDefinition function)
        {
            if (!owner.pairLoops.TryGetValue((function.Name, function.Arity), out var plan)
                || plan.Loops[0].Iterator)
            {
                return false;
            }

            if (plan.Index < 0)
            {
                return TryEmitSharedPairInputs(function, plan.Loops);
            }

            var loop = plan.Loops[plan.Index];
            if (loop.Transform is not { } transform || !TryResolveOrdinaryCallTarget(transform, out var module)
                || !entries.TryGetValue((loop.Name, loop.Arity), out int entry))
            {
                return false;
            }

            int done = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(loop.Arity, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(transform with { Module = module }, location);
            // Preserve the key. Replace the last use of the captured variable
            // with the converted value, then retire the cursor's slot.
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitArithmeticLine(location.Line, ref at);
            owner.EmitFieldCall(loop.Arity, entry);
            EmitSavedPairCons();
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ComprehensionErrorReasons.BadGenerator);

            return true;
        }

        private void EmitSavedPairCons()
        {
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitSharedPairInputs(FunctionDefinition function, PairLoop[] loops)
        {
            if (loops.Length != 2 || function.Clauses is not
                [
                {
                    Patterns: [Pattern.Variable selector, Pattern.Variable context, Pattern.Variable list],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable first,
                            Value: Expr.Case { Value: Expr.Variable cond } choice
                        },
                            Expr.Match { Pattern: Pattern.Variable second, Value: var common },
                            Expr.Match { Pattern: Pattern.Variable third, Value: var left },
                            Expr.Match { Pattern: Pattern.Variable fourth, Value: var right },
                            Expr.Call target]
                    }
                }]
                || cond.Name != selector.Name || !ReadBooleanBranches(choice, out var yes, out var no)
                || ReadProjectionChain(yes, context.Name) is not { } enabled
                || !AttributeLiteral.TryNormalizeConstant(no, out var disabled)
                || ReadProjectionChain(common, context.Name) is not { } shared
                || !MatchesVariables(
                    target.Arguments,
                    first,
                    second,
                    third,
                    fourth
                )
                || !TryResolveOrdinaryCallTarget(target, out var module)
                || ReadBuild(left, loops[0]) is not { } buildLeft || ReadBuild(right, loops[1]) is not { } buildRight)
            {
                return false;
            }

            int thenLabel = Label();
            int elseLabel = Label();
            int join = Label();
            int bad = Label();
            EmitGeneralFrame(function.Arity, 2, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            EmitAtomMatrixSelection(
                0,
                bad,
                [(Term.A(ErlangBooleanAtoms.False), elseLabel), (Term.A(ErlangBooleanAtoms.True), thenLabel)]
            );
            Mark(thenLabel);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProjectionChain(enabled);
            SaveOutgoingX(0, 1);
            JumpTo(join);
            Mark(elseLabel);
            owner.EmitConstant(disabled, 1, YRegisterTag);
            Mark(join);
            ReloadOutgoingY(3, 0);
            var at = EmitProjectionChain(shared);
            ReloadOutgoingY(2, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(3, 1);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitProjectionChain(buildLeft, at);
            // Both inputs die on this edge. Move the previous result into the
            // old list slot and retain the first map in the context slot.
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 3);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitProjectionChain(buildRight, at);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                target,
                module,
                [],
                []
            ), at, 3);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;

            EntryCall[]? ReadBuild(Expr source, PairLoop loop)
            {
                if (source is not Expr.Call
                    {
                        Module: MapModuleNames.Module, Function: MapModuleNames.FromList, DynamicRemote: false,
                        Arguments: [Expr.Call { Module: null, DynamicRemote: false } collect]
                    } build
                    || collect.Function != loop.Name || !MatchesVariables(collect.Arguments, list, context)
                    || !entries.ContainsKey((loop.Name, loop.Arity)))
                {
                    return null;
                }

                return [new EntryCall(
                    collect,
                    null,
                    [],
                    []
                ), new EntryCall(
                    build,
                    build.Module,
                    [],
                    []
                )];
            }
        }
    }
}
