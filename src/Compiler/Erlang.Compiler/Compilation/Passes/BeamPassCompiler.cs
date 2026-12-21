using static Erlang.Compiler.Passes.PassPrimitives;

namespace Erlang.Compiler.Passes;

/// <summary>
/// The C# pipeline for source, transformed forms, and BEAM assembly. The generated methods
/// implement the pass bodies. The ordering and option gates follow OTP-29.1.1 compile.erl.
/// </summary>
internal sealed partial class BeamPassCompiler
{
    private const string PassAttribute = "attribute";
    private const string PassEof = "eof";
    private const string PassFile = "file";
    private const string PassOk = "ok";
    private const string PassWarning = "warning";
    private const string PassError = "error";
    private const string PassUtf8 = "utf8";
    private const string PassModule = "module";
    private const string PassLabels = "labels";
    private const string PassLabel = "label";
    private const string PassFunction = "function";
    private const string ExportsAttribute = "exports";
    private const string PassAttributes = "attributes";
    private const string PassLists = "lists";
    private const string PassFlatten = "flatten";
    private const string PassErlLint = "erl_lint";
    private const string PassErlScan = "erl_scan";
    private const string PassBadOnLoadArity = "bad_on_load_arity";
    private const string PassUndefinedOnLoad = "undefined_on_load";
    private const string PassMultipleOnLoads = "multiple_on_loads";
    private const string PassStringConcat = "string_concat";
    private const string PassLocation = "location";
    private const string PassSourceName = "source_name";
    private const string PassReservedWordFun = "reserved_word_fun";
    private const string PassFeatures = "features";
    private const string PassExtra = "extra";
    private const string PassMacros = "macros";
    private const string PassIncludes = "includes";
    private const string PassDefaultEncoding = "default_encoding";

    // Recursive SSA walks (including mutually recursive functions and tail modulo
    // cons) need more stack than the default Windows worker thread provides.
    internal const int CompilerStackBytes = 64 * 1024 * 1024;
    // The host and each selected runtime have distinct atom identities. Publish
    // the entire boot sequence before any compiler worker scans its first form.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AtomNameTable, Lazy<bool>> BootTables = new();

    private static bool LoadBootAtoms(AtomNameTable table)
    {
        foreach (string name in PassBootAtoms.Names)
        {
            table.Observe(name);
        }

        return true;
    }

    // Used only by the pass generator. Decode the C# build's literal pool in
    // isolation, then replay its atoms after the module's AtU8 entries.
    internal static IEnumerable<string> ModuleAtomNames(byte[] image)
    {
        var table = new AtomNameTable(AtomTableLimits.MaximumNames, static () => throw new ErlangException(ErlangErrorReasons.SystemLimit));
        int first = table.Count;
        BeamStructure module;
        using (new AtomNameScope(table))
        {
            module = BeamLinkedCodeReader.ReadUnbound(image).Structure;
        }

        foreach (string? name in module.Atoms.Skip(1))
        {
            yield return name!;
        }
        for (int index = first; index < table.Count; index++)
        {
            if (table.TryNameAt(index, out string name))
            {
                yield return name;
            }
        }
    }

    private object options;
    private object code;

    private BeamPassCompiler(object forms, object compilerOptions)
    {
        code = forms;
        options = compilerOptions;
    }

    private static BeamReleaseBuildProfile DefaultProfile(string sourcePath) =>
        new BeamReleaseBuildProfile(
            BeamEmissionFormat.CompilerVersion,
            Path.GetFileName(sourcePath),
            ".",
            [],
            [],
            RecordedCompileOptions: [Term.A(CompilerOptionNames.Deterministic)],
            EmitAbstractCode: false
        );

    internal static byte[] Compile(
        string sourcePath,
        string? source,
        BeamIncludeResolver? resolver,
        BeamReleaseBuildProfile? buildProfile
    ) => OnWorker(() =>
    {
        // The default source API implements deterministic output without abstract debug code.
        var profile = buildProfile ?? DefaultProfile(sourcePath);
        var (metadata, maybeEnabled) = ReadSource(
            sourcePath,
            source,
            resolver,
            profile
        );
        if (buildProfile is null)
        {
            metadata = metadata with { CompileInfo = null };
        }

        return CompileForms(
            metadata,
            profile,
            maybeEnabled,
            source is null,
            null,
            null
        );
    });

