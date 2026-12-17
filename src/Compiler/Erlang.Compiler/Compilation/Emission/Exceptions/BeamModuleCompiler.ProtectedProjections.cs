using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // v3_core fuses a comprehension with ++ when the right operand is
    // already bound. The new letrec belongs inside the protected expression,
    // including evaluation of the generator source and construction of rows.
    private readonly HashSet<(string Name, int Arity)> protectedAppendMappers = [];

    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractProtectedAppend(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || function.IsInlineFailure
            || IsDeclaredNative((function.Name, function.Arity))
            || function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable parameter], Body: Expr.Sequence body } parent]
            || body.Items is not [Expr.Match { Pattern: Pattern.Variable binder, Value: Expr.Fun { SelfName: null } callback } binding,
                Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call }, Expr.Call finish]
            || !DistinctBindings(parameter, binder, result)
            || callback.Clauses is not [
            {
                Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable accumulator],
                Body: Expr.Try { After: null, Clauses.Count: 0, Body: Expr.Sequence sequence } region
            } clause]
            || sequence.Items is not [Expr.Match
            {
                Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable rows] },
                Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] }
            } read,
                Expr.Binary
            {
                Operator: ErlangOperators.Append, Right: Expr.Variable tail,
                Left: Expr.ListComprehension
                {
                    Items: [var mapped], Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, GeneratorLine: > 0, Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable key, Pattern.Literal] } item,
                        Source: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable supplied] } source
                    } generator]
                } query
            }]
            || !DistinctBindings(
                input,
                accumulator,
                rows,
                key
            ) || rows.Name == parameter.Name
            || argument.Name != input.Name || supplied.Name != rows.Name || tail.Name != accumulator.Name
            || ReadProjectedAppendRow(mapped, key.Name) is null
            || LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
                .Count(e => e is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension) != 2
            || ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [parameter.Name] = Nil.Value }).Count != 0)
        {
            return null;
        }

        string name = MappingName(
            function.Name,
            function.Arity,
            0,
            0
        );
        if (declared.Contains((name, 2)))
        {
            return null;
        }

        var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
        var helper = BuildRecursiveMapping(
            name,
            item,
            mapped,
            [accumulator],
            appendTail: tail
        ) with
        {
            IsRecursiveListMapper = true,
            RecursiveGenerator = query
        };
        var apply = new Expr.Call(null, name, [source, tail]) { SourceLine = at.Line, PreprocessorFile = at.File };
        var rewritten = region with { Body = sequence with { Items = [read, apply] } };
        var lifted = callback with { CoreOrdinal = 1, Clauses = [clause with { Body = rewritten }] };
        var updated = body with { Items = [binding with { Value = lifted }, body.Items[1], finish] };
        declared.Add((name, 2));
        protectedAppendMappers.Add((name, 2));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(name, 2), (AnonymousClosureName(function, 1), null)]);
        hasMixedRecursiveDefinitions = true;

        return (function with { Clauses = [parent with { Body = updated }] }, [(helper, at)]);
    }

    private static (Atom Tag, Expr.Call Convert, Term Option)? ReadProjectedAppendRow(Expr mapped, string key)
    {
        if (!TryReadProjectedRecordFields(
            mapped,
            out var tag,
            out var first,
            out var second
        )
            || first is not Expr.Variable value || value.Name != key
            || second is not Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable input, Expr.Literal option] } call || input.Name != key)
        {
            return null;
        }

        return (tag, call, option.Value);
    }

    private static bool TryReadProjectedRecordFields(
        Expr mapped,
        out Atom tag,
        out Expr first,
        out Expr second
    )
    {
        if (mapped is Expr.RecordConstruction { Wildcard: null, Definition.Fields: [var a, var b], Fields: [var left, var right] } record
            && a.Name == left.Name && b.Name == right.Name)
        {
            tag = Term.A(record.Definition.Name);
            first = left.Value;
            second = right.Value;
        }
        else if (mapped is Expr.Tuple { Items: [Expr.Literal { Value: Atom literal }, var x, var y] })
        {
            tag = literal;
            first = x;
            second = y;
        }
        else
        {
            tag = null!;
            first = second = null!;

            return false;
        }

        return true;
    }

    // A try-of comprehension belongs to the success continuation, outside
    // the catch. Extract only closed, non-strict generators over the result.
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractProtectedProjection(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (ExtractProtectedAppend(function, location, declared) is { } append)
        {
            return append;
        }

        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
            || function.Clauses is not [
            {
                Body: Expr.Try
                {
                    After: null,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Variable result], Body: Expr.ListComprehension
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable key, Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] }] } mapped],
                            Qualifiers: [ComprehensionQualifier.Generator
                            {
                                Strict: false, Pattern: Pattern.Tuple { Items: [Pattern.Variable field, AliasPattern alias] } pair,
                                Source: Expr.Variable input, GeneratorLine: > 0
                            } generator]
                        } query
                    } branch]
                } expression
            } row]
            || result.Name != input.Name || !DistinctBindings(result) || row.Patterns.Any(p => p is not Pattern.Variable)
            || row.Patterns.OfType<Pattern.Variable>().Any(v => v.Name == result.Name)
            || !DistinctBindings(field) || field.Name != key.Name
            || LocalFunctionEntries.ClauseExpressions(function.Clauses).SelectMany(LocalFunctionEntries.Walk)
                .Count(e => e is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension) != 1)
            return null;

        Pattern.Variable? bound;
        Pattern? shape;
        if (alias.Right is Pattern.Variable right)
        {
            bound = right;
            shape = alias.Left;
        }
        else
        {
            bound = alias.Left as Pattern.Variable;
            shape = alias.Right;
        }

        if (bound is null || !DistinctBindings(bound, field) || bound.Name != argument.Name
            || shape is not Pattern.List { Items: [var head], Tail: Pattern.Variable tail }
            || head is not Pattern.Variable { Name: VariableScopeNames.Wildcard } || tail.Name != VariableScopeNames.Wildcard)
            return null;

        string name = MappingName(
            function.Name,
            function.Arity,
            0,
            0
        );
        if (declared.Contains((name, 1)))
            return null;

        var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
        var helper = BuildRecursiveMapping(
            name,
            pair,
            mapped,
            []
        ) with
        {
            IsRecursiveListMapper = true,
            HasProperListResult = true,
            RecursiveGenerator = query
        };
        var apply = new Expr.Call(null, name, [input]) { SourceLine = at.Line, PreprocessorFile = at.File };
        var parent = function with
        {
            Clauses = [row with { Body = expression with { Clauses = [branch with { Body = apply }] } }]
        };
        declared.Add((name, 1));
        recursiveDefinitionOrder.Add((function.Name, function.Arity), [(name, 1)]);

        return (parent, [(helper, at)]);
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAppendOwner(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable parameter],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable binder,
                            Value: Expr.Fun { Clauses: [{ Body: Expr.Try { Body: Expr.Sequence { Items: [_, Expr.Call apply] } } }] } callback
                        },
                    Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call fold }, Expr.Call finish]
                    }
                }]
                || !owner.protectedAppendMappers.Contains((apply.Function, apply.Arguments.Count))
                || !MatchesVariables(finish.Arguments, result) || !TryResolveOrdinaryCallTarget(fold, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || fold.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int input = -1;
            int closure = -1;
            var constants = new List<(int Destination, Term Value)>();
            for (int index = 0; index < fold.Arguments.Count; index++)
            {
                var argument = fold.Arguments[index];
                if (argument is Expr.Variable variable && variable.Name == parameter.Name && input == -1)
                {
                    input = index;
                }
                else if (argument is Expr.Variable reference && reference.Name == binder.Name && closure == -1)
                {
                    closure = index;
                }
                else if (TryFoldSourceConstant(argument, out var value))
                {
                    constants.Add((index, value));
                }
                else
                {
                    return false;
                }
            }

            if (input < 0 || closure < 0)
            {
                return false;
            }

            int destination = closure == 0 ? 1 : closure;
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(0, 1, 1);
            EmitStackBoundClosure(callback, new Dictionary<string, int>(StringComparer.Ordinal), destination);
            var moves = new List<(int Destination, int Source)>();
            if (input != 0)
            {
                moves.Add((input, 0));
            }
            if (destination != closure)
            {
                moves.Add((closure, destination));
            }

            owner.EmitArgumentMoves(moves, []);
            owner.EmitIndependentCallMoves(constants);
            var at = EmitBranchCall(fold, location);
            EmitBranchTail(finish, 0, at);

            return true;
        }

        private bool TryEmitProtectedAppend(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable argument, Pattern.Variable accumulator],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable rows] },
                                Value: Expr.Call read
                            } match,
                        Expr.Call { Module: null, Arguments: [Expr.Call source, Expr.Variable supplied] } apply]
                        },
                        Catches: [{ Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, var reason, var trace] }], Body: Expr.Variable previous }]
                    }
                }]
                || !owner.protectedAppendMappers.Contains((apply.Function, 2)) || !entries.TryGetValue((apply.Function, 2), out int entry)
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(trace)
                || !MatchesVariables(read.Arguments, argument) || !MatchesVariables(source.Arguments, rows)
                || previous.Name != accumulator.Name || supplied.Name != accumulator.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(source, out _))
            {
                return false;
            }

            int handler = Label();
            int badMatch = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(read, location);
            owner.EmitRecordTest(
                badMatch,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchCall(source, at);
            ReloadOutgoingY(0, 1);
            owner.EmitFieldCall(2, entry);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);
            EmitColumnMatchFailure(
                badMatch,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitAppendMapper(FunctionDefinition function)
        {
            if (!owner.protectedAppendMappers.Contains((function.Name, function.Arity))
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || function.RecursiveGenerator is not Expr.ListComprehension
                {
                    Items: [var mapped],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Pattern: Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Variable key, Pattern.Literal test]
                        }
                    }]
                }
                || ReadProjectedAppendRow(mapped, key.Name) is not { } row
                || !TryResolveOrdinaryCallTarget(row.Convert, out _))
            {
                return false;
            }

            int skip = Label();
            int end = Label();
            int invalid = Label();
            EmitProjectList(
                0,
                2,
                0,
                end
            );
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                2,
                tag,
                3
            );
            owner.EmitTuplePart(2, 2, 3);
            EmitColumnComparison(3, test.Value, skip);

            // Only accepted rows need a frame. The cursor and append tail
            // die at the recursive call. Retain the two fields across it.
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(
                2,
                1,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.EmitConstant(row.Option, 1);
            ReloadOutgoingY(0, 0);
            var conversion = EmitBranchCall(row.Convert, location);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            if (conversion != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitFieldCall(2, entry);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(row.Tag);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(2);

            Mark(skip);
            EmitTailLocal(entry, 2, null);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ErlangErrorReasons.BadGenerator);

            return true;
        }

        private bool TryEmitProtectedRecordFold(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple pattern, Pattern.Variable accumulator],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Pattern.Variable converted, Value: Expr.Call { Arguments: [Expr.Variable input, var option] } convert },
                        Expr.List { Items: [var mapped], Tail: Expr.Variable rest }]
                        },
                        Catches: [{ Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, var reason, var trace] }], Body: Expr.Variable previous }]
                    }
                }, ..]
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(trace)
                || previous.Name != accumulator.Name || rest.Name != accumulator.Name
                || !TryResolveOrdinaryCallTarget(convert, out _) || !TryFoldSourceConstant(option, out var mode)
                || pattern.Items is not [_, Pattern.Variable field, ..] || !DistinctBindings(field, accumulator, converted)
                || input.Name != field.Name || !TryReadProjectedRecordFields(
                    mapped,
                    out var tag,
                    out var first,
                    out var second
                )
                || first is not Expr.Variable key || second is not Expr.Variable value
                || key.Name != field.Name || value.Name != converted.Name)
            {
                return false;
            }

            Action? fallback = null;
            int rejected = 0;
            if (function.Clauses.Count == 1 && pattern.Items is [Pattern.Variable ignored, _]
                && (IsWildcard(ignored) || DistinctBindings(
                    ignored,
                    field,
                    accumulator,
                    converted
                )))
            {
                EmitTupleArityGuard(0, 2, failure);
            }
            else if (function.Clauses.Count == 2
                && pattern.Items is [Pattern.Literal { Value: Atom expected }, _, Pattern.Literal test]
                && ReadConditionalProjection(function.Clauses[1]) is { } branch)
            {
                rejected = Label();
                fallback = branch;
                owner.EmitRecordTest(
                    rejected,
                    XRegisterTag,
                    0,
                    expected,
                    3
                );
                owner.EmitTuplePart(0, 2, 2);
                EmitColumnComparison(2, test.Value, rejected);
            }
            else
            {
                return false;
            }

            int handler = Label();
            owner.EmitTuplePart(0, 1, 0);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(mode, 1);
            EmitBranchCall(convert, location);

            // Both constructors are total. The protected region ends at
            // the last operation which can transfer control to the handler.
            owner.Op(TryEnd, YRegisterTag, 2);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                1,
                0
            );
            owner.EmitFrameReturn(3);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(3);
            if (fallback is not null)
            {
                Mark(rejected);
                fallback();
            }

            return true;
        }

        private Action? ReadConditionalProjection(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable item, Pattern.Variable accumulator],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var left, var right] } predicate,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Call
                                {
                                    Module: ErlangModuleNames.Module, Function: AutoImportNames.Apply, DynamicRemote: false,
                                    Arguments: [Expr.Literal { Value: Atom module }, Expr.Literal { Value: Atom target }, Expr.List arguments]
                                } apply
                            },
                            { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal }]
                        },
                    Expr.Variable result]
                    }
                }
                || !DistinctBindings(item, accumulator) || result.Name != accumulator.Name
                || !TryResolveOrdinaryCallTarget(predicate, out _) || !TryFoldSourceConstant(left, out var a)
                || !TryFoldSourceConstant(right, out var b) || module.Name == ErlangModuleNames.Module)
            {
                return null;
            }

            var args = arguments.Items.ToList();
            var tail = arguments.Tail;
            while (tail is Expr.List rest)
            {
                args.AddRange(rest.Items);
                tail = rest.Tail;
            }

            if (tail is not null || args is not [var metadata, var level, var message,
                Expr.List
                {
                    Tail: null, Items: [Expr.Call
                    {
                        Function: AutoImportNames.Element, DynamicRemote: false,
                        Arguments: [Expr.Literal { Value: Integer }, Expr.Variable tuple]
                    } project]
                }]
                || tuple.Name != item.Name || !owner.ResolvesErlangBif(project)
                || !TryFoldSourceConstant(metadata, out var context) || !TryFoldSourceConstant(level, out var priority)
                || !TryFoldSourceConstant(message, out var format))
            {
                return null;
            }

            return () =>
            {
                int accepted = Label();
                int done = Label();
                int invalid = Label();
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
                owner.EmitConstant(b, 1);
                owner.EmitConstant(a, 0);
                var at = EmitBranchCall(predicate, location);
                owner.EmitAtomSelection(
                    0,
                    invalid,
                    ErlangBooleanAtoms.False,
                    done,
                    ErlangBooleanAtoms.True,
                    accepted
                );
                Mark(accepted);
                EmitStackElement(
                    project,
                    YRegisterTag,
                    0,
                    0,
                    at
                );
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(Nil.Value);
                owner.Operand(XRegisterTag, 3);
                owner.EmitConstant(priority, 1);
                owner.EmitConstant(format, 2);
                owner.EmitSlotKills([0]);
                owner.EmitConstant(context, 0);
                owner.EmitCallLine(apply, CallLocation(project, at));
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(module.Name, target.Name, 4));
                Mark(done);
                ReloadOutgoingY(1, 0);
                owner.EmitFrameReturn(2);
                EmitBooleanCaseFailure(invalid, null);
            };
        }

        private bool TryEmitProtectedProjections(FunctionDefinition function, int failure)
        {
            if (function.Arity == 2 && !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && !owner.IsDeclaredNative((function.Name, function.Arity))
                && recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && TryEmitProtectedRecordFold(function, failure))
            {
                return true;
            }

            if (owner.protectedAppendMappers.Count != 0 && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && !owner.IsDeclaredNative((function.Name, function.Arity))
                && (function.Arity == 1 && TryEmitAppendOwner(function)
                    || function.Arity == 2 && (TryEmitAppendMapper(function) || TryEmitProtectedAppend(function))))
            {
                return true;
            }

            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity < 1 || function.Arity >= FirstReservedXRegister)
                return false;

            if (function.IsRecursiveListMapper && function.Arity == 1 && !function.IsStrictRecursiveListMapper)
                return TryEmitProtectedGenerator(function);

            return TryEmitTupleInTry(function, failure) || TryEmitProtectedReconstruction(function, failure);
        }

        private bool TryEmitTupleInTry(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Tuple tuple] } call,
                        After: null,
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var reason, var trace] }],
                            Body: var fallback
                        }]
                    } protect
                } row
                ]
                || !IsWildcard(reason) || !IsWildcard(trace) || !TryResolveOrdinaryCallTarget(call, out _)
                || !TryFoldSourceConstant(fallback, out var value) || tuple.Items.Count < 2
                || !IndependentVariables(row.Patterns))
                return false;

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(inputs))
                return false;

            byte? check = null;
            if (row.Guard is not null)
            {
                if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, inputs[0]))
                    check = IsList;
                else if (IsUnaryEntryTest(row.Guard, AutoImportNames.IsPid, inputs[0]))
                    check = IsPid;
                else
                    return false;
            }

            Expr.Call? success = null;
            if (protect.Clauses.Count != 0)
            {
                if (protect.Clauses is not
                    [{ Guard: null, Patterns: [Erlang.Pattern.Variable output], Body: Expr.Call finish }]
                    || IsWildcard(output) || inputs.Any(v => v.Name == output.Name)
                    || !MatchesVariables(finish.Arguments, output) || !TryResolveOrdinaryCallTarget(finish, out _))
                    return false;

                success = finish;
            }

            var terms = new List<Action>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable v)
                {
                    int index = Array.FindIndex(inputs, input => input.Name == v.Name);
                    if (index < 0)
                        return false;

                    terms.Add(() => owner.Operand(XRegisterTag, index));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                    terms.Add(() => owner.LiteralOperand(constant));
                else
                    return false;
            }

            if (check.HasValue)
                EmitProjectionTest(check.Value, 0, failure);

            // All tuple fields are already bound or literals. Nothing that
            // can raise an Erlang exception has crossed the try boundary.
            int handler = Label();
            int propagate = Label();
            EmitFrameAllocation(inputs.Length, 1, terms.Count + 1);
            owner.EmitTupleHeader(XRegisterTag, terms.Count);
            foreach (var term in terms)
                term();

            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(call, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            if (success is null)
                owner.EmitFrameReturn(1);
            else
                EmitProtectedProjectionTail(success, 1, at);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(1);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private void EmitProtectedProjectionTail(Expr.Call target, int slots, BeamSourceLocation previous)
        {
            if (target.Module is null && entries.TryGetValue((target.Function, target.Arguments.Count), out int entry))
                EmitTailLocal(owner.LocalCallTarget(target.Function, target.Arguments.Count, entry), target.Arguments.Count, slots);
            else
                EmitBranchTail(target, slots, previous);
        }

        private bool TryEmitProtectedGenerator(FunctionDefinition function)
        {
            if (!function.HasNilTerminatedMapperResult || !entries.TryGetValue((function.Name, 1), out int entry)
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var element], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.List { Items: [Expr.Tuple mapped], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest))
                return false;

            if (element is Erlang.Pattern.Variable input && DistinctBindings(input, rest)
                && function.Clauses.Count == 3 && function.Clauses[^1].Body is Expr.Call)
            {
                // No effect or partial operation may cross the recursive call.
                var chain = new List<Expr.Tuple>();
                Expr cursor = mapped;
                int words = 2;
                while (cursor is Expr.Tuple tuple && tuple.Items.Count >= 2 && tuple.Items.SkipLast(1).All(v => v is Expr.Literal))
                {
                    words += tuple.Items.Count + 1;
                    chain.Add(tuple);
                    cursor = tuple.Items[^1];
                }

                if (chain.Count < 2 || cursor is not Expr.Variable held || held.Name != input.Name)
                    return false;

                int end = Label();
                EmitProjectionTest(IsNonemptyList, 0, end);
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(words, 1);
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    var layer = chain[i];
                    owner.EmitTupleHeader(XRegisterTag, layer.Items.Count, 1);
                    foreach (var prefix in layer.Items.SkipLast(1).Cast<Expr.Literal>())
                        owner.LiteralOperand(prefix.Value);

                    if (i == chain.Count - 1)
                        owner.Operand(YRegisterTag, 0);
                    else
                        owner.Operand(XRegisterTag, 1);
                }

                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
                EmitRecursiveListMappingEnd(function, end);

                return true;
            }

            if (function.Clauses.Count != 4 || function.Clauses[^1].Body is not Expr.Call
                || function.Clauses[1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable suffix }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                }
                || !IsWildcard(ignored) || skip.Function != function.Name || !MatchesVariables(skip.Arguments, suffix)
                || element is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, AliasPattern alias] }
                || !TryReadPatternAlias(alias, out var bound, out var shape) || !DistinctBindings(key, bound, rest)
                || shape is not Erlang.Pattern.List { Items: [var h], Tail: Erlang.Pattern.Variable t } || !IsWildcard(h) || !IsWildcard(t)
                || mapped.Items is not [Expr.Variable first, Expr.Call call] || first.Name != key.Name
                || !TryResolveOrdinaryCallTarget(call, out _) || !MatchesVariables(call.Arguments, bound))
                return false;

            int rejected = Label();
            int empty = Label();
            EmitProjectList(
                0,
                1,
                0,
                empty
            );
            EmitTupleArityGuard(1, 2, rejected);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitProjectionTest(IsNonemptyList, 1, rejected);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitBranchCall(call, location);
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(2);
            Mark(rejected);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitProtectedReconstruction(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Body: Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Literal table, Expr.Variable first, Expr.Variable second] } request,
                        Clauses: [], After: null,
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal reason, var trace] }],
                            Body: var recovery
                        }]
                    }
                } row
                ]
                || !IsWildcard(trace) || !TryResolveOrdinaryCallTarget(request, out _))
                return false;

            if (row.Patterns is [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                && DistinctBindings(a, b) && first.Name == a.Name && second.Name == b.Name
                && recovery is Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple pair] }] } retry
                && MatchesVariables(pair.Items, a, b) && TryResolveOrdinaryCallTarget(retry, out _))
            {
                int handler = Label();
                int propagate = Label();
                EmitFrameAllocation(2, 3);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                Enter(2, handler);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ProtectedCall(2, handler, propagate);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                EmitProtectedProjectionTail(retry, 3, location);
                Propagate(propagate);

                return true;
            }

            if (row.Patterns is not [AliasPattern outer] || !TryReadPatternAlias(outer, out var all, out var input)
                || input is not Erlang.Pattern.Tuple { Items: [AliasPattern inner, Erlang.Pattern.Variable n] }
                || !TryReadPatternAlias(inner, out var key, out var tuple)
                || tuple is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable id] }
                || !DistinctBindings(
                    all,
                    n,
                    key,
                    id
                ) || !IndependentVariables(
                    [ignored],
                    all,
                    n,
                    key,
                    id
                )
                || first.Name != key.Name || second.Name != n.Name
                || recovery is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.OrElse,
                        Left: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call test },
                        Right: Expr.Call { Arguments: [Expr.Literal options, Expr.Variable checkedValue] } condition
                    },
                    Right: var continuation
                } gate
                || !IsUnaryEntryTest(test, AutoImportNames.IsPid, id) || checkedValue.Name != id.Name
                || !TryResolveOrdinaryCallTarget(condition, out _))
                return false;

            if (continuation is Expr.Block block)
                continuation = block.Body;

            if (continuation is not Expr.Sequence { Items: [Expr.Call effect, Expr.Variable result] }
                || result.Name != n.Name || !TryResolveOrdinaryCallTarget(effect, out _) || !MatchesVariables(effect.Arguments, all))
                return false;

            int caught = Label();
            int no = Label();
            int invalid = Label();
            int yes = Label();
            int raise = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitTupleArityGuard(1, 2, failure);
            EmitFrameAllocation(2, 4);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            SaveRequestField(0, 1, 0);
            Enter(3, caught);
            ReloadOutgoingY(0, 2);
            ProtectedCall(3, caught, raise);
            owner.EmitTuplePart(
                1,
                1,
                0,
                YRegisterTag
            );
            EmitProjectionTest(IsPid, 0, yes);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(1, 2);
            owner.EmitConstant(options.Value, 0);
            var at = EmitBranchCall(condition, location);
            owner.EmitAtomSelection(
                0,
                invalid,
                ErlangBooleanAtoms.False,
                no,
                ErlangBooleanAtoms.True,
                yes
            );
            Mark(no);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(Term.A(ErlangErrorReasons.BadArgument), 0);
            owner.EmitArithmeticLine(gate.SourceLine, ref at);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 4);
            Mark(yes);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Propagate(raise);

            return true;

            void Enter(int token, int handler)
            {
                owner.Op(TryEnter, YRegisterTag, token);
                owner.Operand(LabelTag, handler);
            }

            void ProtectedCall(int token, int handler, int propagate)
            {
                owner.EmitConstant(table.Value, 0);
                EmitBranchCall(request, location);
                owner.Op(TryEnd, YRegisterTag, token);
                owner.EmitFrameReturn(token + 1);
                Mark(handler);
                owner.Op(TryCase, YRegisterTag, token);
                owner.EmitAtomTest(
                    0,
                    kind.Name,
                    propagate,
                    AtomTypeBits
                );
                owner.Op(ExactEqualTest, LabelTag, propagate);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(reason.Value);
            }

            void Propagate(int label)
            {
                Mark(label);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
