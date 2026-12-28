using Erlang.Compiler.Passes;
using P = Erlang.Compiler.Passes.PassPrimitives;
using N = DirectOtpNames;
using D = DirectOtpDiagnostics;
using X = DirectOtpDataNames;
using A = DirectOtpAssemblerNames;

internal sealed class DirectOtpSource(DirectOtpPlan.Input item, DirectOtpProfile profile = DirectOtpProfile.Standalone)
{
    internal DirectOtpPlan.Input Input => item;
    internal DirectOtpProfile Profile => profile;
    internal bool Linked => profile == DirectOtpProfile.Linked;
    internal bool Traversal => profile == DirectOtpProfile.Traversal || Control;
    internal bool Control => profile == DirectOtpProfile.Control || Service;
    internal bool Data => profile == DirectOtpProfile.Data;
    internal bool Compiler => profile == DirectOtpProfile.Compiler || Data;
    internal bool Library => profile == DirectOtpProfile.Library || Compiler;
    internal bool Manager => profile == DirectOtpProfile.Manager || Library;
    internal bool Server => profile == DirectOtpProfile.Server || Manager;
    internal bool Service => profile == DirectOtpProfile.Service || Server;
    internal HashSet<string> Inline { get; } = new(StringComparer.Ordinal);
    internal List<string> Notices { get; } = [];
    internal List<object[]> Functions { get; } = [];

    internal void Read(string root)
    {
        if (!item.Source.EndsWith('/' + item.Module + N.ErlangExtension, StringComparison.Ordinal)
            || !item.Image.EndsWith('/' + item.Module + N.ImageExtension, StringComparison.Ordinal))
            throw new InvalidDataException(D.Source + item.Module);
        // No disassembly or execution. The separate compatibility replay
        // checks the actual import and export tables of this pinned image.
        DirectOtpPlan.Read(root, item.Image, item.ImageSha256);
        string source = DirectOtpPlan.Read(root, item.Source, item.Sha256);
        foreach (string line in source.Split('\n').Take(32))
        {
            string text = line.TrimStart('%', ' ').TrimEnd();
            if (text.StartsWith(N.SourceCopyright, StringComparison.Ordinal))
                Notices.Add(text);
        }
        // OTP ships an evaluated, generated template. The corresponding
        // copyright belongs to lib/asn1/src/asn1rtt_ext.erl in the pinned tree.
        if (Library && item.Module == DirectOtpLibraryNames.AsnGenerator && item.Origin == DirectOtpLibraryNames.AsnReleasePath
            && item.Sha256 == DirectOtpLibraryNames.AsnSourceDigest)
            Notices.Add(DirectOtpLibraryNames.AsnNotice);
        else if (item.Module != N.OpcodeSource && (Notices.Count == 0 || !source.Contains(N.SourceLicense, StringComparison.Ordinal)))
            throw new InvalidDataException(D.License + item.Module);
        var includes = item.Headers.ToDictionary(header => (Path.GetFullPath(Path.Combine(root, header.IncludedFrom ?? item.Source)), header.Request));
        string path = Path.GetFullPath(Path.Combine(root, item.Source));
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal) { [item.Source] = path };

        (string Path, string Text)? Include(string from, string requested, bool library)
        {
            // No fallback to the machine environment or another module's includes.
            if (!includes.Remove((from, requested), out var file)
                || !resolved.TryGetValue(file.IncludedFrom ?? item.Source, out var parent) || from != parent
                || !file.Source.EndsWith(N.HeaderExtension, StringComparison.Ordinal))
                throw new InvalidDataException(D.Header + requested);

            string source = DirectOtpPlan.Read(root, file.Source, file.Sha256);
            string next = Path.GetFullPath(Path.Combine(root, file.Source));
            if (!resolved.TryAdd(file.Source, next) && (!Server || resolved[file.Source] != next))
                throw new InvalidDataException(D.Header + requested);

            return (next, source);
        }

        var parsed = BeamPassCompiler.AnalyzeSource(path, source, Include);
        if (includes.Count != 0)
            throw new InvalidDataException(D.Header + item.Module);
        if (parsed.Lint is not object[] { Length: 2 } lint || lint[0] is not N.Success)
            throw new InvalidDataException(D.Lint + item.Module + Environment.NewLine + P.Show(parsed.Lint));

