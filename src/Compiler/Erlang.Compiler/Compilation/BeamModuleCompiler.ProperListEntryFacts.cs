namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition>? properListSourceFunctions;
    private ProperListEntryFacts? pairListFacts;
    private ProperListEntryFacts? resultAlternatives;
    private ProperListEntryFacts? projectedListEntries;
    private ProperListEntryFacts? projectedArgumentTypes;

    private ProperListEntryFacts? consBranchFacts;

    private ProperListEntryFacts? ReadConsBranchFacts()
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.ReadConsBranchFacts();
        }
        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return null;
        }

        return consBranchFacts ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: true,
            trackConsBranches: true
        );
    }

    private int ReadProjectedArgumentType((string Name, int Arity) signature, int index, bool element = false)
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.ReadProjectedArgumentType(signature, index, element);
        }
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || properListSourceFunctions is null
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 }
            || exportedFunctions.Contains(signature))
        {
            return 0;
        }

        projectedArgumentTypes ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: true,
            trackProjectionTypes: true
        );

        return element ? projectedArgumentTypes.ReadElementType(signature, index)
            : projectedArgumentTypes.ReadProjectionType(signature, index);
    }

    private bool HasProjectedListEntry((string Name, int Arity) signature, int input)
    {
        // Planning must see the same entry proof as emission. Otherwise the
        // measured number of branch labels shifts later local call targets.
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.HasProjectedListEntry(signature, input);
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 }
            || exportedFunctions.Contains(signature) || !properListSourceFunctions.TryGetValue(signature, out var target)
            // Generated mappers have their own failure edge and element proof.
            // Do not replace that proof with a fact about the outer list spine.
            || target.HasNilTerminatedMapperResult
            || input < 0 || input >= signature.Arity || target.Clauses.Count < 2
            || !target.Clauses.Any(row => input < row.Patterns.Count && row.Patterns[input] is Pattern.List { Items.Count: > 0 }))
        {
            return false;
        }

        return HasProperTailInput(signature, input);
    }

    private bool HasProperTailInput((string Name, int Arity) signature, int input)
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.HasProperTailInput(signature, input);
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 } || exportedFunctions.Contains(signature))
        {
            return false;
        }

        projectedListEntries ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: true,
            includeAtomDomains: true,
            trackPairSpines: true
        );

        return projectedListEntries.Proves(signature, input, nonempty: false);
    }

    private ProperListEntryFacts? ReadResultAlternatives()
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.ReadResultAlternatives();
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return null;
        }

        return resultAlternatives ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: true,
            includeAtomDomains: true,
            trackAlternatives: true
        );
    }

    private (IReadOnlyList<FunctionDefinition>, IReadOnlyList<BeamSourceLocation>) RemoveCoveredPairFallbacks(
        IReadOnlyList<FunctionDefinition> functions,
        IReadOnlyList<BeamSourceLocation> locations
    )
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || OnLoadFunction is not null
            || sourceModule?.DeclaredNifs is { Count: > 0 } || functions.Any(f => f.IsInlineFailure))
        {
            return (functions, locations);
        }

        GeneralEmitter? facts = null;
        FunctionDefinition[]? rewritten = null;
        var removed = new HashSet<(string Name, int Arity)>();
        for (int index = 0; index < functions.Count; index++)
        {
            var function = functions[index];
            var key = (function.Name, function.Arity);
            if (!exportedFunctions.Contains(key) && function.Clauses is [
                { Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }] } unreachable,
                { Guard: null, Patterns: [Pattern.Variable] } remaining])
            {
                facts ??= new GeneralEmitter(
                    this,
                    new Dictionary<(string Name, int Arity), int>(),
                    functions.ToDictionary(candidate => (candidate.Name, candidate.Arity)),
                    default,
                    frameSize: 0
                );
                if (facts.HasOnlyForwardedFalse(function))
                {
                    rewritten ??= functions.ToArray();
                    rewritten[index] = function with { Clauses = [remaining] };
                    removed.UnionWith(References([unreachable]));
                    continue;
                }
            }

            if (exportedFunctions.Contains(key) || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null } fallback)
            {
                continue;
            }

            for (int argument = 0; argument < fallback.Patterns.Count; argument++)
            {
                if (fallback.Patterns[argument] is not Pattern.List { Items: [Pattern.Variable], Tail: Pattern.Variable })
                {
                    continue;
                }

                var covered = new HashSet<Atom>();
                foreach (var clause in function.Clauses.SkipLast(1))
                {
                    if (clause.Guard is not null || clause.Patterns[argument] is not Pattern.List
                        { Items: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }], Tail: Pattern.Variable rest })
                    {
                        continue;
                    }
                    var other = clause.Patterns.Where((_, position) => position != argument).ToArray();
                    if (other.All(pattern => pattern is Pattern.Variable)
                        && DistinctBindings([.. other.Cast<Pattern.Variable>(), value, rest]))
                    {
                        covered.Add(tag);
                    }
                }

                if (covered.Count == 0)
                {
                    continue;
                }

                pairListFacts ??= new ProperListEntryFacts(
                    this,
                    functions.ToDictionary(f => (f.Name, f.Arity)),
                    exportedFunctions,
                    includeListResults: true,
                    includeAtomDomains: true
                );
                if (pairListFacts.ReadPairListTags(key, argument) is not { } tags || !tags.IsSubsetOf(covered))
                {
                    continue;
                }

                // A proper list cannot execute this last cons arm. Account
                // for its references before assigning labels and fun ordinals.
                rewritten ??= functions.ToArray();
                rewritten[index] = function with { Clauses = function.Clauses.SkipLast(1).ToArray() };
                removed.UnionWith(References([fallback]));
                break;
            }
        }

        if (rewritten is null)
        {
            return (functions, locations);
        }

        // A back edge from a discarded private helper does not keep it alive.
        // Keep all unaffected roots and walk their remaining direct and fun references.
        return BeamSourceReachability.Retain(
            rewritten,
            locations,
            function =>
            exportedFunctions.Contains((function.Name, function.Arity)) || !removed.Contains((function.Name, function.Arity))
        );

        static IEnumerable<(string, int)> References(IReadOnlyList<Clause> clauses)
        {
            foreach (var node in LocalFunctionEntries.ClauseExpressions(clauses).SelectMany(LocalFunctionEntries.Walk))
            {
                if (node is Expr.Call { Module: null, DynamicRemote: false } call)
                {
                    yield return (call.Function, call.Arguments.Count);
                }
                else if (node is Expr.FunctionReference reference)
                {
                    yield return (reference.Name, reference.Arity);
                }
            }
        }
    }

    private ProperListEntryFacts? properListEntryFacts;
    private ProperListEntryFacts? listResultEntryFacts;
    private ProperListEntryFacts? guardedFieldFacts;

    private bool HasGuardedAtomInput((string Name, int Arity) signature, int argument)
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.HasGuardedAtomInput(signature, argument);
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 } || exportedFunctions.Contains(signature))
        {
            return false;
        }

        guardedFieldFacts ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: false,
            includeAtomDomains: true,
            trackGuardedFields: true
        );

        return guardedFieldFacts.ReadOnlyAtoms(signature, argument) is { Count: > 0 };
    }

    private ProperListEntryFacts? structuralAtomEntryFacts;
    private BeamModuleCompiler? listResultFactSource;

    private bool HasProperListEntryFact((string Name, int Arity) signature, int argument) =>
        HasLocalListEntryFact(signature, argument, nonempty: false)
        || argument == 0 && properListSourceFunctions is not null
            && properListSourceFunctions.TryGetValue(signature, out var function)
            && function.HasNilTerminatedMapperResult && (function.IsRecursiveListMapper || function.IsClosedListMapper)
            && !exportedFunctions.Contains(signature)
            && HasListEntryFactWithCallResults(signature, argument);

    private bool HasNonemptyListEntryFact((string Name, int Arity) signature, int argument) =>
        HasLocalListEntryFact(signature, argument, nonempty: true);

    private bool HasLocalListEntryFact((string Name, int Arity) signature, int argument, bool nonempty) =>
        ReadPrivateEntryFacts()?.Proves(signature, argument, nonempty) == true;

    private (long Lower, long Upper)? ReadIntegerEntryRange((string Name, int Arity) signature, int argument) =>
        ReadPrivateEntryFacts()?.ReadIntegerRange(signature, argument);

    private bool HasIntegerEntryFact((string Name, int Arity) signature, int argument) =>
        ReadPrivateEntryFacts()?.ProvesInteger(signature, argument) == true;

    private bool HasTuplePairEntryFact((string Name, int Arity) signature, int argument) =>
        ReadPrivateEntryFacts()?.ProvesTuplePair(signature, argument) == true;

    private bool HasNumericEntryFact((string Name, int Arity) signature, int argument) =>
        ReadPrivateEntryFacts()?.ProvesNumber(signature, argument) == true;

    private bool HasMapEntryFact((string Name, int Arity) signature, int argument) =>
        (layoutProbeSource ?? this).ReadPrivateEntryFacts()?.ProvesMap(signature, argument) == true;

    private bool HasListEntryFactWithCallResults((string Name, int Arity) signature, int argument) =>
        (listResultFactSource ?? this).ReadPrivateEntryFacts(includeListResults: true)
            ?.Proves(signature, argument, nonempty: false) == true;

    private ProperListEntryFacts? capturedEntryAtoms;

    private bool HasCapturedAtomInput((string Name, int Arity) signature, int index)
    {
        if (layoutProbeSource is not null)
        {
            return layoutProbeSource.HasCapturedAtomInput(signature, index);
        }

        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 }
            || exportedFunctions.Contains(signature) || !properListSourceFunctions.ContainsKey(signature))
        {
            return false;
        }

        capturedEntryAtoms ??= new ProperListEntryFacts(
            this,
            properListSourceFunctions,
            exportedFunctions,
            includeListResults: false,
            includeAtomDomains: true,
            trackCapturedAtoms: true
        );

        return capturedEntryAtoms.ReadAtoms(signature, index) is { Count: > 0 };
    }

    private IReadOnlySet<Atom>? ReadStructuralEntryAtoms((string Name, int Arity) signature, int argument) =>
        (layoutProbeSource ?? this).ReadPrivateEntryFacts(includeAtomDomains: true)?.ReadAtoms(signature, argument);

    private ProperListEntryFacts? ReadPrivateEntryFacts(bool includeListResults = false, bool includeAtomDomains = false)
    {
        if (properListSourceFunctions is null || !SsaTypeInferenceEnabled || ModuleOptimizationDisabled
            || OnLoadFunction is not null || sourceModule?.DeclaredNifs is { Count: > 0 })
        {
            return null;
        }

        if (includeAtomDomains)
        {
            return structuralAtomEntryFacts ??= new ProperListEntryFacts(
                this,
                properListSourceFunctions,
                exportedFunctions,
                includeListResults: false,
                includeAtomDomains: true
            );
        }

        return includeListResults
            ? listResultEntryFacts ??= new ProperListEntryFacts(
                this,
                properListSourceFunctions,
                exportedFunctions,
                includeListResults: true
            )
            : properListEntryFacts ??= new ProperListEntryFacts(
                this,
                properListSourceFunctions,
                exportedFunctions,
                includeListResults: false
            );
    }

    private sealed partial class ProperListEntryFacts
    {
        [Flags]
        private enum Shape
        {
            Unreachable = 0,
            EmptyList = 1,
            ProperCons = 2,
            ImproperCons = 4,
            NonList = 8,
            ProperList = EmptyList | ProperCons,
            Cons = ProperCons | ImproperCons,
            Unknown = ProperList | ImproperCons | NonList
        }

        [Flags]
        private enum IntegerProof
        {
            None = 0,
            BitCapture = 1,
            PairMember = 2,
            FirstOfPair = 4,
            SecondOfPair = 8
        }

        private const IntegerProof ScalarProofs = IntegerProof.BitCapture | IntegerProof.PairMember;
        private const IntegerProof PairProofs = IntegerProof.FirstOfPair | IntegerProof.SecondOfPair;

        [Flags]
        private enum ListMembers
        {
            None = 0,
            First = 1,
            Second = 2
        }

        private readonly record struct Fact(
            Shape Possible,
            (long Lower, long Upper)? Integer = null,
            (long Lower, long Upper)? Elements = null,
            bool ProvenInteger = false,
            IntegerProof Proof = IntegerProof.None,
            bool IsTuplePair = false,
            bool ProvenNumber = false,
            bool IsMap = false,
            AtomDomain? Atoms = null,
            RecordAtomFields? RecordAtoms = null,
            AtomDomain? PairTags = null,
            AtomDomain? ElementAtoms = null,
            AtomDomain? ElementTags = null,
            bool IntegerElements = false,
            ListMembers ProperFields = ListMembers.None,
            ListMembers ElementFields = ListMembers.None,
            int ProjectedType = 0,
            int ElementType = 0,
            OutcomeRows? Rows = null
        )
        {
            internal static readonly Fact Unreachable = new(Shape.Unreachable);
            internal static readonly Fact EmptyList = new(Shape.EmptyList);
            internal static readonly Fact Unknown = new(Shape.Unknown);
            internal static readonly Fact UnboundedInteger = new(Shape.NonList, ProvenInteger: true);

            internal bool IsInteger => Integer is not null || ProvenInteger;
            internal bool HasIntegerKind => IsInteger || (Proof & ScalarProofs) != 0;

            internal bool IsNumber => HasIntegerKind || ProvenNumber;

            internal bool MayContainCons => (Possible & Shape.Cons) != 0;

            internal int ProjectionType => Possible switch
            {
                Shape.ProperCons or Shape.ImproperCons or Shape.Cons => ConsTypeBits,
                Shape.EmptyList => ProperListTypeBits & ~ConsTypeBits,
                Shape.ProperList => ProperListTypeBits,
                _ => ProjectedType
            };

            internal bool IsProper => Possible != Shape.Unreachable && (Possible & ~Shape.ProperList) == 0;

            internal Fact Intersect(Shape admitted)
            {
                Shape possible = Possible & admitted;

                return new Fact(
                    possible,
                    (possible & Shape.NonList) != 0 ? Integer : null,
                    (possible & Shape.Cons) != 0 ? Elements : null,
                    (possible & Shape.NonList) != 0 && ProvenInteger,
                    (possible & Shape.NonList) != 0 ? Proof : IntegerProof.None,
                    (possible & Shape.NonList) != 0 && IsTuplePair,
                    (possible & Shape.NonList) != 0 && ProvenNumber,
                    (possible & Shape.NonList) != 0 && IsMap,
                    (possible & Shape.NonList) != 0 ? Atoms : null,
                    (possible & Shape.NonList) != 0 ? RecordAtoms : null,
                    (possible & Shape.NonList) != 0 ? PairTags : null,
                    (possible & Shape.Cons) != 0 ? ElementAtoms : null,
                    (possible & Shape.Cons) != 0 ? ElementTags : null,
                    (possible & Shape.Cons) != 0 && IntegerElements,
                    (possible & Shape.NonList) != 0 ? ProperFields : ListMembers.None,
                    (possible & Shape.Cons) != 0 ? ElementFields : ListMembers.None,
                    possible != Shape.Unreachable ? ProjectedType : 0,
                    (possible & Shape.Cons) != 0 ? ElementType : 0
                );
            }
        }

        private readonly BeamModuleCompiler owner;
        private readonly bool includeListResults;
        private readonly bool includeAtomDomains;
        private readonly bool trackGuardedFields;
        private readonly bool trackCapturedAtoms;
        private readonly bool trackAlternatives;
        private readonly bool trackPairSpines;
        private readonly bool trackProjectionTypes;
        private readonly bool trackConsBranches;
        internal const int MaximumAtomCharacter = 0x10ffff;
        private readonly IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions;
        private readonly HashSet<(string Name, int Arity)> exports;
        private readonly Dictionary<(string Name, int Arity), Fact[]> incoming = [];
        private readonly Dictionary<(string Name, int Arity), Fact> results = [];
        private readonly Dictionary<(string Name, int Arity), HashSet<(string Name, int Arity)>> dependents = [];
        private readonly HashSet<(string Name, int Arity)> queued = [];
        private readonly Queue<(string Name, int Arity)> work = [];
        private (string Name, int Arity) current;

        internal ProperListEntryFacts(
            BeamModuleCompiler owner,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> functions,
            IReadOnlySet<(string Name, int Arity)> exports,
            bool includeListResults,
            bool includeAtomDomains = false,
            bool trackAlternatives = false,
            bool trackPairSpines = false,
            bool trackProjectionTypes = false,
            bool trackOutcomeRows = false,
            bool trackCapturedAtoms = false,
            bool trackConsBranches = false,
            bool trackGuardedFields = false
        )
        {
            this.owner = owner;
            this.includeListResults = includeListResults;
            this.includeAtomDomains = includeAtomDomains;
            this.trackAlternatives = trackAlternatives;
            this.trackPairSpines = trackPairSpines;
            this.trackProjectionTypes = trackProjectionTypes;
            this.trackOutcomeRows = trackOutcomeRows;
            this.trackCapturedAtoms = trackCapturedAtoms;
            this.trackConsBranches = trackConsBranches;
            this.trackGuardedFields = trackGuardedFields;
            this.functions = functions;
            this.exports = exports.ToHashSet();
            var escaped = functions.Values.SelectMany(function => LocalFunctionEntries.ClauseExpressions(function.Clauses))
                .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.FunctionReference>()
                .Select(reference => (reference.Name, reference.Arity));
            foreach (var entry in exports.Concat(escaped))
            {
                AddCall(entry, UnknownArguments(entry.Arity));
            }

            while (work.TryDequeue(out current))
            {
                queued.Remove(current);
                // Recursive edges may update the argument vector while this function is being analyzed.
                var arguments = incoming[current].ToArray();
                Fact result = ReadClauses(functions[current].Clauses, arguments, new(StringComparer.Ordinal));
                Fact previous = results.GetValueOrDefault(current);
                Fact joined = Join(previous, result);
                if (joined == previous)
                {
                    continue;
                }

                results[current] = joined;
                if (dependents.TryGetValue(current, out var callers))
                {
                    foreach (var caller in callers)
                    {
                        Enqueue(caller);
                    }
                }
            }
        }

        internal int ReadElementType((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { IsProper: true, MayContainCons: true } input ? input.ElementType : 0;

        internal int ReadProjectionType((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument)?.ProjectionType ?? 0;

        // After is_nonempty_list succeeds, non-list alternatives (for
        // example a failed lookup) no longer affect the type of the tail.
        internal bool ProvesProperConsAlternative((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { } input
            && (input.Possible & Shape.Cons) == Shape.ProperCons;

        internal bool OnlyNilOnConsFailure((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { } fact && (fact.Possible & ~Shape.Cons) == Shape.EmptyList;

        internal bool Proves((string Name, int Arity) signature, int argument, bool nonempty) =>
            ReadEntryArgument(signature, argument) is { } input && input != Fact.Unreachable
            && (input.Possible & ~(nonempty ? Shape.Cons : Shape.ProperList)) == 0;

        internal (long Lower, long Upper)? ReadIntegerRange((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument)?.Integer;

        internal bool ProvesInteger((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { IsInteger: true };

        internal bool ProvesIntegerPairMember((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { } input && (input.Proof & IntegerProof.PairMember) != 0;

        internal bool ProvesTuplePair((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { IsTuplePair: true };

        internal bool ProvesNumber((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { IsNumber: true };

        internal IReadOnlySet<Atom>? ReadOnlyAtoms((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { Possible: Shape.NonList, Atoms: { } atoms }
                ? atoms.Values.ToHashSet() : null;

        internal IReadOnlySet<Atom>? ReadAtoms((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument)?.Atoms?.Values.ToHashSet();

        internal IReadOnlySet<Atom>? ReadPairListTags((string Name, int Arity) signature, int argument) =>
            Proves(signature, argument, nonempty: false)
                ? ReadEntryArgument(signature, argument)?.ElementTags?.Values.ToHashSet() : null;

        internal bool ReturnsOnly((string Name, int Arity) signature, Atom first, Atom second) =>
            results.TryGetValue(signature, out var result) && result.Possible == Shape.NonList
                && result.Atoms is { Values.Length: 2 } atoms && atoms.Values.Contains(first) && atoms.Values.Contains(second)
                && !first.Equals(second);

        internal bool ReturnsAtomOrList((string Name, int Arity) signature) =>
            results.TryGetValue(signature, out var result) && result.Atoms is not null
                && (result.Possible & Shape.NonList) != 0 && (result.Possible & Shape.ProperList) != 0
                && (result.Possible & Shape.ImproperCons) == 0;

        internal (long Lower, long Upper)? ReadListElements((string Name, int Arity) signature, int index) =>
            Proves(signature, index, false) ? ReadEntryArgument(signature, index)?.Elements : null;

        internal bool ProvesListSpine((string Name, int Arity) signature) =>
            results.TryGetValue(signature, out var fact) && fact != Fact.Unreachable && (fact.Possible & Shape.NonList) == 0;

        internal bool ProvesMap((string Name, int Arity) signature, int argument) =>
            ReadEntryArgument(signature, argument) is { IsMap: true };

        internal bool ProvesMapResult((string Name, int Arity) signature) =>
            results.TryGetValue(signature, out var result) && result.IsMap;

        internal bool ProvesTuplePairResult((string Name, int Arity) signature) =>
            results.TryGetValue(signature, out Fact result) && result.IsTuplePair;

        internal bool ProvesProperListResult((string Name, int Arity) signature) =>
            results.TryGetValue(signature, out Fact result) && result != Fact.Unreachable
            && (result.Possible & ~Shape.ProperList) == 0;

        private Fact? ReadEntryArgument((string Name, int Arity) signature, int argument) =>
            !exports.Contains(signature) && incoming.TryGetValue(signature, out var arguments)
            && argument >= 0 && argument < arguments.Length ? arguments[argument] : null;

        private void AddCall((string Name, int Arity) target, Fact[] arguments)
        {
            if (!functions.ContainsKey(target) || arguments.Contains(Fact.Unreachable))
            {
                return;
            }

            if (!incoming.TryGetValue(target, out var previous))
            {
                incoming.Add(target, arguments);
                Enqueue(target);

                return;
            }

            bool changed = false;
            for (int index = 0; index < arguments.Length; index++)
            {
                Fact joined = Join(previous[index], arguments[index]);
                changed |= joined != previous[index];
                previous[index] = joined;
            }

            if (changed)
            {
                Enqueue(target);
            }
        }

        private void Enqueue((string Name, int Arity) signature)
        {
            if (queued.Add(signature))
            {
                work.Enqueue(signature);
            }
        }

        private Fact ReadClauses(
            IReadOnlyList<Clause> clauses,
            IReadOnlyList<Fact> arguments,
            Dictionary<string, Fact> outer,
            Expr.Variable? selector = null
        )
        {
            if (arguments.Contains(Fact.Unreachable))
            {
                return Fact.Unreachable;
            }

            Fact result = Fact.Unreachable;
            foreach (var clause in clauses)
            {
                if (trackOutcomeRows && arguments is [{ Rows: { } rows }] &&
                    clause.Patterns is [Pattern.Tuple patternRow] && !rows.Admits(patternRow))
                {
                    continue;
                }

                var scope = new Dictionary<string, Fact>(outer, StringComparer.Ordinal);
                for (int index = 0; index < clause.Patterns.Count; index++)
                {
                    Fact argument = index < arguments.Count ? arguments[index] : Fact.Unknown;
                    // A checked cons proves a head and a tail. Only the
                    // producer can also establish how that tail terminates.
                    if (trackConsBranches && clause.Patterns[index] is AliasPattern alias
                        && (alias.Left is Pattern.List { Items.Count: > 0 } || alias.Right is Pattern.List { Items.Count: > 0 }))
                    {
                        argument = argument.Intersect(Shape.Cons);
                    }
                    Bind(clause.Patterns[index], argument, scope);
                }

                // The case variable is also the matched value. On this
                // edge a returned selector contributes [] to the result
                // even if the input tail had an unknown termination.
                if (trackAlternatives && selector is not null && clause.Patterns is [var selected]
                    && IsEmptyListPattern(selected))
                {
                    scope[selector.Name] = Fact.EmptyList;
                }

                if (selector is not null && clause.Patterns is [var pattern] && MatchesMap(pattern))
                {
                    RefineToMap(selector, scope);
                }

                int trailingExpressions = clause.Guard is null ? 1 : 2;
                foreach (var expression in LocalFunctionEntries.ClauseExpressions([clause]).SkipLast(trailingExpressions))
                {
                    ObserveUnknownCalls(expression);
                }

                if (clause.Guard is { } guard)
                {
                    Read(guard, new(scope, StringComparer.Ordinal));
                    RefineSuccessfulGuard(guard, scope);
                }

                if (trackGuardedFields)
                {
                    for (int index = 0; index < clause.Patterns.Count && index < arguments.Count; index++)
                    {
                        RefineTaggedFields(
                            clause.Patterns[index],
                            arguments[index],
                            clause.Guard,
                            scope
                        );
                    }
                }

                result = Join(result, Read(clause.Body, scope));
            }

            return result;
        }

        private Fact Read(Expr expression, Dictionary<string, Fact> scope)
        {
            switch (expression)
            {
                case Expr.Literal { Value: Atom } when trackProjectionTypes:
                    return new Fact(Shape.NonList, ProjectedType: AtomTypeBits);
                case Expr.Literal { Value: TupleTerm } when trackProjectionTypes:
                    return new Fact(Shape.NonList, ProjectedType: TupleTypeBits);
                case Expr.Literal literal:
                    return ReadLiteral(literal.Value, includeAtomDomains, includeAtomDomains && includeListResults);
                case Expr.Variable variable:
                    return scope.GetValueOrDefault(variable.Name, Fact.Unknown);
                case Expr.Match match:
                    Fact matched = Read(match.Value, scope);
                    foreach (var patternExpression in LocalFunctionEntries.Children(match).SkipLast(1))
                    {
                        ObserveUnknownCalls(patternExpression);
                    }

                    if (match.Pattern is Pattern.List { Items.Count: > 0 })
                    {
                        matched = matched.Intersect(Shape.Cons);
                    }

                    if (matched != Fact.Unreachable)
                    {
                        if (MatchesMap(match.Pattern))
                        {
                            matched = matched with { IsMap = true };
                            if (match.Value is Expr.Variable receiver)
                            {
                                RefineToMap(receiver, scope);
                            }
                        }

                        Bind(match.Pattern, matched, scope);
                    }

                    return matched;
                case Expr.Sequence sequence:
                    return ReadSequence(sequence, scope);
                case Expr.Block block:
                    return Read(block.Body, scope);
                case Expr.List list:
                    Fact[] elements = ReadOperands(list.Items, scope);
                    if (elements.Contains(Fact.Unreachable))
                    {
                        return Fact.Unreachable;
                    }

                    Fact suffix = list.Tail is null ? Fact.EmptyList : Read(list.Tail, scope);
                    for (int index = elements.Length - 1; index >= 0; index--)
                    {
                        suffix = BuildCons(elements[index], suffix);
                    }

                    return suffix;
                case Expr.ListComprehension comprehension:
                    if (trackCapturedAtoms && comprehension is
                        {
                            Items: [Expr.Variable item],
                            Qualifiers: [
                                ComprehensionQualifier.Generator { Pattern: Pattern.Variable fresh, Source: Expr.Variable },
                                ComprehensionQualifier.Filter { Expression: Expr.Call filter }]
                        }
                        && item.Name == fresh.Name
                        && filter.Arguments.All(argument => argument is Expr.Variable or Expr.Literal))
                    {
                        // The generator shadows outer variables of the same
                        // name. The remaining variables are free in the loop.
                        var loop = new Dictionary<string, Fact>(scope, StringComparer.Ordinal)
                        {
                            [fresh.Name] = Fact.Unknown
                        };
                        ReadCall(filter, loop);
                    }
                    else
                    {
                        ObserveUnknownCalls(comprehension);
                    }

                    // Every normal comprehension result is a nil-terminated list.
                    return new Fact(Shape.ProperList);
                case Expr.Tuple tuple:
                    Fact[] fields = ReadOperands(tuple.Items, scope);
                    if (fields.Contains(Fact.Unreachable))
                    {
                        return Fact.Unreachable;
                    }

                    if (trackProjectionTypes)
                    {
                        return new Fact(
                            Shape.NonList,
                            ProjectedType: TupleTypeBits,
                            Rows: trackOutcomeRows ? new OutcomeRows(tuple, fields) : null
                        );
                    }
                    if (fields is [var first, var second])
                    {
                        IntegerProof proof = first.HasIntegerKind ? IntegerProof.FirstOfPair : IntegerProof.None;
                        if (second.HasIntegerKind)
                        {
                            proof |= IntegerProof.SecondOfPair;
                        }

                        return Fact.Unknown with
                        {
                            Proof = proof,
                            IsTuplePair = true,
                            PairTags = includeAtomDomains && includeListResults ? first.Atoms : null,
                            ProperFields = !trackPairSpines ? ListMembers.None
                                : (first.IsProper ? ListMembers.First : ListMembers.None)
                                    | (second.IsProper ? ListMembers.Second : ListMembers.None)
                        };
                    }

                    return Fact.Unknown;
                case Expr.Map map:
                    if (map.Base is { } baseValue && Read(baseValue, scope) == Fact.Unreachable)
                    {
                        return Fact.Unreachable;
                    }

                    foreach (MapField field in map.Fields)
                    {
                        if (Read(field.Key, scope) == Fact.Unreachable || Read(field.Value, scope) == Fact.Unreachable)
                        {
                            return Fact.Unreachable;
                        }
                    }

                    if (map.Base is Expr.Variable updated)
                    {
                        RefineToMap(updated, scope);
                    }

                    return Fact.Unknown with { IsMap = true };
                case Expr.RecordConstruction { Wildcard: null } selected
                    when includeAtomDomains && selected.Definition.Fields.All(field => field.Value is Expr.Literal):
                    return ReadRecordAtoms(selected, scope);
                case Expr.RecordUpdate updatedRecord when includeAtomDomains:
                    return ReadUpdatedRecordAtoms(updatedRecord, scope);
                case Expr.RecordAccess access when includeAtomDomains:
                    return ReadRecordFieldAtoms(access, scope);
                case Expr.RecordConstruction { Wildcard: null } record
                    when record.Definition.Fields.All(field => field.Value is Expr.Literal):
                    // The surrounding bindings apply to each explicit field.
                    // Independent scopes conservatively exclude newly bound siblings.
                    foreach (RecordField field in record.Fields)
                    {
                        Read(field.Value, new(scope, StringComparer.Ordinal));
                    }

                    return trackProjectionTypes ? new Fact(Shape.NonList, ProjectedType: TupleTypeBits) : Fact.Unknown;
                case Expr.RecordUpdate update:
                    Read(update.Value, new(scope, StringComparer.Ordinal));
                    foreach (RecordUpdateField field in update.Fields)
                    {
                        Read(field.Value, new(scope, StringComparer.Ordinal));
                    }

                    return Fact.Unknown;
                case Expr.Call call:
                    return ReadCall(call, scope);
                case Expr.Unary unary:
                    var unaryOperand = Read(unary.Operand, scope);
                    if (unaryOperand == Fact.Unreachable)
                    {
                        return Fact.Unreachable;
                    }

                    return includeAtomDomains && HasBooleanOperatorResult(unary) ? BooleanSuccess : Fact.Unknown;
                case Expr.Binary binary:
                    Fact leftOperand = Read(binary.Left, scope);
                    if (leftOperand == Fact.Unreachable)
                    {
                        return Fact.Unreachable;
                    }

                    if (binary.Operator is ErlangOperators.AndAlso or ErlangOperators.OrElse)
                    {
                        // Only the evaluated edge reaches the next operand. Its
                        // refinements cannot escape to the short edge. Reuse that
                        // private scope along the right spine of either operator.
                        var branchScope = new Dictionary<string, Fact>(scope, StringComparer.Ordinal);
                        Expr right = binary.Right;
                        while (right is Expr.Binary { Operator: ErlangOperators.OrElse or ErlangOperators.AndAlso } next)
                        {
                            if (Read(next.Left, branchScope) == Fact.Unreachable)
                            {
                                // The outer operator can still short-circuit.
                                return Fact.Unknown;
                            }

                            right = next.Right;
                        }

                        Fact shortcutResult = Read(right, branchScope);
                        if (includeAtomDomains && shortcutResult.Atoms is { Values.Length: > 0 } shortcutAtoms
                            && shortcutAtoms.Values.All(atom => atom.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False))
                        {
                            // The short edge yields a boolean. The evaluated edge
                            // returns its value unchanged, even for andalso/orelse.
                            return BooleanSuccess;
                        }

                        return Fact.Unknown;
                    }

                    Fact rightOperand = Read(binary.Right, scope);
                    if (rightOperand == Fact.Unreachable)
                    {
                        return Fact.Unreachable;
                    }

                    if (trackPairSpines && binary.Operator == ErlangOperators.Append && rightOperand.IsProper)
                    {
                        // A successful append copies the left spine and preserves the right tail.
                        return new Fact(Shape.ProperList);
                    }
                    if (includeAtomDomains && HasBooleanOperatorResult(binary))
                    {
                        return BooleanSuccess;
                    }

                    // beam_bounds:bounds/3. On the success edge of band a
                    // nonnegative mask bounds every possible integer input,
                    // including negative integers with infinite sign extension.
                    if (binary.Operator == ErlangOperators.BitwiseAnd)
                    {
                        var mask = rightOperand.Integer is { Lower: >= 0 } rightRange ? rightRange
                            : leftOperand.Integer is { Lower: >= 0 } leftRange ? leftRange : ((long Lower, long Upper)?)null;
                        if (mask is { } bound)
                        {
                            return new Fact(Shape.NonList, (0, bound.Upper), ProvenInteger: true);
                        }
                    }

                    // Successful integer-only operators do not require integer input
                    // proofs. Their failure edges never produce a value for a caller.
                    if (trackAlternatives && binary.Operator is ErlangOperators.Remainder or ErlangOperators.IntegerDivide
                        or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight or ErlangOperators.BitwiseAnd
                        or ErlangOperators.BitwiseOr)
                    {
                        return Fact.UnboundedInteger;
                    }

                    // Keep the integer kind without expanding ranges at every recursive step.
                    if (binary.Operator is not (ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply))
                    {
                        return Fact.Unknown;
                    }

                    if (leftOperand.IsInteger && rightOperand.IsInteger)
                    {
                        return Fact.UnboundedInteger;
                    }

                    // Arithmetic reaches a caller only on successful numeric
                    // operands. Preserve that fact without assuming an integer.
                    return leftOperand.HasIntegerKind && rightOperand.HasIntegerKind
                        ? Fact.Unknown with { Proof = (leftOperand.Proof | rightOperand.Proof) & ScalarProofs, ProvenNumber = true }
                        : Fact.Unknown with { ProvenNumber = true };
                case Expr.Case decision:
                    var selectedValue = Read(decision.Value, scope);
                    if (trackAlternatives && decision.Value is Expr.Call && selectedValue.Atoms is { Values: [var only] }
                        && decision.Clauses is [{ Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] } matchArm, var rest]
                        && key.Equals(only))
                    {
                        // With the only possible atom handled by the first
                        // unguarded arm, the other edge carries just the list.
                        return Join(
                            ReadClauses([matchArm], [selectedValue.Intersect(Shape.NonList)], scope),
                            ReadClauses([rest], [selectedValue.Intersect(Shape.EmptyList | Shape.Cons)], scope)
                        );
                    }

                    return ReadClauses(
                        decision.Clauses,
                        [selectedValue],
                        scope,
                        decision.Value as Expr.Variable
                    );
                case Expr.If decision:
                    return ReadClauses(decision.Clauses, [], scope);
                case Expr.Try attempted:
                    var bodyScope = new Dictionary<string, Fact>(scope, StringComparer.Ordinal);
                    Fact body = Read(attempted.Body, bodyScope);
                    Fact normal = attempted.Clauses.Count == 0 ? body : ReadClauses(attempted.Clauses, [body], bodyScope);
                    Fact exceptions = ReadClauses(attempted.Catches, [], scope);
                    if (attempted.After is { } cleanup)
                    {
                        Read(cleanup, new(scope, StringComparer.Ordinal));
                    }

                    return Join(normal, exceptions);
                case Expr.Catch caught:
                    Read(caught.Operand, new(scope, StringComparer.Ordinal));

                    return Fact.Unknown;
                case Expr.Fun closure:
                    ReadClosureCalls(closure, scope);

                    return Fact.Unknown;
                case Expr.Receive receive:
                    Fact received = ReadClauses(receive.Clauses, [], scope);
                    if (receive.Timeout is { } timeout && receive.After is { } after)
                    {
                        Read(timeout, new(scope, StringComparer.Ordinal));
                        received = Join(received, Read(after, new(scope, StringComparer.Ordinal)));
                    }

                    return received;
                default:
                    ObserveUnknownCalls(expression);

                    return Fact.Unknown;
            }
        }

        private void ReadClosureCalls(Expr.Fun closure, Dictionary<string, Fact> scope)
        {
            // beam_ssa_type:sig_make_fun supplies any for the formal
            // arguments and the creation-site types for free variables.
            // Keep only the properties requested by the entry analysis.
            var captures = new Dictionary<string, Fact>(StringComparer.Ordinal);
            foreach (var (name, fact) in scope)
            {
                if ((fact.IsTuplePair || trackCapturedAtoms && fact.Atoms is not null) && name != closure.SelfName)
                {
                    captures.Add(name, Fact.Unknown with
                    {
                        IsTuplePair = fact.IsTuplePair,
                        Atoms = trackCapturedAtoms ? fact.Atoms : null
                    });
                }
            }

            if (captures.Count != 0)
            {
                // Each head can introduce a different binding. Discard
                // the outer fact for all arms if any head shadows it.
                foreach (var row in closure.Clauses)
                {
                    foreach (var pattern in row.Patterns)
                    {
                        foreach (string name in Semantics.Variables(pattern))
                        {
                            captures.Remove(name);
                        }
                    }
                }
            }

            ReadClauses(closure.Clauses, [], captures);
        }

        private Fact ReadSequence(Expr.Sequence sequence, Dictionary<string, Fact> scope)
        {
            // Successful pattern matches narrow subsequent expressions in this sequence.
            // Existing bindings in the outer scope remain independent of sibling evaluation.
            var continuation = new Dictionary<string, Fact>(scope, StringComparer.Ordinal);
            Fact result = Fact.Unknown;
            foreach (Expr item in sequence.Items)
            {
                result = Read(item, continuation);
                if (result == Fact.Unreachable)
                {
                    return result;
                }

                if (item is Expr.Match
                    {
                        Pattern: Pattern.List { Items.Count: > 0 },
                        Value: Expr.Variable source
                    })
                {
                    continuation[source.Name] = result;
                }
            }

            foreach (var (name, fact) in continuation)
            {
                scope.TryAdd(name, fact);
            }

            return result;
        }

        private Fact ReadCall(Expr.Call call, Dictionary<string, Fact> scope)
        {
            Fact[] arguments = ReadOperands(call.Arguments, scope);
            if (arguments.Contains(Fact.Unreachable))
            {
                return Fact.Unreachable;
            }

            var signature = (call.Function, arguments.Length);
            if (!call.DynamicRemote && functions.ContainsKey(signature)
                && call.Module is null)
            {
                // The invocation can only happen after every argument has evaluated successfully.
                // Keep these facts on the call edge so sibling evaluation order cannot affect them.
                for (int projection = 0; projection < arguments.Length; projection++)
                {
                    if (trackProjectionTypes && call.Arguments[projection] is Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Element,
                            Arguments: [_, Expr.Variable tuple]
                        } access && owner.ResolvesErlangBif(access))
                    {
                        // The sibling argument may appear on either side of element/2.
                        // Only the normal call edge has checked the projection.
                        for (int argument = 0; argument < arguments.Length; argument++)
                        {
                            if (call.Arguments[argument] is Expr.Variable forwardedTuple && forwardedTuple.Name == tuple.Name)
                            {
                                arguments[argument] = new Fact(Shape.NonList, ProjectedType: TupleTypeBits);
                            }
                        }
                    }
                    if (call.Arguments[projection] is not Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Function: AutoImportNames.Hd or AutoImportNames.Tl,
                            Arguments: [Expr.Variable projected]
                        } prior || !owner.ResolvesErlangBif(prior))
                    {
                        continue;
                    }

                    for (int argument = 0; argument < arguments.Length; argument++)
                    {
                        if (call.Arguments[argument] is Expr.Variable forwarded && forwarded.Name == projected.Name)
                        {
                            arguments[argument] = arguments[argument].Intersect(Shape.Cons);
                        }
                    }
                }

                AddCall(signature, arguments);
                if (!dependents.TryGetValue(signature, out var callers))
                {
                    callers = [];
                    dependents.Add(signature, callers);
                }

                callers.Add(current);

                return results.GetValueOrDefault(signature);
            }

            if (signature is (AutoImportNames.IolistSize, 1) && owner.ResolvesErlangBif(call))
            {
                // Repeated sublists can make the result larger than a
                // machine word. Only the integer kind is needed here.
                return Fact.UnboundedInteger;
            }

            // beam_call_types preserves the map shape on every normal
            // return of with/2 and without/2. Invalid arguments still fail.
            if (!call.DynamicRemote && call.Module == MapModuleNames.Module && arguments.Length == 2
                && call.Function is MapModuleNames.With or MapModuleNames.Without)
            {
                return new Fact(Shape.NonList, IsMap: true);
            }

            if (trackAlternatives && !call.DynamicRemote && signature is (AutoImportNames.AtomToList, 1)
                && (call.Module ?? owner.ResolveExternalModule(call.Function, 1)) == ErlangModuleNames.Module)
            {
                return new Fact(Shape.ProperList, Elements: (0, MaximumAtomCharacter));
            }

            // Successful conversion constrains the result only. Do not feed
            // this fact back into the input or into the mapped elements.
            if (includeListResults && !includeAtomDomains && !call.DynamicRemote && arguments.Length == 1
                && (IsProperListGeneratorCall(call)
                    || call.Function is AutoImportNames.TupleToList or AutoImportNames.BinaryToList
                        && (call.Module ?? owner.ResolveExternalModule(call.Function, 1)) == ErlangModuleNames.Module))
            {
                return new Fact(Shape.ProperList);
            }

            if (trackOutcomeRows && call is
                {
                    DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.ToList, Arguments.Count: 1
                })
            {
                return new Fact(Shape.ProperList);
            }

            if (trackConsBranches && call is { Module: ListModuleNames.Module, DynamicRemote: false })
            {
                if (IsProperListGeneratorCall(call))
                {
                    return new Fact(Shape.ProperList);
                }

                // beam_call_types:lists_fold_type_1 joins the callback result
                // with the seed only when the input can be empty. A constructed
                // cons alone does not prove that its tail is a proper list.
                if (call.Function is ListModuleNames.FoldLeft or ListModuleNames.FoldRight
                    && call.Arguments is [Expr.Fun { Clauses.Count: > 0 } callback, _, _]
                    && arguments is [_, var seed, var foldSource]
                    && callback.Clauses.All(row => row.Body is Expr.List { Items.Count: > 0 } or Expr.Literal { Value: Cons }))
                {
                    var returned = new Fact(Shape.Cons);

                    return foldSource.Possible == Shape.EmptyList ? seed
                        : (foldSource.Possible & ~Shape.Cons) == 0 ? returned : Join(seed, returned);
                }
            }

            if (trackProjectionTypes && !call.DynamicRemote && call.Module == ListModuleNames.Module
                && call.Function == ListModuleNames.Reverse && arguments is [var reversed])
            {
                // reverse/1 reaches its caller only on a proper list. Its result
                // preserves the empty/nonempty distinction and the element union.
                return reversed.Intersect(Shape.ProperList);
            }

            if (includeAtomDomains && includeListResults && !call.DynamicRemote && call.Module == ListModuleNames.Module)
            {
                // beam_call_types copy_list/3. Reverse preserves the element
                // domain on success. Dropwhile may leave an improper tail.
                if (trackPairSpines && call.Function == ListModuleNames.Append && arguments is [_, { IsProper: true }])
                {
                    return new Fact(Shape.ProperList);
                }
                if (call.Function == ListModuleNames.Reverse && arguments is [var source])
                {
                    return source.Intersect(Shape.ProperList);
                }
                if (call.Function == "dropwhile" && arguments.Length == 2)
                {
                    return new Fact(Shape.EmptyList | Shape.Cons);
                }
            }

            if (includeAtomDomains && !call.DynamicRemote && (!includeListResults || call.Module is null or ErlangModuleNames.Module)
                && owner.ResolvesErlangBif(call)
                && signature is (AutoImportNames.Exit or AutoImportNames.Throw, 1) or (AutoImportNames.Error, 1 or 2 or 3))
            {
                return Fact.Unreachable;
            }

            if (includeAtomDomains && owner.HasBooleanCallResult(call, functions.ContainsKey(signature)))
            {
                return BooleanSuccess;
            }

            if (!call.DynamicRemote && call.Module == ListModuleNames.Module
                && (arguments.Length == 1 && (call.Function == ListModuleNames.Flatten
                        || includeListResults && call.Function == ListModuleNames.Reverse)
                    || arguments.Length == 2 && (call.Function == ListModuleNames.Subtract
                        || includeListResults && call.Function is ListModuleNames.Map or ListModuleNames.Filter)))
            {
                // These list producers return a proper list on success. Errors
                // at their original call cannot enter a subsequent callee.
                return new Fact(Shape.ProperList);
            }

            if (call.DynamicRemote || call.Module is not (null or ErlangModuleNames.Module)
                || call.Function is not (AutoImportNames.Hd or AutoImportNames.Tl)
                || arguments is not [var input] || !owner.ResolvesErlangBif(call))
            {
                return Fact.Unknown;
            }

            Fact nonempty = input.Intersect(Shape.Cons);

            if (nonempty == Fact.Unreachable)
            {
                return Fact.Unreachable;
            }

            return call.Function == AutoImportNames.Tl ? ReadTail(nonempty) : ReadHead(nonempty);
        }

        private Fact[] ReadOperands(IReadOnlyList<Expr> operands, Dictionary<string, Fact> scope)
        {
            var values = new Fact[operands.Count];
            for (int index = 0; index < operands.Count; index++)
            {
                values[index] = Read(operands[index], scope);
                if (values[index] == Fact.Unreachable)
                {
                    break;
                }
            }

            return values;
        }

        private void ObserveUnknownCalls(Expr expression)
        {
            foreach (Expr.Call call in LocalFunctionEntries.Walk(expression).OfType<Expr.Call>())
            {
                if (!call.DynamicRemote && call.Module is null)
                {
                    AddCall((call.Function, call.Arguments.Count), UnknownArguments(call.Arguments.Count));
                }
            }
        }

        private static void RefineTaggedFields(
            Pattern parameter,
            Fact original,
            Expr? guard,
            Dictionary<string, Fact> scope
        )
        {
            // The successful match binds both names to the same immutable
            // product. An equality on a projection also refines its alias.
            var (product, carrier) = parameter switch
            {
                AliasPattern { Left: Pattern.Tuple left, Right: Pattern.Variable right } => (left, right.Name),
                AliasPattern { Left: Pattern.Variable left, Right: Pattern.Tuple right } => (right, left.Name),
                Pattern.Tuple direct => (direct, (string?)null),
                _ => (null, null)
            };
            if (product is not { Items: [Pattern.Literal { Value: Atom tag }, ..] })
            {
                return;
            }

            int arity = product.Items.Count;
            var fields = original.RecordAtoms is { } source && source.Matches(tag.Name, arity)
                ? source.Fields.ToArray()
                : new AtomDomain?[arity];
            for (int index = 1; index < arity; index++)
            {
                if (product.Items[index] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } field)
                {
                    continue;
                }

                // Require every guard alternative to constrain this same
                // variable to an atom. A partial match proves nothing.
                var keys = new List<Atom>();
                if (guard is not null && GeneralEmitter.ReadAtomGuardKeys(guard, field.Name, keys)
                    && keys.Count is > 0 and <= MaximumFiniteAtomSetSize)
                {
                    fields[index] = new AtomDomain(keys.Distinct().OrderBy(atom => atom.Name, StringComparer.Ordinal).ToArray());
                }

                if (fields[index] is { } domain)
                {
                    scope[field.Name] = new Fact(Shape.NonList, Atoms: domain);
                }
            }

            if (carrier is not null && carrier != VariableScopeNames.Wildcard)
            {
                scope[carrier] = new Fact(Shape.NonList, RecordAtoms: RecordAtomFields.Create(tag.Name, fields));
            }
        }

        private void RefineSuccessfulGuard(Expr guard, Dictionary<string, Fact> scope)
        {
            if (guard is Expr.Call
                {
                    Function: AutoImportNames.IsMap,
                    DynamicRemote: false,
                    Arguments: [Expr.Variable tested]
                } call && owner.ResolvesErlangBif(call))
            {
                RefineToMap(tested, scope);
            }
            else if (trackConsBranches && guard is Expr.Binary
            { Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual } equal)
            {
                // Nil has no distinct numerically equal representation.
                if (equal.Left is Expr.Variable left && IsNilExpression(equal.Right))
                {
                    scope[left.Name] = Fact.EmptyList;
                }
                else if (equal.Right is Expr.Variable right && IsNilExpression(equal.Left))
                {
                    scope[right.Name] = Fact.EmptyList;
                }
            }
            else if (trackPairSpines && guard is Expr.Binary
            {
                Operator: ErlangOperators.GreaterOrEqual or ErlangOperators.Greater,
                Left: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Length, Arguments: [Expr.Variable input] } length,
                Right: Expr.Literal { Value: Integer }
            } && owner.ResolvesErlangBif(length))
            {
                // A successful length/1 proves termination in [], even when
                // the bound does not prove a nonempty list.
                scope[input.Name] = scope.GetValueOrDefault(input.Name, Fact.Unknown).Intersect(Shape.ProperList);
            }
            else if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.And } conjunction)
            {
                RefineSuccessfulGuard(conjunction.Left, scope);
                RefineSuccessfulGuard(conjunction.Right, scope);
            }
        }

        private static bool MatchesMap(Pattern pattern) => pattern switch
        {
            MapPattern => true,
            AliasPattern alias => MatchesMap(alias.Left) || MatchesMap(alias.Right),
            _ => false
        };

        private static void RefineToMap(Expr.Variable value, Dictionary<string, Fact> scope)
        {
            if (scope.TryGetValue(value.Name, out Fact prior))
            {
                scope[value.Name] = prior with { IsMap = true };
            }
        }

        private static void Bind(Pattern pattern, Fact fact, Dictionary<string, Fact> scope)
        {
            if (MatchesMap(pattern) && fact != Fact.Unreachable)
            {
                fact = fact with { IsMap = true };
            }

            switch (pattern)
            {
                case Pattern.Variable variable when variable.Name != VariableScopeNames.Wildcard:
                    scope.TryAdd(variable.Name, fact);
                    break;
                case Pattern.List list:
                    foreach (var item in list.Items)
                    {
                        Bind(item, ReadHead(fact), scope);
                    }

                    if (list.Tail is { } tail)
                    {
                        Bind(tail, list.Items.Count == 0 ? fact : ReadTail(fact), scope);
                    }

                    break;
                case Pattern.Tuple tuple when fact.Rows is { } results:
                    for (int i = 0; i < tuple.Items.Count; i++)
                    {
                        Bind(tuple.Items[i], results.Field(tuple.Items.Count, i), scope);
                    }

                    break;
                case Pattern.Tuple { Items: [var first, var second] }:
                    Bind(
                        first,
                        (fact.ProperFields & ListMembers.First) != 0 ? new Fact(Shape.ProperList)
                            : (fact.Proof & IntegerProof.FirstOfPair) != 0
                            ? Fact.Unknown with { Proof = IntegerProof.PairMember } : Fact.Unknown,
                        scope
                    );
                    Bind(
                        second,
                        (fact.ProperFields & ListMembers.Second) != 0 ? new Fact(Shape.ProperList)
                            : (fact.Proof & IntegerProof.SecondOfPair) != 0
                            ? Fact.Unknown with { Proof = IntegerProof.PairMember } : Fact.Unknown,
                        scope
                    );
                    break;
                case BitPattern bits:
                    foreach (var segment in bits.Segments)
                    {
                        // A successful match binds an integer segment, regardless
                        // of signedness, endianness, size, or unit.
                        BitSegment specification = segment.Specification;
                        Fact captured = specification.Type == BitSegmentTypes.Integer
                            ? Fact.Unknown with { Proof = IntegerProof.BitCapture } : Fact.Unknown;
                        if (specification is { Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Signed: false }
                            && (specification.Size is null
                                || specification.Size is Expr.Literal { Value: Integer width }
                                    && width.Value == BitSyntaxDefaults.IntegerWidth))
                        {
                            // A successful unsigned octet extraction bounds the value
                            // regardless of the remainder of the input bitstring.
                            captured = new Fact(Shape.NonList, (0, byte.MaxValue), Proof: IntegerProof.BitCapture);
                        }

                        Bind(segment.Value, captured, scope);
                    }

                    break;
                case AliasPattern { Left: Pattern.Literal { Value: Integer leftInteger } } left:
                    Bind(left.Right, ReadLiteral(leftInteger), scope);
                    break;
                case AliasPattern { Right: Pattern.Literal { Value: Integer rightInteger } } right:
                    Bind(right.Left, ReadLiteral(rightInteger), scope);
                    break;
                case AliasPattern alias:
                    if (alias.Left is Pattern.Tuple { Items.Count: 2 } || alias.Right is Pattern.Tuple { Items.Count: 2 })
                    {
                        // On a successful match the whole alias is the checked
                        // pair, even when the incoming list head was unknown.
                        fact = fact with { IsTuplePair = true };
                    }

                    Bind(alias.Left, fact, scope);
                    Bind(alias.Right, fact, scope);
                    break;
                default:
                    foreach (string name in Semantics.Variables(pattern))
                    {
                        scope.TryAdd(name, Fact.Unknown);
                    }

                    break;
            }
        }

        private static Fact[] UnknownArguments(int count) => Enumerable.Repeat(Fact.Unknown, count).ToArray();

        private static Fact ReadLiteral(Term value, bool includeAtoms = false, bool includeElements = false)
        {
            switch (value)
            {
                case Atom atom when includeAtoms:
                    return new Fact(Shape.NonList, Atoms: new AtomDomain([atom]));
                case Nil:
                    return Fact.EmptyList;
                case Integer integer:
                    return new Fact(Shape.NonList, ReadSmallInteger(integer), ProvenInteger: true);
                case FloatTerm:
                    return new Fact(Shape.NonList, ProvenNumber: true);
                case TupleTerm { Items: [Atom tag, _] } when includeElements:
                    return new Fact(Shape.NonList, IsTuplePair: true, PairTags: new AtomDomain([tag]));
                case TupleTerm { Items.Count: 2 }:
                    return new Fact(Shape.NonList, IsTuplePair: true);
                case MapTerm:
                    return new Fact(Shape.NonList, IsMap: true);
                case Cons first:
                    if (includeElements)
                    {
                        var atomHeads = new HashSet<Atom>();
                        var pairHeads = new HashSet<Atom>();
                        Term remaining = first;
                        while (remaining is Cons item)
                        {
                            if (item.Head is Atom key && pairHeads.Count == 0)
                            {
                                atomHeads.Add(key);
                            }
                            else if (item.Head is TupleTerm { Items: [Atom pairTag, _] } && atomHeads.Count == 0)
                            {
                                pairHeads.Add(pairTag);
                            }
                            else
                            {
                                break;
                            }

                            if (atomHeads.Count + pairHeads.Count > MaximumFiniteAtomSetSize)
                            {
                                break;
                            }

                            remaining = item.Tail;
                        }
                        if (remaining is Nil && atomHeads.Count + pairHeads.Count <= MaximumFiniteAtomSetSize)
                        {
                            return new Fact(
                                Shape.ProperCons,
                                ElementAtoms: atomHeads.Count > 0 ? new AtomDomain(atomHeads.ToArray()) : null,
                                ElementTags: pairHeads.Count > 0 ? new AtomDomain(pairHeads.ToArray()) : null
                            );
                        }
                    }

                    Term tail = first.Tail;
                    var elements = ReadSmallInteger(first.Head);
                    for (; tail is Cons cell; tail = cell.Tail)
                    {
                        elements = JoinRange(elements, ReadSmallInteger(cell.Head));
                    }

                    return new Fact(tail is Nil ? Shape.ProperCons : Shape.ImproperCons, Elements: elements);
                default:
                    return new Fact(Shape.NonList);
            }
        }

        private static (long Lower, long Upper)? ReadSmallInteger(Term value) =>
            value is Integer integer && integer.Value >= long.MinValue && integer.Value <= long.MaxValue
                ? ((long)integer.Value, (long)integer.Value) : null;

        private Fact BuildCons(Fact head, Fact tail)
        {
            Shape proper = (tail.Possible & Shape.ProperList) != 0 ? Shape.ProperCons : Shape.Unreachable;
            Shape improper = (tail.Possible & (Shape.ImproperCons | Shape.NonList)) != 0
                ? Shape.ImproperCons : Shape.Unreachable;
            Shape possible = proper | improper;
            var elements = tail.MayContainCons ? JoinRange(head.Integer, tail.Elements) : head.Integer;

            if (trackProjectionTypes)
            {
                int projected = !tail.IsProper ? 0 : !tail.MayContainCons ? head.ProjectionType
                    : JoinProjectionTypes(head.ProjectionType, tail.ElementType);

                return possible == Shape.Unreachable ? Fact.Unreachable : new Fact(possible, ElementType: projected);
            }
            if (!includeAtomDomains || !includeListResults)
            {
                return possible == Shape.Unreachable ? Fact.Unreachable : new Fact(possible, Elements: elements);
            }

            var scalar = head.Possible == Shape.NonList ? head.Atoms : null;
            var atoms = tail.MayContainCons ? AtomDomain.Join(scalar, tail.ElementAtoms) : scalar;
            var tags = tail.MayContainCons ? AtomDomain.Join(head.PairTags, tail.ElementTags) : head.PairTags;

            return possible == Shape.Unreachable ? Fact.Unreachable
                : new Fact(
                    possible,
                    Elements: elements,
                    ElementAtoms: atoms,
                    ElementTags: tags,
                    IntegerElements: trackAlternatives && head.IsInteger && (!tail.MayContainCons || tail.IntegerElements),
                    ElementFields: !trackPairSpines || !tail.IsProper ? ListMembers.None
                        : tail.MayContainCons ? head.ProperFields & tail.ElementFields : head.ProperFields
                );
        }

        private static Fact ReadTail(Fact input)
        {
            Shape proper = (input.Possible & Shape.ProperCons) != 0 ? Shape.ProperList : Shape.Unreachable;
            Shape improper = (input.Possible & Shape.ImproperCons) != 0
                ? Shape.ImproperCons | Shape.NonList : Shape.Unreachable;
            Shape possible = proper | improper;

            return possible == Shape.Unreachable ? Fact.Unreachable
                : new Fact(
                    possible,
                    Elements: input.Elements,
                    ElementAtoms: input.ElementAtoms,
                    ElementTags: input.ElementTags,
                    IntegerElements: input.IntegerElements,
                    ElementFields: input.ElementFields,
                    ElementType: input.ElementType
                );
        }

        private static Fact ReadHead(Fact list) => list.MayContainCons
            ? list.ElementType != 0 ? new Fact(
                ((list.ElementType & ConsTypeBits) != 0 ? Shape.Cons : Shape.Unreachable)
                | ((list.ElementType & (ProperListTypeBits & ~ConsTypeBits)) != 0 ? Shape.EmptyList : Shape.Unreachable)
                | ((list.ElementType & ~ProperListTypeBits) != 0 ? Shape.NonList : Shape.Unreachable),
                ProjectedType: list.ElementType
            )
            : list.ElementFields != ListMembers.None ? new Fact(Shape.NonList, IsTuplePair: true, ProperFields: list.ElementFields)
            : list.Elements is { } elements ? new Fact(Shape.NonList, elements)
                : list.IntegerElements ? Fact.UnboundedInteger
                : list.ElementAtoms is { } atoms ? new Fact(Shape.NonList, Atoms: atoms)
                : list.ElementTags is { } tags ? new Fact(Shape.NonList, IsTuplePair: true, PairTags: tags) : Fact.Unknown
            : Fact.Unreachable;

        private static int JoinProjectionTypes(int left, int right) => left != 0 && right != 0 ? left | right : 0;

        private Fact Join(Fact left, Fact right)
        {
            if (left == Fact.Unreachable)
            {
                return right;
            }

            if (right == Fact.Unreachable)
            {
                return left;
            }

            var elements = (left.MayContainCons, right.MayContainCons) switch
            {
                (true, true) => JoinRange(left.Elements, right.Elements),
                (true, false) => left.Elements,
                (false, true) => right.Elements,
                _ => null
            };

            AtomDomain? JoinElements(AtomDomain? a, AtomDomain? b) => !left.MayContainCons ? b
                : !right.MayContainCons ? a : AtomDomain.Join(a, b);

            IntegerProof proof = (left.Proof & right.Proof) & PairProofs;
            if (left.HasIntegerKind && right.HasIntegerKind)
            {
                proof |= (left.Proof | right.Proof) & ScalarProofs;
            }

            return new Fact(
                left.Possible | right.Possible,
                JoinRange(left.Integer, right.Integer),
                elements,
                left.IsInteger && right.IsInteger,
                proof,
                left.IsTuplePair && right.IsTuplePair,
                left.IsNumber && right.IsNumber,
                left.IsMap && right.IsMap,
                trackAlternatives && (left.Possible & Shape.NonList) == 0 ? right.Atoms
                    : trackAlternatives && (right.Possible & Shape.NonList) == 0 ? left.Atoms
                    : AtomDomain.Join(left.Atoms, right.Atoms),
                RecordAtomFields.Join(left.RecordAtoms, right.RecordAtoms),
                AtomDomain.Join(left.PairTags, right.PairTags),
                JoinElements(left.ElementAtoms, right.ElementAtoms),
                JoinElements(left.ElementTags, right.ElementTags),
                (left.MayContainCons || right.MayContainCons)
                    && (!left.MayContainCons || left.IntegerElements)
                    && (!right.MayContainCons || right.IntegerElements),
                left.ProperFields & right.ProperFields,
                !left.MayContainCons ? right.ElementFields
                    : !right.MayContainCons ? left.ElementFields : left.ElementFields & right.ElementFields,
                trackProjectionTypes ? JoinProjectionTypes(left.ProjectionType, right.ProjectionType) : 0,
                !left.MayContainCons ? right.ElementType
                    : !right.MayContainCons ? left.ElementType : JoinProjectionTypes(left.ElementType, right.ElementType),
                trackOutcomeRows ? OutcomeRows.Join(left.Rows, right.Rows) : null
            );
        }

        private static (long Lower, long Upper)? JoinRange(
            (long Lower, long Upper)? left,
            (long Lower, long Upper)? right
        ) => left is { } a && right is { } b ? (Math.Min(a.Lower, b.Lower), Math.Max(a.Upper, b.Upper)) : null;
    }
}
