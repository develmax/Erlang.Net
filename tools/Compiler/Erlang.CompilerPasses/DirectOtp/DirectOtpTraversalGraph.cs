using P = Erlang.Compiler.Passes.PassPrimitives;
using D = DirectOtpDiagnostics;
using N = DirectOtpNames;
using T = DirectOtpTraversalNames;
using C = DirectOtpControlNames;
using S = DirectOtpServiceNames;
using R = DirectOtpServerNames;
using M = DirectOtpManagerNames;
using L = DirectOtpLibraryNames;
using static DirectOtpClause;

internal sealed partial class DirectOtpTraversalGraph
{
    private readonly Dictionary<string, object[]> functions;
    private readonly HashSet<string> exports;
    private readonly HashSet<string> imports;

    internal DirectOtpTraversalGraph(DirectOtpSource source)
    {
        Module = source.Input.Module;
        Control = source.Control;
        Server = source.Server;
        Manager = source.Manager;
        Library = source.Library;
        Compiler = source.Compiler;
        Data = source.Data;
        Service = source.Service;
        inline = source.Inline;
        RelativeLocation = source.Input.StackFile?.Contains('/') == true;
        callbackIdentity = source.Input.CallbackFingerprint;
        sites = source.Input.Callbacks ?? [];
        functions = source.Functions.ToDictionary(body => DirectOtpEmitter.Mfa((string)body[2], (long)body[3]), StringComparer.Ordinal);
        exports = source.Input.Exports.ToHashSet(StringComparer.Ordinal);
        folded = source.Input.Folded ?? [];
        lookup = source.Input.ExpandedLookup;
        if (source.Input.Folded is not null && (!Library || folded.Length == 0
            || !folded.SequenceEqual(folded.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            || folded.Any(key => exports.Contains(key) || !functions.ContainsKey(key) || inline.Contains(key))))
            throw new InvalidDataException(D.Pin);
        imports = source.Input.Imports.Where(call => !call.StartsWith(N.MetadataCall, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
    }

    internal string Module { get; }
    internal bool Control { get; }
    internal bool Server { get; }
    internal bool Manager { get; }
    internal bool Library { get; }
    internal bool Compiler { get; }
    internal bool Data { get; }
    internal bool Service { get; }
    internal bool RelativeLocation { get; }
    private readonly ISet<string> inline;

    internal bool Export(string name, int arity) => exports.Contains(DirectOtpEmitter.Mfa(name, arity));

    internal bool Inline(string name, int arity) => inline.Contains(DirectOtpEmitter.Mfa(name, arity));

    internal bool ReversedBounds { get; set; }
    private readonly SortedSet<string> entries = new(StringComparer.Ordinal);
    internal bool CatchesThrow { get; set; }
    internal HashSet<string> CaughtLocals { get; } = new(StringComparer.Ordinal);

    internal string Local(string name, int arity)
    {
        string key = DirectOtpEmitter.Mfa(name, arity);
        if (!functions.ContainsKey(key))
            throw new InvalidDataException(D.Unsupported + key);

        return Module + ":" + key;
    }

    internal string External(string owner, string name, int arity)
    {
        string key = owner + ":" + DirectOtpEmitter.Mfa(name, arity);
        if (Data && Module == DirectOtpXmlNames.Module && key == DirectOtpCompilerNames.HeadCall)
            return key;
        if (Data && (DirectOtpDataNames.Allowed(key) || DirectOtpXmlNames.Allowed(Module, key)) && imports.Contains(key))
            return key;
        if (Compiler && !Data && Module == DirectOtpUtilityNames.Environment && key == DirectOtpUtilityNames.TruncateCall)
            return key;
        if (Compiler && !Data && DirectOtpUtilityNames.Allowed(Module, key) && imports.Contains(key))
            return key;
        if (Compiler && !Data && Module == DirectOtpCallTypeNames.Module
            && DirectOtpCallTypeNames.Allowed(key) && imports.Contains(key))
            return key;
        if (Compiler && !Data && Module == DirectOtpSsaNames.Module
            && (key == DirectOtpSsaNames.MapPut || key == DirectOtpSsaNames.Apply && imports.Contains(key)))
            return key;
        if (Compiler && !Data && DirectOtpSharingNames.Allowed(key) && imports.Contains(key))
            return key;
        if (Compiler && !Data && DirectOtpAssemblerNames.Allowed(key) && imports.Contains(key))
            return key;
        if (Compiler && DirectOtpCompilerNames.Allowed(key) && imports.Contains(key))
            return key;
        if (Library && (L.Optimized(key) || imports.Contains(key) && (L.Allowed(key) || owner == Module && Export(name, arity))))
            return key;
        if (Manager && (M.Optimized(key) || imports.Contains(key) && M.Allowed(key)))
            return key;
        if (Server && (R.Optimized(key) || imports.Contains(key) && R.Allowed(key)))
            return key;
        if (Service && (key == S.SetElement || imports.Contains(key) && S.Allowed(key)))
            return key;
        if (Control && key is C.ThrowCall or T.ErrorCall)
            return key;
        if (Control && imports.Contains(key) && key is C.LookupCall or C.AtomListCall or C.StartLinkCall)
            return key;
        if (!imports.Contains(key) || (owner, name, arity) is not
            ((T.Lists, T.Reverse, 1 or 2) or (T.Lists, N.Map, 2) or (N.Erlang, T.Exit, 1)))
            throw new InvalidDataException(D.Unsupported + key);

        return key;
    }

    internal void Callbacks(string key, object[] arguments, ISet<string> dynamicCalls)
    {
        if (Data && key is DirectOtpDataNames.AllItems or DirectOtpDataNames.FlatMap or DirectOtpDataNames.VariableMap
            && arguments is [object[] unary, _] && unary is [N.Variable, _, string callbackSlot])
        {
            dynamicCalls.Add(DirectOtpEmitter.Mfa(callbackSlot, 1));

            return;
        }
        if (Compiler && key is DirectOtpCompilerNames.MapFold or DirectOtpCompilerNames.ListFold or DirectOtpCompilerNames.MapListFold
            && arguments is [object[] callback, _, _] && callback is [N.Variable, _, string slot])
        {
            dynamicCalls.Add(DirectOtpEmitter.Mfa(slot, key == DirectOtpCompilerNames.MapFold ? 3 : 2));

            return;
        }
        if (Server && key is R.AnonymousSupervisor or R.StartServer)
        {
            object[]? targetModule = arguments[key == R.StartServer ? 1 : 0] as object[];
            string[] required = key == R.StartServer
                ? [N.Init, R.ServerCall, R.ServerCast, S.HandlerInfo, S.HandlerTermination] : [N.Init];
            if (targetModule is not [N.Literal, _, string owner] || owner != Module || !required.All(exports.Contains))
                throw new InvalidDataException(D.Unsupported + key);
            foreach (string method in required)
                entries.Add(Module + ":" + method);

            return;
        }
        if (!Service || key is not (S.StartSupervisor or S.InstallHandler))
            return;
        if (arguments is not [_, object[] target, _])
            throw new InvalidDataException(D.Unsupported + key);
        string[] functions = key == S.StartSupervisor
            ? [N.Init]
            : [N.Init, S.HandlerEvents, S.HandlerCalls, S.HandlerInfo, S.HandlerTermination];
        if (target is [N.Literal, _, string name] && name == Module && functions.All(exports.Contains))
        {
            foreach (string function in functions)
                entries.Add(Module + ":" + function);
        }
        else if (key == S.InstallHandler && target is [N.Variable, _, string variable])
        {
            foreach (string function in functions)
                dynamicCalls.Add(variable + ":" + function);
        }
        else
        {
            throw new InvalidDataException(D.Unsupported + key);
        }
    }

    // A private wrapper that adds an empty accumulator is folded into its
    // caller in the release image. Preserve the location of the forwarded call.
    internal int CallLine(string name, int arity, int line)
    {
        string key = DirectOtpEmitter.Mfa(name, arity);
        if (exports.Contains(key) || P.Each(functions[key][4]).ToArray() is not [object[] clause]
            || P.Each(clause[3]).Any() || P.Each(clause[4]).ToArray() is not [object[] call]
            || call is not [N.Call, var position, object[] target, var args]
            || target is not [N.Literal, _, string local] || local != name)
            return line;
        object[] parameters = P.Each(clause[2]).ToArray();
        object[] values = P.Each(args).ToArray();
        if (values.Length != parameters.Length + 1 || values[^1] is not object[] tail || tail is not [N.EmptyList, _])
            return line;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i] is not object[] p || p is not [N.Variable, _, string parameter]
                || values[i] is not object[] v || v is not [N.Variable, _, string variable] || variable != parameter)
                return line;
        }

        return SourceLine(position);
    }

