using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Restrict early projection to a tuple we just constructed. Moving
        // the read from the element callback into its environment is only
        // safe if it cannot fail, even for an empty generator.
        internal static (FunctionDefinition Parent, FunctionDefinition Helper, BeamSourceLocation Location)?
            ExtractGuardedProjectionLoop(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared
            )
        {
            if (!compiler.SsaTypeInferenceEnabled || compiler.ModuleOptimizationDisabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var constructed }, var step, _]
                    } sequence
                } clause]
                || (constructed is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : constructed)
                    is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                || UnusedValue(step) is not Expr.Binary
                {
                    Operator: ErlangOperators.OrElse, Right: Expr.ListComprehension
                    {
                        Items: [Expr.Call
                        {
                            DynamicRemote: false, Arguments: [
                        Expr.Tuple { Items: [Expr.Variable captured, Expr.Variable current] },
                        Expr.Tuple
                            {
                                Items: [Expr.Literal marker, Expr.Call { DynamicRemote: false, Arguments: [] } get,
                            Expr.RecordAccess { Value: Expr.Variable source } field]
                            }]
                        } effect],
                        Qualifiers: [ComprehensionQualifier.Generator
                        {
                            Strict: false, Pattern: Erlang.Pattern.Variable item,
                            Source: Expr.Call { DynamicRemote: false, Arguments: [] } read
                        } generator]
                    } scan
                } conditional
                || source.Name != state.Name || field.Index < 1 || field.Index >= tuple.Items.Count
                || field.Name != tag.Name || field.Arity != tuple.Items.Count || current.Name != item.Name
                || !DistinctBindings(item, state, new Erlang.Pattern.Variable(captured.Name))
                || get.Function is not (AutoImportNames.Self or AutoImportNames.Node) || !compiler.ResolvesErlangBif(get)
                || LocalFunctionEntries.Walk(sequence).Count(node => node is Expr.Fun or Expr.ListComprehension
                    or Expr.MapComprehension or Expr.BinaryComprehension) != 1)
                return null;

            string name = MappingName(function.Name, function.Arity);
            const int arity = 3;
            if (compiler.IsDeclaredNative((name, arity)) || !declared.Add((name, arity)))
                return null;

            int line = generator.GeneratorLine != 0 ? generator.GeneratorLine : scan.PreprocessorLine != 0
                ? scan.PreprocessorLine : scan.Source?.Line ?? location.Line;
            var at = new BeamSourceLocation(generator.GeneratorFile ?? scan.PreprocessorFile ?? location.File, line);
            var send = effect with
            {
                Arguments = [effect.Arguments[0], new Expr.Tuple([marker, get, source])]
            };
            var helper = BuildRecursiveMapping(
                name,
                item,
                send,
                [state, new Erlang.Pattern.Variable(captured.Name)],
                discardResult: true
            )
                with
            { RecursiveGenerator = scan };
            var call = new Expr.Call(null, name, [read, field, captured]) { SourceLine = line, PreprocessorFile = at.File };
            var branch = conditional with { Right = call };
            var steps = sequence.Items.ToArray();
            steps[^2] = step is Expr.Match assign ? assign with { Value = branch } : branch;
            var parent = function with { Clauses = [clause with { Body = sequence with { Items = steps } }] };

            return (parent, helper, at);
        }

        private static Expr UnusedValue(Expr step) =>
            step is Expr.Match { Pattern: var target, Value: var value } && IsEffectWildcard(target) ? value : step;

        private bool TryEmitGuardedProjectionLoop(FunctionDefinition function)
        {
            if (function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator { Strict: false }] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable saved, Erlang.Pattern.Variable key], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Call
                            {
                                Arguments: [Expr.Tuple { Items: [Expr.Variable group, Expr.Variable value] },
                                Expr.Tuple { Items: [Expr.Literal marker, Expr.Call make, Expr.Variable selected] }]
                            } send,
                            Expr.Call { Module: null, DynamicRemote: false } next]
                        }
                },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }, _, _], Body: Expr.Literal { Value: Nil } },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, _, _], Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module,
                        Function: AutoImportNames.Error, Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } }, Expr.Variable failed]
                        }]
                    }
                }]
                || !DistinctBindings(
                    row,
                    rest,
                    saved,
                    key
                ) || row.Name != value.Name || selected.Name != saved.Name
                || group.Name != key.Name || !IsImmediateBif(make) || !TryResolveOrdinaryCallTarget(send, out _)
                || next.Function != function.Name || !MatchesVariables(
                    next.Arguments,
                    rest,
                    saved,
                    key
                ) || bad.Name != failed.Name
                || !entries.TryGetValue((function.Name, 3), out int entry))
                return false;

            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(3, 3, 3 + 4);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitNullaryValue(make, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 2), (XRegisterTag, 0));
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(marker.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            EmitBranchCall(send, location);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 3, 3);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ComprehensionErrorReasons.BadGenerator);

            return true;
        }

        private bool TryEmitGuardedMemberConstruction(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !owner.CoreMapCallsEnabled || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable module, Erlang.Pattern.Variable options] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable option, Value: Expr.Call
                                {
                                    DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get, IsCoreMapDefault: true,
                                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable config, var initial]
                                }
                            },
                        Expr.Binary
                            {
                                Operator: ErlangOperators.OrElse, Left: Expr.Variable first,
                                Right: Expr.Match { Pattern: Erlang.Pattern.Literal required, Value: Expr.Call { Arguments: [var parameter] } before } check
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var constructed },
                        var step, Expr.Tuple { Items: [Expr.Literal ok, Expr.Variable saved] }]
                        }
                    }]
                || (constructed is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : constructed)
                    is not Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag }, Expr.Variable a, Expr.Variable b, Expr.Variable c,
                        Expr.Call get, Expr.Call start, Expr.Call build, ..]
                    } product
                || !DistinctBindings(
                    name,
                    module,
                    options,
                    option,
                    state
                ) || options.Name != config.Name || option.Name != first.Name
                || !TryFoldSourceConstant(initial, out var fallback) || !TryFoldSourceConstant(parameter, out var argument)
                || !TryResolveOrdinaryCallTarget(before, out _) || name.Name != a.Name || module.Name != b.Name || options.Name != c.Name
                || ReadFixedApply(get) is not { Module: Expr.Variable m, Function: Expr.Literal { Value: Atom method }, Arguments.Count: 0 }
                || ReadFixedApply(start) is not { Module: Expr.Variable n, Function: Expr.Literal { Value: Atom create } } make
                || ReadFixedApply(build) is not { Module: Expr.Variable p, Function: Expr.Literal { Value: Atom finish } } last
                || m.Name != module.Name || n.Name != module.Name || p.Name != module.Name || !MatchesVariables(make.Arguments, name, options)
                || !MatchesVariables(last.Arguments, options) || saved.Name != state.Name
                || UnusedValue(step) is not Expr.Binary
                {
                    Operator: ErlangOperators.OrElse, Left: Expr.Variable second, Right: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [Expr.Call { Arguments: [] } source, Expr.RecordAccess
                        {
                            Value: Expr.Variable prior
                        } read, Expr.Variable captured]
                    } collect
                }
                || option.Name != second.Name || prior.Name != state.Name || read.Name != tag.Name || read.Arity != product.Items.Count
                || read.Index != 4 || captured.Name != name.Name || !HasOrdinaryClosedTryTarget(collect)
                || localFunctions[(collect.Function, 3)].RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator] }
                || !TryResolveOrdinaryCallTarget(source, out _) && !(source.Function == AutoImportNames.Nodes && owner.ResolvesErlangBif(source)))
                return false;

            var defaults = new List<Term>();
            foreach (var part in product.Items.Skip(7))
            {
                if (!TryFoldSourceConstant(part, out var value))
                    return false;

                defaults.Add(value);
            }

            int missing = Label();
            int decision = Label();
            int initialize = Label();
            int proceed = Label();
            int done = Label();
            int badArg = Label();
            int badMap = Label();
            int badMatch = Label();
            EmitTupleArityGuard(0, 3, failure);
            owner.EmitTuplePart(0, 2, 1);
            EmitMapTypeTest(1, badMap);
            EmitFrameAllocation(2, 6);
            EmitFrameInitialization(0, 4);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                missing,
                (key, XRegisterTag, 0)
            );
            SaveOutgoingX(0, 3);
            owner.Op(Jump, LabelTag, decision);
            Mark(missing);
            owner.EmitConstant(fallback, 3, YRegisterTag);
            Mark(decision);
            owner.Op(SelectValue, YRegisterTag, 3);
            owner.EmitMembershipSelectTable(badArg, [(Term.A(ErlangBooleanAtoms.False), initialize), (Term.A(ErlangBooleanAtoms.True), proceed)]);
            Mark(initialize);
            owner.EmitConstant(argument, 0);
            EmitBranchCall(before, location);
            owner.Op(ExactEqualTest, LabelTag, badMatch);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(required.Value);
            Mark(proceed);
            EmitStackProjection(5, 1, 2);
            owner.EmitConstant(method, 1);
            ReloadOutgoingY(2, 0);
            var at = EmitPreparedApply(
                get,
                0,
                null,
                location
            );
            EmitStackProjection(5, 0, 5);
            ReloadOutgoingY(5, 2);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(4, 1);
            owner.EmitConstant(create, 3);
            owner.MoveToX0(XRegisterTag, 2);
            ReloadOutgoingY(2, 2);
            at = EmitPreparedApply(
                start,
                2,
                null,
                at
            );
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(4, 1);
            owner.EmitConstant(finish, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(2, 1);
            at = EmitPreparedApply(
                build,
                1,
                null,
                at
            );
            EmitOwnedRecordHeap(product.Items.Count + 1, 1);
            owner.EmitTupleHeader(YRegisterTag, product.Items.Count, 4);
            owner.LiteralOperand(tag);
            foreach (int slot in new[] { 5, 2, 4, 1, 0 })
                owner.Operand(YRegisterTag, slot);

            owner.Operand(XRegisterTag, 0);
            foreach (var term in defaults)
                owner.LiteralOperand(term);

            owner.Op(ExactNotEqualTest, LabelTag, done);
            owner.Operand(YRegisterTag, 3);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            ClearDetailSlots(0, 2, 3);
            if (source.Function == AutoImportNames.Nodes && owner.ResolvesErlangBif(source))
                Call(ErlangModuleNames.Module, source.Function, 0);
            else
                at = EmitBranchCall(source, at);

            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(5, 2);
            ClearDetailSlots(1, 5);
            EmitBranchCall(collect, at);
            Mark(done);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(ok.Value);
            owner.Operand(YRegisterTag, 4);
            owner.EmitFrameReturn(6);
            Mark(badArg);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ErlangErrorReasons.BadArgument)), (YRegisterTag, 3));
            owner.EmitLine(CallLocation(before, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 6);
            Mark(badMap);
            EmitIndexedBadMap(1, null, default);
            EmitBinaryDetailBadMatch(badMatch, check, before);

            return true;
        }
    }
}
