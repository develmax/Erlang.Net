using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DirectiveFamily(
            FunctionDefinition Dispatch,
            FunctionDefinition Indefinite,
            FunctionDefinition Stream,
            FunctionDefinition Primitive,
            FunctionDefinition Select,
            FunctionDefinition Header,
            FunctionDefinition Plain,
            Expr.Call StreamInput,
            Expr.Call IndefiniteInput,
            Expr.Call Candidate,
            Atom Missing,
            Atom Scalar,
            Atom Selected,
            HashSet<Term> Inputs,
            bool Open = false
        );

        private FunctionDefinition? DirectiveTarget(Expr.Call call) =>
            HasOrdinaryClosedTryTarget(call) ? localFunctions[(call.Function, call.Arguments.Count)] : null;

        private DirectiveFamily? ReadDirectiveFamily(FunctionDefinition dispatch, bool open = false)
        {
            if (!CanEmitClosedTryTuple(dispatch) || dispatch.Arity != 5
                || dispatch.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Value: Expr.Call { Arguments.Count: 3 } indefinite }, _]
                    }
                }, _,
                {
                    Guard: null, Body: Expr.Tuple
                    {
                        Items: [Expr.Tuple { Items: [_, Expr.Call { Arguments.Count: 2 } stream] }, _]
                    }
                }, _
                ] || DirectiveTarget(indefinite) is not { } loop
                || DirectiveTarget(stream) is not { } constructed
                || constructed.Clauses is not [
                    _, _,
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom scalar }] }, _],
                    Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.Call plain }, _] }
                },
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Value: Expr.Call header },
                                Expr.Case { Value: Expr.Call select } decision
                            ]
                    }
                },
                {
                    Body: Expr.Case
                    {
                        Value: Expr.Call primitive,
                        Clauses: [_, { Patterns: [Erlang.Pattern.Literal { Value: Atom missing }] }]
                    }
                }, _
                ] || DirectiveTarget(primitive) is not { Arity: 2 } worker
                || DirectiveTarget(plain) is not { Arity: 1 } baseCase
                || DirectiveTarget(header) is not { Arity: 1 } parse
                || DirectiveTarget(select) is not { Arity: 2 } lookup
                || new[] { dispatch, loop, constructed, worker, baseCase, parse, lookup }.Select(f => (f.Name, f.Arity)).Distinct().Count() != 7
                || !ReadDirectiveHeader(parse) || !HasFixedTupleResult(baseCase, 2))
            {
                return null;
            }

            if (open)
            {
                var unbounded = new DirectiveFamily(
                    dispatch,
                    loop,
                    constructed,
                    worker,
                    lookup,
                    parse,
                    baseCase,
                    stream,
                    indefinite,
                    primitive,
                    missing,
                    scalar,
                    scalar,
                    [],
                    Open: true
                );

                return HasOpenDirectiveEdges(unbounded) ? unbounded : null;
            }

            var seeds = new HashSet<Term>();
            var columns = new Dictionary<(string, int), int>
            {
                [(dispatch.Name, 5)] = 3,
                [(loop.Name, 3)] = 0,
                [(constructed.Name, 2)] = 0,
                [(lookup.Name, 2)] = 1,
                [(worker.Name, 2)] = 0
            };
            // Use a finite overapproximation: each literal root, each suffix
            // and every singleton constructed from its head. Refuse open
            // callers, escaping fun references and dynamic directive sources.
            if (!HasOnlyLocalCalls(worker, 2, (caller, call) =>
                columns.ContainsKey((caller.Name, caller.Arity)) || ReadSeed(caller, call))
                || seeds.Count == 0)
            {
                return null;
            }
            var inputs = new HashSet<Term> { Nil.Value };
            var keys = new HashSet<Atom>();
            foreach (var seed in seeds)
            {
                Term cursor = seed;
                while (cursor is Cons cell)
                {
                    inputs.Add(cursor);
                    inputs.Add(Term.List(cell.Head));
                    if (cell.Head is TupleTerm { Items: [Atom selector, var value] } && value is Cons or Integer)
                    {
                        keys.Add(selector);
                    }
                    else if (!scalar.Equals(cell.Head))
                    {
                        return null;
                    }
                    cursor = cell.Tail;
                }
                if (cursor is not Nil)
                {
                    return null;
                }
            }

            var allowed = new HashSet<Atom>();
            if (constructed.Clauses[3].Guard is not Expr.GuardAlternatives alternatives)
            {
                return null;
            }
            foreach (var guard in alternatives.Items)
            {
                if (guard is not Expr.Binary { Operator: ErlangOperators.ExactEqual, Right: Expr.Literal { Value: Atom alternative } })
                {
                    return null;
                }
                allowed.Add(alternative);
            }
            allowed.IntersectWith(keys);
            if (allowed.Count != 1 || keys.Count < 2)
            {
                return null;
            }

            var plan = new DirectiveFamily(
                dispatch,
                loop,
                constructed,
                worker,
                lookup,
                parse,
                baseCase,
                stream,
                indefinite,
                primitive,
                missing,
                scalar,
                allowed.Single(),
                inputs
            );
            if (!ReadDirectiveDispatch(plan, false) || !ReadDirectiveSelection(plan, false)
                || !ReadDirectiveStream(plan, false) || !ProveDirectiveResults(plan))
            {
                return null;
            }

            foreach (var (target, index) in columns)
            {
                if (!HasOnlyLocalCalls(localFunctions[target], target.Item2, (caller, call) =>
                    ValidateEdge(
                        caller,
                        call,
                        index,
                        target
                    )))
                {
                    return null;
                }
            }

            return plan;

            bool ReadSeed(FunctionDefinition caller, Expr.Call call)
            {
                if (TryFoldSourceConstant(call.Arguments[0], out var value))
                {
                    seeds.Add(value);

                    return true;
                }
                if (call.Arguments[0] is not Expr.Variable parameter || caller.Clauses is not [var clause]
                    || !HasUnconditionalParameters(clause) || !HasUnshadowedInvocation(clause, call))
                {
                    return false;
                }
                int position = Array.FindIndex(clause.Patterns.ToArray(), pattern =>
                    pattern is Erlang.Pattern.Variable name && !IsWildcard(name) && name.Name == parameter.Name);

                return position >= 0 && HasOnlyLocalCalls(
                    caller,
                    caller.Arity,
                    (_, invoke) =>
                {
                    if (!TryFoldSourceConstant(invoke.Arguments[position], out var literal))
                    {
                        return false;
                    }
                    seeds.Add(literal);

                    return true;
                }
                );
            }

            bool ValidateEdge(
                FunctionDefinition caller,
                Expr.Call call,
                int parameter,
                (string, int) target
            )
            {
                var name = (caller.Name, caller.Arity);
                if (!columns.TryGetValue(name, out int input))
                {
                    return target == (worker.Name, 2);
                }
                if (target == (dispatch.Name, 5) && name != (worker.Name, 2)
                    || target == (lookup.Name, 2) && name != (lookup.Name, 2) && name != (constructed.Name, 2)
                    || target == (constructed.Name, 2) && name != (dispatch.Name, 5) && name != (constructed.Name, 2)
                    || target == (loop.Name, 3) && name != (dispatch.Name, 5) && name != (loop.Name, 3))
                {
                    return false;
                }
                var row = caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, call));
                if (row is null || !IsDirectivePattern(row.Patterns[input]))
                {
                    return false;
                }
                // After equality dispatch, an unreachable case arm cannot
                // contribute a new argument to its recursive component.
                if (name == (constructed.Name, 2) && target == (worker.Name, 2)
                    && decision.Clauses.Any(arm => arm.Patterns is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, _] }]
                        && !keys.Contains(key) && HasUnshadowedInvocation(arm, call)))
                {
                    return true;
                }
                foreach (var term in inputs)
                {
                    var environment = new Dictionary<string, Term>();
                    if (!row.Patterns[input].Match(term, environment))
                    {
                        continue;
                    }
                    if (row.Guard is Expr.Call { Arguments: [Expr.Variable checkedValue] } test
                        && IsDirectStateBif(test, AutoImportNames.IsList, checkedValue.Name)
                        && environment.TryGetValue(checkedValue.Name, out var element) && element is not (Cons or Nil))
                    {
                        continue;
                    }

                    if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[parameter], out var actual, environment)
                        || !inputs.Contains(actual))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private static bool IsDirectivePattern(Erlang.Pattern input) => input switch
        {
            Erlang.Pattern.Variable or Erlang.Pattern.Literal or Erlang.Pattern.Any => true,
            Erlang.Pattern.Tuple tuple => tuple.Items.All(IsDirectivePattern),
            Erlang.Pattern.List list => list.Items.All(IsDirectivePattern) && (list.Tail is null || IsDirectivePattern(list.Tail)),
            AliasPattern alias => IsDirectivePattern(alias.Left) && IsDirectivePattern(alias.Right),
            _ => false
        };


        private static bool ReadDirectiveHeader(FunctionDefinition function)
        {
            bool oneBit = false;
            bool extended = false;
            foreach (var row in function.Clauses)
            {
                if (row.Patterns is not [BitPattern bits])
                {
                    return false;
                }
                Expr[] steps = row.Body is Expr.Sequence sequence ? sequence.Items.ToArray() : [row.Body];
                if (steps is not [.., Expr.Tuple { Items: [var form, var key, var value, var tail] }])
                {
                    return false;
                }
                var sources = new List<BitPattern> { bits };
                sources.AddRange(steps.SkipLast(1).OfType<Expr.Match>().Select(match => match.Pattern).OfType<BitPattern>());
                if (form is Expr.Variable variable && bits.Segments.Any(segment => IsFixedBits(segment, 1)
                    && IsBoundField(segment, variable.Name)))
                {
                    oneBit = true;
                }
                else if (form is Expr.Literal { Value: Integer marker } && marker.Value == 2)
                {
                    extended = true;
                }
                else
                {
                    return false;
                }

                if (!IntegerResult(key) || !BinaryResult(value) || !BinaryResult(tail))
                {
                    return false;
                }

                bool BinaryResult(Expr expression) =>
                    expression is Expr.Bits { Segments.Count: 0 } or Expr.Literal { Value: BitString { IsBinary: true } }
                    || expression is Expr.Variable name && sources.SelectMany(source => source.Segments).Any(segment =>
                        segment.Specification is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit }
                        && IsBoundField(segment, name.Name));

                bool IntegerResult(Expr expression) => expression switch
                {
                    Expr.Binary { Operator: ErlangOperators.BitwiseOr or ErlangOperators.BitwiseAnd or ErlangOperators.ShiftLeft } => true,
                    Expr.Binary { Operator: ErlangOperators.Plus } plus => IntegerResult(plus.Left) && IntegerResult(plus.Right),
                    Expr.Variable number => bits.Segments.Any(segment =>
                        segment.Specification.Type == BitSegmentTypes.Integer && IsBoundField(segment, number.Name)),
                    Expr.Literal { Value: Integer } => true,
                    _ => false
                };
            }

            return oneBit && extended;
        }

        private bool ProveDirectiveResults(DirectiveFamily plan)
        {
            var active = new HashSet<(string, int)>();
            var established = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            if (!Pair(plan.Plain) || !Pair(plan.Indefinite) || !Pair(plan.Primitive))
            {
                return false;
            }

            return HasOnlyLocalCalls(plan.Indefinite, 3, (_, call) => ReferenceEquals(call, plan.IndefiniteInput) || established.Contains(call))
                && HasOnlyLocalCalls(
                    plan.Dispatch,
                    5,
                    (caller, call) =>
                Same(caller, plan.Primitive) && (established.Contains(call)
                    || !plan.Open && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                        && IsDirectivePattern(row.Patterns[0]) && plan.Inputs.All(term => !row.Patterns[0].Match(term, new()))))
                );

            bool Record(Expr.Call call)
            {
                established.Add(call);

                return true;
            }

            static bool Same(FunctionDefinition left, FunctionDefinition right) =>
                left.Name == right.Name && left.Arity == right.Arity;

            bool Pair(FunctionDefinition definition)
            {
                var key = (definition.Name, definition.Arity);
                if (!active.Add(key))
                {
                    return true;
                }
                bool proven = CheckDefinition(definition);
                active.Remove(key);

                return proven;
            }

            bool CheckDefinition(FunctionDefinition definition)
            {
                bool primitive = Same(definition, plan.Primitive);
                bool indefinite = Same(definition, plan.Indefinite);
                foreach (var row in definition.Clauses)
                {
                    if (primitive && !plan.Open && (!IsDirectivePattern(row.Patterns[0])
                        || plan.Inputs.All(term => !row.Patterns[0].Match(term, new()))))
                    {
                        if (!IsDirectivePattern(row.Patterns[0]))
                        {
                            return false;
                        }
                        continue;
                    }

                    var bits = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var pattern in row.Patterns.OfType<BitPattern>())
                    {
                        BinaryFields(pattern, bits);
                    }
                    if (indefinite && row.Patterns[1] is Erlang.Pattern.Variable incoming && !IsWildcard(incoming))
                    {
                        bits.Add(incoming.Name);
                    }
                    if (!Return(row.Body, bits, []))
                    {
                        return false;
                    }
                }

                return true;

                bool Return(Expr body, HashSet<string> binaries, HashSet<string> forms)
                {
                    if (body is Expr.Sequence sequence)
                    {
                        foreach (var step in sequence.Items.SkipLast(1))
                        {
                            if (step is not Expr.Match match)
                            {
                                return false;
                            }
                            Bind(
                                match.Pattern,
                                match.Value,
                                binaries,
                                forms
                            );
                        }

                        return Return(sequence.Items[^1], binaries, forms);
                    }
                    if (body is Expr.Case choice)
                    {
                        foreach (var branch in choice.Clauses)
                        {
                            if (branch.Patterns is not [var pattern])
                            {
                                return false;
                            }
                            var values = new HashSet<string>(binaries);
                            var selectors = new HashSet<string>(forms);
                            Bind(
                                pattern,
                                choice.Value,
                                values,
                                selectors
                            );
                            if (!Return(branch.Body, values, selectors))
                            {
                                return false;
                            }
                        }

                        return true;
                    }
                    if (plan.Open && primitive && body is Expr.Tuple { Items: [_, Expr.Tuple] })
                    {
                        return true;
                    }
                    if (body is Expr.Tuple { Items: [_, Expr.Variable tail] })
                    {
                        return binaries.Contains(tail.Name);
                    }
                    if (body is Expr.Literal missing)
                    {
                        return primitive && plan.Missing.Equals(missing.Value);
                    }
                    if (body is not Expr.Call call || DirectiveTarget(call) is not { } target)
                    {
                        return false;
                    }
                    if (Same(target, plan.Dispatch))
                    {
                        return primitive && call.Arguments is [
                            Expr.Variable form, _, Expr.Variable value, _, Expr.Variable rest
                        ] && forms.Contains(form.Name) && binaries.Contains(value.Name) && binaries.Contains(rest.Name)
                            && Record(call);
                    }
                    if (Same(target, plan.Indefinite))
                    {
                        return indefinite && call.Arguments[1] is Expr.Variable input && binaries.Contains(input.Name) && Record(call);
                    }

                    return (primitive || !Same(target, plan.Primitive)) && Pair(target);
                }
            }

            void Bind(
                Erlang.Pattern pattern,
                Expr expression,
                HashSet<string> binaries,
                HashSet<string> selectors
            )
            {
                if (pattern is BitPattern bits)
                {
                    BinaryFields(bits, binaries);

                    return;
                }
                if (pattern is not Erlang.Pattern.Tuple tuple || expression is not Expr.Call call
                    || DirectiveTarget(call) is not { } target)
                {
                    return;
                }
                if (Same(target, plan.Header) && tuple.Items.Count == 4)
                {
                    Remember(tuple.Items[0], selectors);
                    Remember(tuple.Items[2], binaries);
                    Remember(tuple.Items[3], binaries);
                }
                else if (tuple.Items.Count == 2 && !Same(target, plan.Dispatch) && Pair(target))
                {
                    Remember(tuple.Items[1], binaries);
                }
            }

            static void Remember(Erlang.Pattern pattern, HashSet<string> values)
            {
                if (pattern is Erlang.Pattern.Variable name && !IsWildcard(name))
                {
                    values.Add(name.Name);
                }
            }

            static void BinaryFields(BitPattern bits, HashSet<string> values)
            {
                foreach (var part in bits.Segments)
                {
                    if (part.Specification is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit })
                    {
                        Remember(part.Value, values);
                    }
                }
            }
        }

        private DirectiveFamily? finiteDirectiveFamily;
        private bool finiteDirectiveAnalyzed;

        private DirectiveFamily? ReadFiniteFamily(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return null;
            }
            if (!finiteDirectiveAnalyzed)
            {
                finiteDirectiveAnalyzed = true;
                foreach (var candidate in localFunctions.Values.Where(f => f.Arity == 5 && f.Clauses.Count == 4))
                {
                    if ((ReadDirectiveFamily(candidate) ?? ReadDirectiveFamily(candidate, true)) is { } family)
                    {
                        finiteDirectiveFamily = family;
                        break;
                    }
                }
            }
            if (finiteDirectiveFamily is not { } found)
            {
                return null;
            }

            return new[] { found.Stream, found.Dispatch, found.Indefinite, found.Select }
                .Any(f => f.Name == function.Name && f.Arity == function.Arity
                    && f.Clauses.SequenceEqual(function.Clauses)) ? found : null;
        }

        // An open directive column can still have a closed result domain.
        // Keep the singleton-list clauses and all failure edges in this case.
        private bool HasOpenDirectiveEdges(DirectiveFamily plan)
        {
            if (!ReadDirectiveDispatch(plan, false) || !ReadDirectiveSelection(plan, false)
                || !ProveDirectiveResults(plan)
                || !ProvesPrimitiveHeaderShape(plan.Header)
                || ReadPrimitiveBinaryProjection(plan.Plain) is not { } basic
                || basic.Header.Function != plan.Header.Name
                || plan.Stream.Clauses[3].Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [_, Erlang.Pattern.Variable id, _, _] } },
                        Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable passed, _] } select }
                    ]
                } || id.Name != passed.Name || IsWildcard(id)
                || plan.Select.Clauses[1].Body is not Expr.Call unwrap
                || plan.Select.Clauses[2].Body is not Expr.Call next
                || !HasOnlyLocalCalls(plan.Select, 2, (_, call) =>
                    ReferenceEquals(call, select) || ReferenceEquals(call, unwrap) || ReferenceEquals(call, next)))
            {
                return false;
            }

            return true;
        }

        private bool HasFiniteDirectiveInput(FunctionDefinition function, int column) =>
            ReadFiniteFamily(function) is { Open: false } family && (function.Name, function.Arity) == (family.Indefinite.Name, 3)
            && column == 0;

        private bool HasBinaryDirectiveInput(FunctionDefinition function, int column) =>
            column == 1 && HasFiniteDirectiveInput(function, 0);

        private bool HasBinaryOrMissingResult(Expr.Call call, Atom missing) =>
            parentFunction is { } caller && ReadFiniteFamily(caller) is { } family
            && (caller.Name, caller.Arity) == (family.Indefinite.Name, 3)
            && call.Module is null && !call.DynamicRemote && call.Function == family.Primitive.Name
            && call.Arguments.Count == 2 && family.Missing.Equals(missing)
            && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call));

        private bool TryEmitFiniteDirectiveFlow(FunctionDefinition function)
        {
            if (function.Clauses.Count is not (4 or 6) || function.Arity is not (2 or 5)
                || function.Arity == 2 && function.Clauses[0].Patterns.All(p => p is not Erlang.Pattern.List)
                || ReadFiniteFamily(function) is not { } family)
            {
                return false;
            }

            return function.Arity == 5 ? ReadDirectiveDispatch(family, true)
                : function.Name == family.Stream.Name ? ReadDirectiveStream(family, true)
                : ReadDirectiveSelection(family, true);
        }
    }
}