    internal static Task<byte[]> CompileHosted(
        string sourcePath,
        BeamIncludeResolver resolver,
        BeamReleaseBuildProfile? buildProfile,
        string? singleTransform,
        Func<string, Term, Term, Task<Term>?> invoke,
        CancellationToken cancellation
    ) => OnWorkerAsync(() =>
    {
        cancellation.ThrowIfCancellationRequested();
        var profile = buildProfile ?? DefaultProfile(sourcePath);
        var (metadata, maybeEnabled) = ReadSource(
            sourcePath,
            null,
            resolver,
            profile
        );
        if (buildProfile is null)
        {
            metadata = metadata with { CompileInfo = null };
        }
        cancellation.ThrowIfCancellationRequested();

        return CompileForms(
            metadata,
            profile,
            maybeEnabled,
            true,
            singleTransform,
            invoke
        );
    });

    private static byte[] CompileForms(
        BeamModuleMetadata metadata,
        BeamReleaseBuildProfile profile,
        bool maybeEnabled,
        bool fileBuild,
        string? singleTransform,
        Func<string, Term, Term, Task<Term>?>? invoke
    )
    {
        var forms = metadata.AbstractForms ?? throw new NotSupportedException(PassDiagnostics.MissingForms);
        var pipeline = new BeamPassCompiler(ToValue(forms), ExpandOptions(profile));
        pipeline.Transform(singleTransform, invoke);
        pipeline.Lint(profile, invoke is not null);
        metadata = pipeline.SaveForms(metadata, profile);
        pipeline.Directives(metadata);
        pipeline.LowerToCore();
        pipeline.OptimizeCore();
        pipeline.OptimizeSsa();
        pipeline.AssembleInstructions();

        // save_binary checks the intended output name for file builds.
        if (fileBuild && !pipeline.Has(CompilerOptionNames.NoErrorModuleMismatch)
            && pipeline.code is object[] { Length: > 0 } assembly && assembly[0] is string module
            && module != Path.GetFileNameWithoutExtension(profile.SourcePath))
        {
            throw new NotSupportedException(BeamEmissionFormat.ModuleFileMismatch);
        }

        return pipeline.Write(maybeEnabled, metadata, profile.CompilerVersion);
    }

    private void Lint(BeamReleaseBuildProfile profile, bool transformed)
    {
        // compile:standard_passes always lints source after transformations.
        // Only the separate non-verified abstract-form API accepts no_lint.
        object check;
        try
        {
            check = Pass_erl_lint.Run_module_3(code, Text(profile.SourcePath), options);
        }
        catch (Fault error)
        {
            // compile:run_sub_passes/2 and the compiler driver report a
            // failed lint pass for malformed options (e.g. improper lists).
            throw PassDiagnostics.LintCrash(Show(error.Reason));
        }

        if (check is not object[] { Length: 2 } result || result[0] is not PassOk)
        {
            string detail = Show(check, 14);
            if (transformed)
            {
                throw new NotSupportedException(PassDiagnostics.TransformFailed(detail));
            }

            if (check is object[] { Length: 3 } failure && failure[0] is PassError
                && failure[1] is Link { Head: object[] { Length: 2 } file }
                && file[1] is Link { Head: object[] { Length: 3 } diagnostic })
            {
                string diagnosticCode = diagnostic[1] is PassErlLint
                    && (diagnostic[2] is PassMultipleOnLoads
                        || diagnostic[2] is object[] { Length: 2 } reason && reason[0] is PassUndefinedOnLoad or PassBadOnLoadArity)
                    ? CompilerDiagnosticCodes.FunctionDefinition
                    : CompilerDiagnosticCodes.Syntax;
                int offset = Current?.Files?.Offset(diagnostic[0]) ?? 0;

                throw PassDiagnostics.LintFailed(detail, offset, diagnosticCode);
            }

            throw PassDiagnostics.LintFailed(detail);
        }
    }

    private static byte[] OnWorker(Func<byte[]> compile) => OnWorkerAsync(compile).GetAwaiter().GetResult();

    internal static Task<T> OnWorkerAsync<T>(Func<T> compile)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        void CompileOnWorker()
        {
            Current = new Session();
            try
            {
                T result;
                try
                {
                    _ = BootTables.GetValue(AtomNameRegistry.Current, static table => new Lazy<bool>(() => LoadBootAtoms(table))).Value;
                    result = compile();
                }
                finally
                {
                    JoinChildren(Current);
                    Current = null;
                }

                completion.SetResult(result);
            }
            catch (OperationCanceledException cancellation)
            {
                completion.SetCanceled(cancellation.CancellationToken);
            }
            catch (Exception error)
            {
                completion.SetException(error);
            }
        }

        var worker = new Thread(CompileOnWorker, CompilerStackBytes) { IsBackground = true };
        worker.Start();

