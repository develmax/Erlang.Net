namespace Erlang.Compiler;

internal static class BeamReleaseMetadataWriter
{
    internal static string? RecordedIncludeFile(BeamReleaseBuildProfile profile, string file, string? request)
    {
        string? recorded = request is null ? null : profile.RecordedIncludeFiles?.GetValueOrDefault(request);
        recorded ??= profile.RecordedIncludeFiles?.GetValueOrDefault(file);
        if (recorded is not null || request is null || profile.RecordedIncludeLibraryRoots is null)
        {
            return recorded;
        }

        int separator = request.IndexOf('/');
        if (separator <= 0 || separator == request.Length - 1
            || !profile.RecordedIncludeLibraryRoots.TryGetValue(request[..separator], out string? root))
        {
            return null;
        }

        return root.TrimEnd('/') + request[separator..];
    }

    internal static string SourceName(BeamReleaseBuildProfile profile) =>
        profile.RecordedSourceFile
        ?? (profile.RecordSourceFileInLineTable ? profile.SourcePath : Path.GetFileName(profile.SourcePath));

    internal static BeamModuleMetadata FromForms(
        BeamReleaseBuildProfile profile,
        Term abstractForms,
        IReadOnlyDictionary<Term, Term> executableFiles
    )
    {
        Term debugOption = Term.A(CompilerOptionNames.DebugInfo);
        Term[] includes = profile.IncludeDirectories.Select(path => (Term)Term.Tuple(Term.A(CompilerOptionNames.IncludeDirectory), Term.String(path))).ToArray();
        Term[] warnings = profile.WarningOptions.Select(option => (Term)Term.A(option)).ToArray();
        var debugOptions = new List<Term> { Term.Tuple(Term.A(CompilerOptionNames.WorkingDirectory), Term.String(profile.WorkingDirectory)) };
        debugOptions.AddRange(includes);
        debugOptions.Add(debugOption);
        int beforeInsertion = profile.WarningsBeforeInsertion ?? warnings.Length;
        debugOptions.AddRange(warnings.Take(beforeInsertion));
        if (profile.InsertedVersion is not null)
        {
            debugOptions.Add(InsertedAttribute(profile));
        }
        debugOptions.AddRange(warnings.Skip(beforeInsertion));

        byte[] compileInfo = WriteCompileInfo(profile);
        Term selectedDebugOptions = Cons.From(profile.RecordedDebugOptions ?? debugOptions);

        return new(
            [],
            null,
            compileInfo,
            null,
            abstractForms,
            profile.EmitAbstractCode ? selectedDebugOptions : null,
            executableFiles.Count == 0 ? null : executableFiles
        );
    }

    private static Term DebugTerm(Term forms, Term options) => Term.Tuple(
        Term.A(CompilerOptionNames.DebugInfoVersion),
        Term.A(CompilerOptionNames.AbstractCode),
        Term.Tuple(forms, options)
    );

    internal static BeamModuleMetadata WithTransformedForms(
        BeamModuleMetadata metadata,
        Term forms,
        Term options,
        bool deterministic
    )
    {
        return metadata with
        {
            DebugInfo = BeamOtpEtfCompression.Encode(DebugTerm(forms, options), debugInfo: true, deterministic: deterministic),
            AbstractForms = forms,
            TransformedDebugOptions = null
        };
    }

    internal static BeamModuleMetadata BuildAssembly(
        IReadOnlyList<ModuleAttribute> attributes,
        BeamReleaseBuildProfile profile,
        Term? companion
    )
    {
        var options = ReadCompileOptions(profile);
        Term fromAssembly = Term.A(CompilerOptionNames.FromAssembly);
        if (companion is null)
        {
            var effectiveOptions = options.Where(option => !option.Equals(fromAssembly)).ToArray();
            var payload = Term.Tuple(
                Term.A(CompilerOptionNames.DebugInfoVersion),
                Term.A(CompilerOptionNames.AbstractCode),
                Term.Tuple(Nil.Value, Cons.From(effectiveOptions))
            );

            return new(
                attributes,
                null,
                CompileInfo(profile, [.. effectiveOptions, fromAssembly]),
                BeamOtpEtfCompression.Encode(payload, debugInfo: true)
            );
        }

        // The abstract companion keeps its original annotations and docs.
        var debug = DebugTerm(companion, Cons.From(options));
        byte[] payloadForCompanion = ExternalTermFormat.Encode(debug, new EtfEncodingOptions
        {
            MaximumNestingDepth = EtfResourceLimits.CompilerDebugNestingDepth
        });

        return new(
            attributes,
            null,
            CompileInfo(profile, options),
            payloadForCompanion
        );
    }

    private static Term InsertedAttribute(BeamReleaseBuildProfile profile) =>
        Term.Tuple(
            Term.A(CompilerOptionNames.Attribute),
            Term.A(CompilerOptionNames.Insert),
            Term.A(profile.InsertedAttributeName),
            Term.String(profile.InsertedVersion!)
        );

    private static byte[] WriteCompileInfo(BeamReleaseBuildProfile profile) => CompileInfo(profile, ReadCompileOptions(profile));

    internal static IReadOnlyList<Term> ReadCompileOptions(BeamReleaseBuildProfile profile)
    {
        if (profile.RecordedCompileOptions is { } recorded)
        {
            return recorded;
        }

        var options = new List<Term> { Term.A(CompilerOptionNames.DebugInfo) };
        if (profile.RecordedDefinitions is not null)
        {
            options.AddRange(profile.RecordedDefinitions.Select(entry => Term.Tuple(Term.A(CompilerOptionNames.Definition), Term.A(entry.Key), entry.Value)));
        }

        options.AddRange(profile.IncludeDirectories.Select(path => Term.Tuple(Term.A(CompilerOptionNames.IncludeDirectory), Term.String(path))));
        int beforeInsertion = profile.WarningsBeforeInsertion ?? profile.WarningOptions.Count;
        options.AddRange(profile.WarningOptions.Take(beforeInsertion).Select(option => Term.A(option)));
        if (profile.InsertedVersion is not null)
        {
            options.Add(Term.Tuple(Term.A(CompilerOptionNames.ParseTransform), Term.A(CompilerOptionNames.PreAttributes)));
            options.Add(InsertedAttribute(profile));
        }

        options.AddRange(profile.WarningOptions.Skip(beforeInsertion).Select(option => Term.A(option)));

        return options;
    }

    private static byte[] CompileInfo(BeamReleaseBuildProfile profile, IReadOnlyList<Term> options) =>
        ExternalTermFormat.Encode(Cons.From([
            Term.Tuple(Term.A(CompilerOptionNames.Version), Term.String(profile.CompilerVersion)),
            Term.Tuple(Term.A(CompilerOptionNames.Options), Cons.From(options)),
            Term.Tuple(Term.A(CompilerOptionNames.Source), Term.String(profile.SourcePath))
        ]));
}