    // A three-clause boolean predicate becomes is_boolean/1 in release code.
    private static bool BooleanPredicate(object[] function)
    {
        static bool Match(object clause, string value, string? argument)
        {
            if (clause is not object[] row || P.Each(row[3]).Any()
                || P.Each(row[2]).ToArray() is not [object[] arg]
                || P.Each(row[4]).ToArray() is not [object[] result]
                || result is not [N.Literal, _, string actual] || value != actual)
                return false;

            return argument is null
                ? arg is [N.Variable, _, N.Ignored]
                : arg is [N.Literal, _, string name] && name == argument;
        }

        return P.Each(function[4]).ToArray() is [var first, var second, var last]
            && ((Match(first, C.True, C.True) && Match(second, C.True, C.False))
                || (Match(first, C.True, C.False) && Match(second, C.True, C.True)))
            && Match(last, C.False, null);
    }

    internal DirectOtpGraph.Closure Validate(DirectOtpEmitter.Function[] graph)
    {
        if (lookup is not null && lookupSites != 1)
            throw new InvalidDataException(D.Pin);
        var map = graph.ToDictionary(function => function.Mfa, StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        string prefix = Module + ":";

        void Visit(string key)
        {
            if (visited.Contains(key) || Library && visiting.Contains(key))
                return;
            if (!visiting.Add(key))
                throw new InvalidDataException(D.Unsupported + key);
            foreach (string call in map[key].SourceCalls)
            {
                string target = call switch
                {
                    S.SourceMapGet => S.PrimitiveMapGet,
                    DirectOtpAssemblerNames.SourceMapSize => DirectOtpCompilerNames.MapSizeCall,
                    R.SourceIsKey => R.PrimitiveIsKey,
                    R.SendCall => R.SendTarget,
                    _ => call
                };
                if (Service && map[key].RegistryCalls.Contains(target, StringComparer.Ordinal))
                {
                    if (target != S.SetElement && !(Server && R.Optimized(target))
                        && !(Manager && M.Optimized(target)) && !(Library && L.Optimized(target))
                        && !(Module == DirectOtpSsaNames.Module && target == DirectOtpSsaNames.MapPut)
                        && !(Module == DirectOtpUtilityNames.Environment && target == DirectOtpUtilityNames.TruncateCall)
                        && !(Module == DirectOtpCallTypeNames.Module && target == C.BooleanCall)
                        && !(Module == DirectOtpXmlNames.Module && target == DirectOtpCompilerNames.HeadCall)
                        && !(Compiler && DirectOtpCompilerNames.Comparison(target)) || imports.Contains(target))
                        used.Add(target);
                }
                else if (call.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string child = call[prefix.Length..];
                    if (child != key)
                        Visit(child);
                }
                else if (Module == DirectOtpCallTypeNames.Module && call is DirectOtpDataNames.IntegerRange or L.LengthCall
                    || Module == DirectOtpSsaNames.Module && call == R.PrimitiveIsKey
                    || Compiler && !Data && call is DirectOtpAssemblerNames.ElementCall or DirectOtpAssemblerNames.AndCall
                    || Compiler && DirectOtpCompilerNames.Intrinsic(call) || Control && C.Intrinsic(call)
                    || Service && S.Intrinsic(call) || Server && R.Intrinsic(call)
                    || Manager && call == T.ExactComparison || Library && call is L.FloatGuardCall or L.AbsoluteCall or L.ShiftCall or L.AndCall or L.AddCall or L.NotCall)
                {
                    if (imports.Contains(call))
                        used.Add(call);
                }
                else if (call is not (T.Comparison or T.ExactComparison))
                {
                    used.Add(call);
                }
            }
            visiting.Remove(key);
            visited.Add(key);
        }

        foreach (string entry in exports)
            Visit(entry);
        if (Service && ReversedBounds && imports.Contains(C.AtLeastCall))
            used.Add(C.AtLeastCall);
        // OTP can turn a throw in a private worker reached from catch into
        // raise(throw, Reason, []) because its caller discards the stack.
        bool caughtWorker = Manager && CaughtLocals.Any(target => !exports.Contains(target)
            && map[target].SourceCalls.Contains(C.ThrowCall, StringComparer.Ordinal));
        if (Control && imports.Contains(C.RaiseCall) && (CatchesThrow || caughtWorker))
            used.Add(C.RaiseCall);
        if (Control && imports.Contains(C.BooleanCall) && functions.Values.Any(BooleanPredicate))
            used.Add(C.BooleanCall);
        if (Data)
            DataImports(used);
        if (!used.SetEquals(imports))
            throw new InvalidDataException(D.CallMismatch(Module, imports.Except(used), used.Except(imports)));
        if (visited.Count != map.Count || issued.Count != sites.Length || expansions.Count != 0
            || (Callback is null && !NamedCallback && issued.Count == 0) != (callbackIdentity is null))
            throw new InvalidDataException(D.Exports + Module);
        string[] targets = graph.SelectMany(function => function.RegistryCalls)
            .Select(call => call.Split(':')[0]).Where(name => name != Module)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        var declarations = inline.Concat(folded).Concat(sites.Select(site => site.ExpandedFrom).OfType<string>())
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        return new DirectOtpGraph.Closure(
            targets,
            entries.ToArray(),
            graph.Where(function => !exports.Contains(function.Mfa)).ToArray(),
            declarations.Length == 0 ? null : declarations
        );
    }
}