        return completion.Task;
    }

    private static object ExpandOptions(BeamReleaseBuildProfile profile)
    {
        // compile:forms/2 adds binary when entering the driver. The release
        // options themselves are preserved separately in CInf and Dbgi.
        var arguments = Cons.From([
            Term.A(CompilerOptionNames.Binary),
            .. BeamReleaseMetadataWriter.ReadCompileOptions(profile),
            Term.Tuple(Term.A(CompilerOptionNames.Source), Term.String(profile.SourcePath)),
            Term.A(CompilerOptionNames.Binary),
            Term.A(CompilerOptionNames.NoSpawnCompilerProcess),
            Term.A(CompilerOptionNames.ReturnErrors),
            Term.A(CompilerOptionNames.ReturnWarnings)
        ]);

        return Pass_compile.Run_expand_opts_1(ToValue(arguments));
    }

    // compile:transform_module and foldl_transform. The compiler generator
    // discovers parse_transform/2 exports in the complete pinned input set.
    private void Transform(string? singleTransform, Func<string, Term, Term, Task<Term>?>? invoke)
    {
        object directives = Pass_compile.Run_compile_options_1(code);
        object transforms = Pass_compile.Run_transforms_1(Append(options, directives));
        if (singleTransform is not null && !Same(transforms, From([singleTransform])))
        {
            throw new NotSupportedException(BeamSourcePassDiagnostics.OneTransform);
        }

        if (transforms == Empty)
        {
            return;
        }

        code = Pass_compile.Run_clean_parse_transforms_1(code);
        bool linesOnly = !Truth(Pass_compile.Run_with_columns_1(options));
        foreach (object transform in Each(transforms))
        {
            if (transform is not string name)
            {
                throw PassDiagnostics.UnsupportedTransform(Show(transform));
            }

            if (linesOnly)
            {
                code = Pass_compile.Run_strip_columns_1(code);
            }

            // A selected provider can transform forms, never return an image.
            // Compile on this worker after the external Erlang process replies.
            Task<Term>? external = invoke?.Invoke(name, ToTerm(code), ToTerm(options));
            object result;
            if (external is not null)
            {
                result = ToValue(external.GetAwaiter().GetResult());
            }
            else if (PassExports.IsExported(name, CompilerOptionNames.ParseTransform, 2))
            {
                try
                {
                    if (PassExports.IsExported(name, CompilerOptionNames.ParseTransformInfo, 0))
                    {
                        object info = PassExports.Call(name, CompilerOptionNames.ParseTransformInfo, []);
                        if (WantsLines(info) && !linesOnly)
                        {
                            code = Pass_compile.Run_strip_columns_1(code);
                        }
                    }

                    result = PassExports.Call(name, CompilerOptionNames.ParseTransform, [code, options]);
                }
                catch (Fault error)
                {
                    throw new NotSupportedException(PassDiagnostics.TransformFailed(Show(error.Reason)), error);
                }
            }
            else
            {
                throw PassDiagnostics.UnsupportedTransform(name);
            }

            code = result switch
            {
                object[] { Length: 3 } error when error[0] is PassError =>
                    throw new NotSupportedException(PassDiagnostics.TransformFailed(Show(error))),
                object[] { Length: 3 } warning when warning[0] is PassWarning => warning[1],
                _ => result
            };
        }

        // foldl_transform/3 also removes columns introduced by the last
        // transform when the caller requested line-only locations.
        if (linesOnly)
        {
            code = Pass_compile.Run_strip_columns_1(code);
        }
    }

    private static bool WantsLines(object info) =>
        ExpectMap(info).Find(CompilerOptionNames.ErrorLocation, out var location) && location is "line";

    internal static Task<Term> PrepareTransformInputAsync(Term forms, Term info) =>
        OnWorkerAsync(() => WantsLines(ToValue(info))
            ? ToTerm(Pass_compile.Run_strip_columns_1(ToValue(forms)))
            : forms);

    private BeamModuleMetadata SaveForms(BeamModuleMetadata metadata, BeamReleaseBuildProfile profile)
    {
        byte[]? documentation = null;
        if (profile.EmitDocumentation && !Has(CompilerOptionNames.NoDocs))
        {
            // Match epp's file annotation spelling. beam_doc:set_file_anno/2
            // adds a file property only on a transition into another file.
            object filename = Text(BeamReleaseMetadataWriter.SourceName(profile));

            // compile:internal_comp/5 takes the directory of the input file. It is
            // distinct from both the build working directory and the source option.
            object directory = Pass_filename.Run_dirname_1(Text(profile.RecordedSourceFile ?? profile.SourcePath));
            object result = Pass_beam_doc.Run_main_4(
                directory,
                filename,
                code,
                options
            );
            documentation = result switch
            {
                object[] { Length: 3 } ok when ok[0] is PassOk => BeamOtpEtfCompression.Encode(ToTerm(ok[1])),
                object[] { Length: 2 } none when none[0] is PassError && none[1] is CompilerOptionNames.NoDocs => null,
                _ => throw new NotSupportedException(PassDiagnostics.PassFailed(Show(result)))
            };
        }

        code = From(Each(code).Where(form => form is not object[] { Length: 4 } attribute
            || attribute[0] is not PassAttribute || attribute[2] is not ("doc" or "moduledoc" or "docformat")));
        metadata = metadata with { Documentation = documentation };

        return metadata.TransformedDebugOptions is { } debug
            ? BeamReleaseMetadataWriter.WithTransformedForms(
                metadata,
                ToTerm(code),
                debug,
                Has(CompilerOptionNames.Deterministic)
            )
            : metadata;
    }

    private bool Has(string name) => Each(options).Contains(name);

    private void Directives(BeamModuleMetadata metadata)
    {
        // Keep the debug forms unchanged. Use the recorded executable filename
        // for each transition, including generated accessors in that file.
        if (metadata.ExecutableFileForms is { } files)
        {
            code = From(Each(code).Select(form => form is object[] { Length: 4 } attribute
                && attribute[0] is PassAttribute && attribute[2] is PassFile
                && files.TryGetValue(ToTerm(form), out Term? replacement)
                ? ToValue(replacement)
                : form));
        }

        object directives = Pass_compile.Run_compile_options_1(code);
        options = Append(Pass_compile.Run_expand_opts_1(Builtin(PassLists, PassFlatten, [directives])), options);
        if (Pass_compile.Run_any_obsolete_option_1(options) is object[] { Length: 2 } obsolete)
        {
            throw new NotSupportedException(PassDiagnostics.ObsoleteOption(Show(obsolete[1])));
        }
    }

    private void LowerToCore()
    {
        if (Has("line_coverage"))
        {
            Run(Pass_sys_coverage.Run_module_2);
        }
        if (Has(CompilerOptionNames.BeamDebugInfo))
        {
            code = Unwrap(Pass_sys_coverage.Run_beam_debug_info_1(code));
        }

        code = Pass_erl_expand_records.Run_module_2(code, options);
        Run(Pass_v3_core.Run_module_2);
    }

    private void OptimizeCore()
    {
        if (Has(CompilerOptionNames.DisableCoreOptimization))
        {
            return;
        }

        bool oldInliner = Each(options).Any(item => item is object[] { Length: 2 } option && option[0] is CompilerOptionNames.Inline);
        bool inliner = Has(CompilerOptionNames.Inline) && !Has(CompilerOptionNames.NoInline);
        if (oldInliner)
        {
            Run(Pass_sys_core_inline.Run_module_2);
        }

        Unless(CompilerOptionNames.DisableCoreFolding, Pass_sys_core_fold.Run_module_2);
        if (inliner)
        {
            code = Pass_cerl_inline.Run_core_transform_2(code, options);
        }

        // The second fold runs even with no_fold if either inliner ran.
        if (inliner || oldInliner)
        {
            Run(Pass_sys_core_fold.Run_module_2);
        }

        Unless(CompilerOptionNames.DisableCoreAliases, Pass_sys_core_alias.Run_module_2);
        // compile:foldl_core_transforms/3 runs in option order, including
        // repeated entries. Each pass receives the preceding Core tree.
        foreach (object transform in Each(Pass_compile.Run_get_core_transforms_1(options)))
        {
            if (transform is not string name || !PassExports.IsExported(name, CompilerOptionNames.CoreTransform, 2))
            {
                throw new NotSupportedException(PassDiagnostics.ExternalCoreTransform(Show(transform)));
            }

            try
            {
                code = PassExports.Call(name, CompilerOptionNames.CoreTransform, [code, options]);
            }
            catch (Fault error)
            {
                throw new NotSupportedException(PassDiagnostics.TransformFailed(Show(error.Reason)), error);
            }
        }
    }

    private void OptimizeSsa()
    {
        // Bit-syntax matching is mandatory, including with no_copt.
        Run(Pass_sys_core_bsm.Run_module_2);
        Run(Pass_beam_core_to_ssa.Run_module_2);
        Unless(CompilerOptionNames.NoBoolOpt, Pass_beam_ssa_bool.Run_module_2);
        Unless(CompilerOptionNames.NoShareOpt, Pass_beam_ssa_share.Run_module_2);
        Unless(CompilerOptionNames.DisableReceiveOptimization, Pass_beam_ssa_recv.Run_module_2);
        Unless(CompilerOptionNames.NoBsmOpt, Pass_beam_ssa_bsm.Run_module_2);
        Unless(CompilerOptionNames.DisableSsaOptimization, Pass_beam_ssa_opt.Run_module_2);
        Unless(CompilerOptionNames.NoThrowOpt, Pass_beam_ssa_throw.Run_module_2);
        Run(Pass_beam_ssa_pre_codegen.Run_module_2);
        Run(Pass_beam_ssa_codegen.Run_module_2);
        Validate("strong");
    }

    private void AssembleInstructions()
    {
        Run(Pass_beam_a.Run_module_2);
        if (Has(CompilerOptionNames.NoPostopt))
        {
            Run(Pass_beam_clean.Run_module_2);
        }
        else
        {
            Run(Pass_beam_block.Run_module_2);
            Unless(CompilerOptionNames.NoJopt, Pass_beam_jump.Run_module_2);
            Run(Pass_beam_clean.Run_module_2);
            Unless(CompilerOptionNames.NoStackTrimming, Pass_beam_trim.Run_module_2);
            Run(Pass_beam_flatten.Run_module_2);
        }

        Run(Pass_beam_z.Run_module_2);
        Validate("weak");
    }

    private byte[] Write(bool maybeEnabled, BeamModuleMetadata metadata, string compilerVersion)
    {
        // Supply the chunks to beam_asm before it hashes the essential
        // chunks and finalizes FunT. Attributes are the ones that survived
        // transforms, Core, SSA, and on_load processing.
        var extra = new List<object>();

        void Add(string key, byte[] bytes) => extra.Add(new object[]
        {
            new BitString(System.Text.Encoding.ASCII.GetBytes(key)),
            new BitString(bytes)
        });

        Add("Dbgi", metadata.DebugInfo ?? BeamContainerWriter.DefaultDebugInfo());
        if (metadata.Documentation is { } docs)
        {
            Add("Docs", docs);
        }

        if (maybeEnabled)
        {
            var (key, bytes) = BeamContainerWriter.MaybeFeatureMetadata();
            Add(key, bytes);
        }

        object info = Empty;
        if (metadata.CompileInfo is { } encoded && ExternalTermFormat.Decode(encoded) is Cons recorded)
        {
            info = ToValue(recorded.Tail);

            // Explicit profiles already contain the recorded source path. Apply
            // compile:compile_info/3 when options change the emitted properties.
            object recordedOptions = Pass_proplists.Run_get_value_3("options", info, Empty);
            if (Has(CompilerOptionNames.Deterministic) || Has(CompilerOptionNames.Slim) || Each(recordedOptions).Any(item => item is object[] tuple && tuple is ["compile_info", _]))
            {
                object source = Pass_proplists.Run_get_value_3("source", info, Empty);
                info = Pass_compile.Run_compile_info_3(source, options, recordedOptions);
            }
        }

        // COMPILER_VSN belongs to the build of beam_asm. Supply it before
        // assembly, so CInf is written exactly once by the translated pass.
        Current!.BuildVersion = compilerVersion;
        object module = Unwrap(Pass_beam_asm.Run_module_4(
            code,
            From(extra),
            info,
            options
        ));
        byte[] image = Bits(module).ToArray();
        if (!Has(CompilerOptionNames.StripTypes))
        {
            return image;
        }

        // compile:beam_strip_types/2 runs after assembly and removes only Type.
        return BeamContainerWriter.Write(BeamStructureReader.ReadChunks(new BeamCursor(image))
            .Where(chunk => chunk.Id != "Type")
            .Select(chunk => (chunk.Id, chunk.Payload.ToArray())));
    }

    private void Unless(string flag, Func<object, object, object> pass)
    {
        if (!Has(flag))
        {
            Run(pass);
        }
    }

    private void Run(Func<object, object, object> pass) => code = Unwrap(pass(code, options));

    private static object Unwrap(object response)
    {
        if (response is object[] { Length: >= 2 } tuple && tuple[0] is PassOk)
        {
            return tuple[1];
        }

        throw new NotSupportedException(PassDiagnostics.PassFailed(Show(response)));
    }

    private void Validate(string level)
    {
        object check = Pass_beam_validator.Run_validate_2(code, level);
        if (check is not PassOk)
        {
            throw new InvalidOperationException(PassDiagnostics.ValidationFailed(level, Show(check, 14)));
        }
    }
}