        object forms = Pass_erl_internal.Run_add_predefined_functions_1(parsed.Forms);
        if (Traversal)
            forms = BeamPassCompiler.OnWorkerAsync(() => Pass_erl_expand_records.Run_module_2(forms, P.Empty)).GetAwaiter().GetResult();
        ReadForms(forms);
    }

    internal void ReadForms(object expanded)
    {
        bool declared = false;
        var exports = new HashSet<string>(StringComparer.Ordinal);
        foreach (object form in P.Each(expanded))
        {
            if (form is not object[] fields)
                throw new InvalidDataException(D.Module + item.Module);
            switch (fields)
            {
                case [N.Attribute, _, N.Module, string module] when module == item.Module && !declared:
                    declared = true;
                    break;
                case [N.Attribute, _, N.Definitions, var entries]:
                    foreach (object entry in P.Each(entries))
                    {
                        if (entry is not object[] { Length: 2 } pair || pair[0] is not string name || pair[1] is not long arity)
                            throw new InvalidDataException(D.Exports + item.Module);
                        if (name != N.Metadata && !exports.Add(DirectOtpEmitter.Mfa(name, arity)))
                            throw new InvalidDataException(D.Exports + item.Module);
                    }
                    break;
                case [N.Attribute, _, N.Compile, object[] inline] when Service && Inline.Count == 0
                    && inline is [DirectOtpServiceNames.Inline, var methods]
                    && P.Each(methods).ToArray() is [object[] read, object[] encode]
                    && read is [DirectOtpServiceNames.PrimaryLevel, 0L] && encode is [DirectOtpServiceNames.LevelCode, 1L]:
                    Inline.Add(DirectOtpServiceNames.PrimaryMfa);
                    Inline.Add(DirectOtpServiceNames.LevelMfa);
                    break;
                case [N.Attribute, _, N.Compile, object[] sharing] when Compiler && !Data && Inline.Count == 0
                    && DirectOtpSharingNames.Inline(sharing, item):
                    Inline.Add(DirectOtpSharingNames.Status);
                    break;
                case [N.Attribute, _, A.Dialyzer, object[] diagnostic] when Compiler && !Data
                    && diagnostic is [A.NoImproperLists, object[] operation] && operation is [A.Literal, 2L]
                    && item.Exports.Contains(A.LiteralEntry, StringComparer.Ordinal):
                case [N.Attribute, _, DirectOtpTraversalNames.Import, object[] xml] when Data
                    && xml is [X.XmlLibrary, var operations] && operations is P.Link
                    && P.Each(operations).All(value => value is object[] pair
                        && pair is [string member, long sizeOfMember] && sizeOfMember is >= 0 and <= byte.MaxValue
                        && X.Allowed(X.XmlLibrary + ":" + DirectOtpEmitter.Mfa(member, sizeOfMember))
                        && item.Imports.Contains(X.XmlLibrary + ":" + DirectOtpEmitter.Mfa(member, sizeOfMember))):
                case [N.Attribute, _, DirectOtpTraversalNames.Import, object[] import] when Traversal
                    && import is [DirectOtpTraversalNames.Lists, _]:
                case [N.Attribute, _, N.Compile, var options] when (Linked || Server)
                    && options is P.Link { Head: object[] warning } option && option.Tail == P.Empty
                    && warning is [N.SuppressUnsafe, object[] mfa]
                    && mfa is [N.Erlang, N.AtomFromList, 1L]:
                // Only the release's three warning flags, with no parse transform.
                case [N.Attribute, _, N.Compile, P.Link reports] when Data
                    && P.Each(reports).ToArray() is [X.Verbose, X.ReportWarnings, X.WarnUnusedVariables]:
                case [N.Attribute, _, N.Compile, DirectOtpLibraryNames.Inline] when Library:
                case [N.Attribute, _, N.Compile, object[] size] when Library && size is [DirectOtpLibraryNames.InlineSize, 128L]:
                case [N.Attribute, _, DirectOtpLibraryNames.Removed, _] when Library:
                case [N.Attribute, _, DirectOtpManagerNames.Deprecated or DirectOtpManagerNames.Opaque, _] when Manager:
                case [N.Attribute, _, string name, _] when N.MetadataAttribute(name):
                case [N.End, _]:
                    break;
                case [N.Function, _, N.Metadata, 0L or 1L, _]:
                    break;
                case [N.Function, _, string, long, _]:
                    Functions.Add(fields);
                    break;
                default:
                    throw DirectOtpInspection.Describe(new InvalidDataException(D.Unsupported + item.Module + Environment.NewLine + P.Show(form)), form);
            }
        }
        var functions = Functions.Select(f => DirectOtpEmitter.Mfa((string)f[2], (long)f[3])).ToArray();
        if (!Inline.IsSubsetOf(functions) || !declared || exports.Count == 0 || !exports.SetEquals(item.Exports)
            || item.Exports.Length != exports.Count || !exports.IsSubsetOf(functions)
            || functions.Length != functions.Distinct(StringComparer.Ordinal).Count()
            || !Linked && !Traversal && functions.Length != exports.Count)
            throw new InvalidDataException(D.Exports + item.Module);
    }
}
