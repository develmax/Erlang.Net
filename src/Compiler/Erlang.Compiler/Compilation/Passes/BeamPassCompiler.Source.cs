using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

internal sealed partial class BeamPassCompiler
{
    // compile:do_parse_module/2. epp owns macro expansion, conditional includes,
    // file forms, feature state and the scanner-to-parser boundary.
    private static (BeamModuleMetadata Metadata, bool MaybeEnabled) ReadSource(
        string path,
        string? source,
        BeamIncludeResolver? resolver,
        BeamReleaseBuildProfile profile
    )
    {
        var (files, options, parsed) = ParseSource(
            path,
            source,
            resolver,
            profile
        );
        object forms = parsed[1];
        foreach (object form in Each(forms))
        {
            if (form is object[] { Length: 2 } error && error[0] is PassError)
            {
                if (error[1] is object[] { Length: 3 } diagnostic)
                {
                    int offset = files.Offset(diagnostic[0]);
                    if (diagnostic[1] is PassErlScan && diagnostic[2] is PassStringConcat)
                    {
                        throw PassDiagnostics.AdjacentStrings(offset);
                    }

                    throw PassDiagnostics.ParseFailed(Show(error), offset);
                }

                throw PassDiagnostics.ParseFailed(Show(error));
            }
        }

        if (resolver?.DebugMap is { } debug)
            forms = debug.Instrument(forms, path, files.DebugFiles);
        object directives = Pass_compile.Run_compile_options_1(forms);
        object effective = Append(options, directives);
        if (!Truth(Pass_compile.Run_with_columns_1(effective)))
        {
            forms = Pass_compile.Run_strip_columns_1(forms);
        }

        object enabled = Pass_proplists.Run_get_value_3(PassFeatures, parsed[2], Empty);
        var executable = new Dictionary<Term, Term>();
        if (files.ExecutablePaths.Count != 0)
        {
            foreach (object form in Each(forms))
            {
                if (form is object[] { Length: 4 } attribute && attribute[0] is PassAttribute && attribute[2] is PassFile
                    && attribute[3] is object[] { Length: 2 } value
                    && files.ExecutablePaths.TryGetValue(Chars(value[0]), out string? file))
                {
                    object[] replacement = [attribute[0], attribute[1], attribute[2], new object[] { Text(file), value[1] }];
                    executable[ToTerm(attribute)] = ToTerm(replacement);
                }
            }
        }

        var metadata = BeamReleaseMetadataWriter.FromForms(profile, ToTerm(forms), executable);

        return (metadata, Each(enabled).Contains(CompilerOptionNames.MaybeExpressionFeature));
    }

    // Shared EPP boundary. Editor analysis stops before transforms and code generation.
    private static (PassSourceFiles Files, object Options, object[] Parsed) ParseSource(
        string path,
        string? source,
        BeamIncludeResolver? resolver,
        BeamReleaseBuildProfile profile
    )
    {
        var files = new PassSourceFiles(
            path,
            source,
            resolver,
            profile
        );
        Current!.Files = files;
        if (!string.IsNullOrEmpty(profile.WorkingDirectory) && profile.WorkingDirectory != ".")
        {
            Current.WorkingDirectory = profile.WorkingDirectory;
        }

        object options = ExpandOptions(profile);
        object initial = Pass_erl_features.Run_init_parse_state_2(
            options,
            new Closure(1, args => Pass_erl_scan.Run_f_reserved_word_1(args[0]))
        );
        if (initial is not object[] { Length: 2 } state || state[0] is not PassOk
            || state[1] is not object[] { Length: 2 } features)
        {
            throw PassDiagnostics.ParseFailed(Show(initial));
        }

        object name = Text(files.Argument);
        object directory = Pass_filename.Run_dirname_1(name);
        object paths = ListOn(Pass_compile.Run_inc_paths_1(options), [Text("."), directory]);
        object definitions = Pass_compile.Run_pre_defs_1(options);
        if (profile.PreprocessorDefinitions is { } extra)
        {
            var defined = Each(definitions).Select(item => item is object[] pair ? pair[0] : item).ToHashSet();
            definitions = Append(
                definitions,
                From(extra.Where(pair => !defined.Contains(pair.Key))
                .Select(pair => new object[] { pair.Key, ToValue(pair.Value) }))
            );
        }

        object start = Truth(Pass_compile.Run_with_columns_1(options)) ? new object[] { 1L, 1L } : 1L;
        object arguments = From([
            new object[] { PassIncludes, paths },
            new object[] { PassSourceName, Text(BeamReleaseMetadataWriter.SourceName(profile)) },
            new object[] { CompilerOptionNames.Deterministic, Bool(Each(options).Contains(CompilerOptionNames.Deterministic)) },
            new object[] { PassMacros, definitions },
            new object[] { PassDefaultEncoding, PassUtf8 },
            new object[] { PassLocation, start },
            new object[] { PassReservedWordFun, features[1] },
            new object[] { PassFeatures, features[0] },
            PassExtra
        ]);
        object result = Pass_epp.Run_parse_file_2(name, arguments);
        if (result is not object[] { Length: 3 } parsed || parsed[0] is not PassOk)
        {
            throw PassDiagnostics.ParseFailed(Show(result));
        }

        return (files, options, parsed);
    }

    internal static (object Forms, object Lint) AnalyzeSource(
        string path,
        string text,
        Func<string, string, bool, (string Path, string Text)?> include
    ) => OnWorkerAsync(() =>
    {
        var resolver = new BeamIncludeResolver(null, []) { Snapshot = include };
        var profile = DefaultProfile(path) with { RecordedCompileOptions = [] };
        var (_, options, parsed) = ParseSource(
            path,
            text,
            resolver,
            profile
        );
        object forms = parsed[1];
        object lint = Pass_erl_lint.Run_module_3(forms, Text(profile.SourcePath), options);

        return (forms, lint);
    }).GetAwaiter().GetResult();
}
