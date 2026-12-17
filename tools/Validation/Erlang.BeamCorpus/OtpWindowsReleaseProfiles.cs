using Erlang.Compiler;
using Erlang;

internal static class OtpWindowsReleaseProfiles
{
    private const string BuildRoot = "/daily_build/otp_src/lib/";
    private const string WindowsLibrary = "c:/ldisk/jenkins/workspace/WindowsWSL_maint-29-opu/otp_src/lib/";
    private const string PlatformCompiler = "10.0.6";
    private const string LdapBuildDirectory = BuildRoot + "eldap/src";
    private const string BootstrapCompiler = "10.0.4";
    private static readonly string[] DocumentationWarnings =
    [
        "warn_missing_doc_function",
        "warn_missing_doc_callback",
        "warn_missing_spec_documented"
    ];

    internal static BeamReleaseBuildProfile? FindForSource(
        string application,
        string relativeSource,
        string? physicalSource = null
    )
    {
        string module = Path.GetFileNameWithoutExtension(relativeSource);
        string[] parts = relativeSource.Replace('\\', '/').Split('/');
        if (parts.Length < 4 || parts[0] != "lib" || parts[1] != application)
        {
            return null;
        }

        string? directory = parts switch
        {
            [_, _, "src", var subdirectory, _] => subdirectory,
            [_, _, "src", _] => "src",
            [_, _, "doc", "examples", var example, _] => "examples/" + example,
            [_, _, "proper_ext", _] => "proper_ext",
            _ => null
        };

        // erts/preloaded/src/Makefile compiles .S and consults the .erl
        // companion for abstract code. Both inputs must be present.
        if (application == "erts-17.1" && directory == "src" && physicalSource is not null
            && File.Exists(Path.ChangeExtension(physicalSource, ".S")))
        {
            return Preloaded(module, assembly: true);
        }

        if (application == OtpWindowsPublicKeyIncludePaths.Application && directory == "src" && physicalSource is not null
            && HasAsn1Input(Path.GetDirectoryName(Path.GetDirectoryName(physicalSource)!)!, module))
        {
            return PublicKeyAsn1(module);
        }

        return (application, directory) switch
        {
            ("megaco-4.9.2", "app" or "binary" or "engine" or "flex" or "tcp" or "text" or "udp")
                => MegacoProfile(directory, module),
            ("ssl-11.7.7", "src") => SslLibrary(module),
            ("inets-9.8", "inets_app" or "http_lib" or "http_client" or "http_server") => InetsLibrary(module, directory),
            ("snmp-5.20.5", "agent" or "manager" or "misc" or "compiler" or "app") => SnmpLibrary(module, directory),
            ("diameter-2.7.2", "base" or "transport" or "gen" or "compiler" or "info")
                => Diameter(directory, module),
            ("wx-2.7", "examples/demo" or "examples/sudoku") => WxExample(directory, module),
            ("wx-2.7", "src" or "gen") => WxDriver(module, directory == "gen"),
            ("snmp-5.20.5", "examples/ex1" or "examples/ex2") => SnmpExample(directory, module),
            ("megaco-4.9.2", "examples/meas") => CreateAt(
                BuildRoot + "megaco/examples/meas",
                module,
                ["../include"],
                [.. DocumentationWarnings, "nowarn_missing_spec_documented", "nowarn_deprecated_catch"]
            ),
            ("common_test-1.31.2", "proper_ext") => CreateAt(
                BuildRoot + "common_test/proper_ext",
                module,
                ["../include"],
                DocumentationWarnings
            ),
            ("ssh-6.0.6", "src") => SecureTransportLibrary("ssh", module),
            ("common_test-1.31.2", "src") => Create(
                "common_test",
                module,
                ["../include", BuildRoot + "snmp/include", "../../xmerl/inc", BuildRoot + "kernel/include"],
                [.. DocumentationWarnings, "warn_obsolete_bool_op", "nowarn_deprecated_catch"]
            ),
            ("ssl-11.7.7", "examples/src") => CreateAt(
                BuildRoot + "ssl/examples/src",
                module,
                [],
                [.. DocumentationWarnings, "warn_unused_vars", "nowarn_missing_doc", "nowarn_missing_spec_documented"]
            ),
            ("sasl-4.4", "examples/src") => SaslExample(module),
            (_, "src") => SourceLibrary(application, module),
            _ => null
        };
    }

    internal static string Root(BeamReleaseBuildProfile profile) =>
        (profile.WorkingDirectory.StartsWith(WindowsLibrary[..^"lib/".Length], StringComparison.Ordinal)
            ? WindowsLibrary
            : BuildRoot)[..^"lib/".Length];

    internal static BeamReleaseBuildProfile BindIncludes(
        string library,
        string application,
        string source,
        BeamReleaseBuildProfile profile,
        string? sourceHeaders = null,
        OtpWindowsPublicKeyIncludePaths? publicKeyIncludePaths = null
    )
    {
        var includePaths = publicKeyIncludePaths?.Find(
            application,
            source,
            profile,
            sourceHeaders
        ) ?? OtpWindowsReleaseIncludePaths.Find(
            library,
            application,
            source,
            profile,
            sourceHeaders
        );

        return profile with { IncludePathMap = includePaths };
    }

    private static BeamReleaseBuildProfile? SourceLibrary(string application, string module) => application switch
    {
        "eunit-2.11" => Create(
            "eunit",
            module,
            ["../include"],
            [.. DocumentationWarnings, "warn_deprecated_catch", "warn_obsolete_bool_op", "warn_unused_import"]
        ),
        "dialyzer-6.0.3" => Dialyzer(module),
        "observer-2.19" => Create(
            "observer",
            module,
            ["../include", "../../et/include", "../../../libraries/et/include", BuildRoot.TrimEnd('/')],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "debugger-7.0" => Create(
            "debugger",
            module,
            [BuildRoot.TrimEnd('/')],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "asn1-5.5.2" => Asn1Library(module),
        "erts-17.1" => Preloaded(module),
        "eldap-1.3.1" => Create(
            "eldap",
            module,
            ["../include", "../ebin"],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "crypto-5.10" => WithBuildDefinitions(
            Create(
                "crypto",
                module,
                ["../include"],
                DocumentationWarnings
            ),
            new Dictionary<string, Term> { ["CRYPTO_VSN"] = Term.String("5.10") }
        ),
        "mnesia-4.27" => Create(
            "mnesia",
            module,
            [],
            [.. DocumentationWarnings, "warn_obsolete_bool_op", "nowarn_deprecated_catch"],
            "mnesia_4.27"
        ),
        "sasl-4.4" => Create(
            "sasl",
            module,
            ["../../stdlib/include"],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "tools-4.2.3" => Create(
            "tools",
            module,
            [],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "os_mon-2.12" => Create(
            "os_mon",
            module,
            ["../include"],
            DocumentationWarnings
        ),
        "runtime_tools-2.5" => Create(
            "runtime_tools",
            module,
            ["../include", "../../et/include", "../../../libraries/et/include"],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        ),
        "ftp-1.2.6" => WithBuildDefinitions(
            Create(
                "ftp",
                module,
                [BuildRoot + "kernel/src"],
                [.. DocumentationWarnings, "warn_unused_vars", "nowarn_deprecated_catch"]
            ),
            new Dictionary<string, Term> { ["VSN"] = Term.String("1.2.6") }
        ),
        "reltool-1.1" => Create(
            "reltool",
            module,
            [BuildRoot.TrimEnd('/')],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"],
            "reltool-1.1"
        ) with
        {
            InsertedAttributeName = "app_vsn",
            WarningsBeforeInsertion = DocumentationWarnings.Length
        },
        "syntax_tools-4.1.1" => SyntaxTools(module),
        "et-1.8" => Et(module),
        "edoc-1.5" => Create(
            "edoc",
            module,
            ["../include", "../../xmerl/include", BuildRoot.TrimEnd('/')],
            [.. DocumentationWarnings, "warn_unused_vars", "warn_unused_import", "warn_deprecated_guard",
                "no_docs", "nowarn_missing_spec_documented", "warn_deprecated_catch"]
        ) with
        {
            EmitDocumentation = false
        },
        "parsetools-2.8" => Create(
            "parsetools",
            module,
            [BuildRoot + "stdlib/include"],
            [.. DocumentationWarnings, "warn_obsolete_bool_op", "nowarn_deprecated_catch"]
        ),
        "odbc-2.17.1" => UseBuildDefinitions(new(
            BootstrapCompiler,
            BuildRoot + "odbc/src/" + module + ".erl",
            BuildRoot + "odbc/src",
            [BuildRoot + "odbc/src/../include"],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"],
            "odbc-2.17.1",
            "app_vsn",
            DocumentationWarnings.Length,
            new Dictionary<string, Term> { ["SERVER_SOFTWARE"] = Term.String("odbc/2.17.1") }
        )),
        "tftp-1.3" => Create(
            "tftp",
            module,
            [],
            [.. DocumentationWarnings, "warn_unused_vars", "nowarn_missing_spec_documented", "warn_obsolete_bool_op", "nowarn_deprecated_catch"]
        ),
        "xmerl-2.2" => Create(
            "xmerl",
            module,
            ["../include"],
            [.. DocumentationWarnings, "warn_unused_vars", "warn_obsolete_bool_op"]
        ),
        "public_key-1.21.7" => Create(
            "public_key",
            module,
            ["../include", "../asn1"],
            [.. DocumentationWarnings, "warn_obsolete_bool_op"],
            "public_key-1.21.7"
        ) with
        {
            InsertedAttributeName = "app_vsn"
        },
        "stdlib-8.1" => CoreLibrary("stdlib", module, ["../include", "../../kernel/include"]),
        // Target-specific -D options in kernel/src/Makefile and compiler/src/Makefile.
        "kernel-11.0.4" when module == "erl_epmd" => WithBuildDefinitions(
            CoreLibrary("kernel", module, ["../include"]),
            new Dictionary<string, Term>
            {
                ["erlang_daemon_port"] = Term.I(4369),
                ["epmd_dist_high"] = Term.I(6),
                ["epmd_dist_low"] = Term.I(5),
                ["epmd_node_type"] = Term.I(110),
                ["epmd_port_no"] = Term.I(4369)
            }
        ),
        "kernel-11.0.4" => CoreLibrary("kernel", module, ["../include"]),
        "compiler-10.0.6" when module == "beam_asm" => WithBuildDefinitions(
            CompilerLibrary(module),
            new Dictionary<string, Term> { ["COMPILER_VSN"] = Term.String("10.0.6") }
        ),
        "compiler-10.0.6" => CompilerLibrary(module),
        _ => null
    };

    private static BeamReleaseBuildProfile Dialyzer(string module)
    {
        var profile = Create(
            "dialyzer",
            module,
            [],
            [.. DocumentationWarnings, "warn_export_vars", "warn_unused_import", "warn_missing_spec", "warn_obsolete_bool_op"]
        );

        return module is "dialyzer_cl_parse" or "dialyzer_cplt" or "dialyzer_iplt" or "dialyzer_plt" or "typer"
            ? WithBuildDefinitions(profile, new Dictionary<string, Term> { ["VSN"] = Term.String("v6.0.3") })
            : profile;
    }

    private static BeamReleaseBuildProfile Et(string module)
    {
        string[] leadingWarnings = ["warn_unused_vars", "warn_obsolete_bool_op"];
        string[] trailingWarnings = [.. DocumentationWarnings, "nowarn_deprecated_catch"];
        var profile = Create(
            "et",
            module,
            ["../include", BuildRoot.TrimEnd('/')],
            [.. leadingWarnings, .. trailingWarnings]
        );

        return profile with
        {
            RecordedDebugOptions =
            [
                Term.Tuple(Term.A("cwd"), Term.String(profile.WorkingDirectory)),
                .. profile.IncludeDirectories.Select(path => Term.Tuple(Term.A("i"), Term.String(path))),
                .. leadingWarnings.Select(Term.A),
                Term.A("debug_info"),
                .. trailingWarnings.Select(Term.A)
            ]
        };
    }

    private static BeamReleaseBuildProfile Diameter(string subdirectory, string module) => new(
        BootstrapCompiler,
        BuildRoot + "diameter/src/" + subdirectory + "/" + module + ".erl",
        BuildRoot + "diameter/src",
        [BuildRoot + "diameter/src/../include", BuildRoot + "diameter/src/gen"],
        [.. DocumentationWarnings, "warn_export_vars", "warn_unused_vars", "nowarn_deprecated_catch"],
        "diameter-2.7.2",
        "app_vsn",
        RecordedSourceFile: subdirectory + "/" + module + ".erl"
    );

    private static BeamReleaseBuildProfile MegacoProfile(string subdirectory, string module)
    {
        bool local = OtpWindowsPrebuild.RequiresBuild("megaco", "ebin/" + module + ".beam");
        bool flex = subdirectory == "flex";
        string applicationRoot = (local ? WindowsLibrary : BuildRoot) + "megaco";
        string directory = applicationRoot + "/src/" + subdirectory;
        string include = directory + "/../../include";
        const string version = "megaco-4.9.2";
        Term define = Term.Tuple(Term.A("d"), Term.A("megaco_parser_inline"));
        Term includeOption = Term.Tuple(Term.A("i"), Term.String(include));
        Term debug = Term.A("debug_info");
        Term transform = Term.Tuple(Term.A("parse_transform"), Term.A("sys_pre_attributes"));
        Term insert = Term.Tuple(
            Term.A("attribute"),
            Term.A("insert"),
            Term.A("app_vsn"),
            Term.String(version)
        );
        Term[] docs = DocumentationWarnings.Select(warning => (Term)Term.A(warning)).ToArray();
        string[] trailingWarnings = subdirectory is "tcp" or "udp"
            ? ["warn_obsolete_bool_op", "nowarn_deprecated_catch", "nowarn_missing_spec_documented"]
            : ["warn_obsolete_bool_op", "nowarn_deprecated_catch"];
        Term[] trailing = trailingWarnings.Select(warning => (Term)Term.A(warning)).ToArray();
        var definitions = new Dictionary<string, Term> { ["megaco_parser_inline"] = Term.A("true") };
        var compileDefinitions = new List<Term> { define };
        if (flex)
        {
            foreach (string name in new[] { "MEGACO_REENTRANT_FLEX_SCANNER", "ENABLE_MEGACO_FLEX_SCANNER" })
            {
                Term disabled = Term.A("false");
                definitions.Add(name, disabled);
                compileDefinitions.Add(Term.Tuple(Term.A("d"), Term.A(name), disabled));
            }
        }

        return new(
            local ? PlatformCompiler : BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            [include],
            [.. DocumentationWarnings, .. trailingWarnings],
            version,
            "app_vsn",
            RecordedCompileOptions: [debug, .. compileDefinitions, includeOption, .. docs, transform, insert, .. trailing],
            RecordedDebugOptions: [define, Term.Tuple(Term.A("cwd"), Term.String(directory)), includeOption, debug, .. docs, insert, .. trailing],
            PreprocessorDefinitions: definitions
        );
    }


    private static BeamReleaseBuildProfile SyntaxTools(string module) => Create(
        "syntax_tools",
        module,
        ["../include"],
        [.. DocumentationWarnings, "warn_deprecated_catch", "warn_obsolete_bool_op", "warn_unused_import"]
    );

    private static BeamReleaseBuildProfile InetsLibrary(string module, string subdirectory)
    {
        string directory = BuildRoot + "inets/src/" + subdirectory;
        string[] includes = subdirectory switch
        {
            "http_server" => ["../inets_app", "../http_lib"],
            "http_client" => ["../../include", "../inets_app", "../http_lib"],
            "http_lib" => ["../../include", "../inets_app"],
            _ => []
        };
        var profile = new BeamReleaseBuildProfile(
            BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            ResolveIncludes(directory, includes),
            [.. DocumentationWarnings, "warn_obsolete_bool_op", "nowarn_deprecated_catch"],
            "inets-9.8",
            "app_vsn",
            DocumentationWarnings.Length
        );

        return subdirectory == "http_server"
            ? WithBuildDefinitions(profile, new Dictionary<string, Term> { ["SERVER_SOFTWARE"] = Term.String("inets/9.8") })
            : profile;
    }

    private static BeamReleaseBuildProfile SnmpLibrary(string module, string subdirectory)
    {
        BeamReleaseBuildProfile profile = subdirectory switch
        {
            "agent" => SnmpAgentBehaviour(module),
            "manager" => Snmp(module, "manager", ["../../include", "../misc", BuildRoot + "stdlib"]),
            "misc" => Snmp(module, "misc", ["../../include", "../app", "../compile", BuildRoot + "stdlib"]),
            "compiler" => Snmp(module, "compile", ["../../include", BuildRoot + "stdlib"]) with
            {
                RecordedDefinitions = new Dictionary<string, Term> { ["version"] = Term.String("5.20.5") }
            },
            _ => Snmp(module, "app", ["../misc", BuildRoot + "stdlib"]) with
            {
                WarningOptions = [.. DocumentationWarnings, "warn_obsolete_bool_op", "nowarn_deprecated_catch", "warn_unused_vars"]
            }
        };

        return UseBuildDefinitions(profile);
    }

    private static BeamReleaseBuildProfile SnmpAgentBehaviour(string module)
    {
        const string directory = BuildRoot + "snmp/src/agent";

        return new(
            BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            ResolveIncludes(directory, ["../../include", "../app", "../misc", BuildRoot + "stdlib"]),
            [.. DocumentationWarnings, "warn_unused_vars", "nowarn_missing_spec_documented", "nowarn_deprecated_catch"],
            "snmp-5.20.5",
            "app_vsn",
            DocumentationWarnings.Length + 1,
            RecordedDefinitions: new Dictionary<string, Term>
            {
                ["empty_pdu_size"] = Term.I(21),
                ["default_verbosity"] = Term.A("silence"),
                ["version"] = Term.String("5.20.5")
            }
        );
    }

    private static BeamReleaseBuildProfile Snmp(string module, string subdirectory, string[] includes)
    {
        string directory = BuildRoot + "snmp/src/" + subdirectory;

        return new(
            BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            ResolveIncludes(directory, includes),
            [.. DocumentationWarnings, "nowarn_deprecated_catch", "warn_unused_vars"],
            "snmp-5.20.5",
            "app_vsn",
            RecordedDefinitions: new Dictionary<string, Term>
            {
                ["default_verbosity"] = Term.A("silence"),
                ["version"] = Term.String("5.20.5")
            }
        );
    }

    // lib/eldap/src/Makefile invokes erlc -bber +legacy_erlang_types.
    // The schema declares the module. The application supplies this rule.
    internal static BeamReleaseBuildProfile LegacyBer(string module)
    {
        const string source = LdapBuildDirectory;
        string[] includes = [source + "/../include", source + "/../ebin", ".", source + "/../asn1"];

        Term Include(int index) => Term.Tuple(Term.A("i"), Term.String(includes[index]));

        return new(
            BootstrapCompiler,
            source + "/../ebin/" + module + ".erl",
            source,
            includes,
            DocumentationWarnings,
            RecordedCompileOptions:
            [
                Term.A("debug_info"), Term.A("warnings"), Term.A("errors"), Include(0), Include(1),
                Term.A("legacy_erlang_types"), .. DocumentationWarnings.Select(Term.A),
                Term.A("nowarn_deprecated_catch"), Include(2), Include(3)
            ],
            RecordSourceFileInLineTable: true,
            RecordedDebugOptions:
            [
                Term.A("warnings"), Term.A("errors"), Term.Tuple(Term.A("cwd"), Term.String(source)),
                Include(0), Include(1), Term.A("legacy_erlang_types"), Term.A("debug_info"),
                .. DocumentationWarnings.Select(Term.A), Term.A("nowarn_deprecated_catch"), Include(2), Include(3)
            ]
        );
    }

    internal static string LdapAsn1Options =>
        "[warnings,ber,errors,\n"
        + $" {{cwd,\"{LdapBuildDirectory}\"}},\n {{outdir,\"{LdapBuildDirectory}/../ebin\"}},\n"
        + $" {{i,\"{LdapBuildDirectory}/../include\"}},\n {{i,\"{LdapBuildDirectory}/../ebin\"}},\n"
        + " warnings_as_errors,warnings_as_errors,legacy_erlang_types,debug_info,\n"
        + $" {DocumentationWarnings[0]},{DocumentationWarnings[1]},\n"
        + $" {DocumentationWarnings[2]},nowarn_deprecated_catch,\n {{i,\".\"}},\n"
        + $" {{i,\"{LdapBuildDirectory}/../asn1\"}}]";

    private static BeamReleaseBuildProfile Asn1Library(string module)
    {
        string[] includes = module == "asn1ct_func"
            ? [BuildRoot + "stdlib", "../rt_templates"]
            : [BuildRoot + "stdlib"];
        var profile = Create(
            "asn1",
            module,
            includes,
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        );

        return module == "asn1ct"
            ? WithBuildDefinitions(profile, new Dictionary<string, Term> { ["vsn"] = Term.String("5.5.2") })
            : profile;
    }

    private static BeamReleaseBuildProfile Preloaded(string module, bool assembly = false)
    {
        string root = (assembly ? WindowsLibrary : BuildRoot)[..^"lib/".Length];
        string directory = root + "erts/preloaded/src";

        return new(
            assembly ? PlatformCompiler : BootstrapCompiler,
            directory + "/" + module + (assembly ? ".S" : ".erl"),
            directory,
            [root + "lib/kernel/src", root + "lib/kernel/include"],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"]
        );
    }

    private static BeamReleaseBuildProfile WxExample(string subdirectory, string module)
    {
        string directory = BuildRoot + "wx/" + subdirectory;

        return new(
            BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            [BuildRoot.TrimEnd('/')],
            [.. DocumentationWarnings, "nowarn_missing_doc", "nowarn_missing_spec_documented", "nowarn_deprecated_catch"]
        );
    }

    private static BeamReleaseBuildProfile SaslExample(string module)
    {
        const string directory = BuildRoot + "sasl/examples/src";

        return new(
            BootstrapCompiler,
            directory + "/" + module + ".erl",
            directory,
            [],
            [.. DocumentationWarnings, "warn_unused_vars", "nowarn_missing_spec_documented"]
        );
    }

    private static BeamReleaseBuildProfile WxDriver(string module, bool generated)
    {
        bool local = OtpWindowsPrebuild.RequiresBuild("wx", "ebin/" + module + ".beam");
        string root = local ? WindowsLibrary : BuildRoot;
        string directory = root + "wx/src";
        string[] includes = [directory + "/../include", root.TrimEnd('/')];
        string[] warnings = [.. DocumentationWarnings, "warn_unused_vars", "nowarn_missing_doc",
            "warn_obsolete_bool_op", "nowarn_deprecated_catch"];
        const string driverDefinition = "CAN_BUILD_DRIVER";
        Term define = Term.Tuple(Term.A("d"), Term.A(driverDefinition));
        Term debug = Term.A("debug_info");
        Term[] includeOptions = includes.Select(path => (Term)Term.Tuple(Term.A("i"), Term.String(path))).ToArray();
        string source = (generated ? directory + "/gen" : directory) + "/" + module + ".erl";

        return new(
            local ? PlatformCompiler : BootstrapCompiler,
            source,
            directory,
            includes,
            warnings,
            RecordedCompileOptions: [debug, define, .. includeOptions, .. warnings.Select(Term.A)],
            RecordedDebugOptions: [define, Term.Tuple(Term.A("cwd"), Term.String(directory)), .. includeOptions,
                debug, .. warnings.Select(Term.A)],
            RecordedSourceFile: generated ? "gen/" + module + ".erl" : null,
            PreprocessorDefinitions: new Dictionary<string, Term> { [driverDefinition] = Term.A("true") }
        );
    }

    private static BeamReleaseBuildProfile SnmpExample(string subdirectory, string module) =>
        WithBuildDefinitions(
            CreateAt(
                BuildRoot + "snmp/" + subdirectory,
                module,
                ["../include", BuildRoot + "stdlib"],
                [.. DocumentationWarnings, "nowarn_missing_doc", "nowarn_missing_spec_documented", "nowarn_deprecated_catch"],
                "snmp-5.20.5"
            ) with
            {
                InsertedAttributeName = "app_vsn",
                WarningsBeforeInsertion = DocumentationWarnings.Length
            },
            new Dictionary<string, Term> { ["version"] = Term.String("5.20.5") }
        );

    private static BeamReleaseBuildProfile WithBuildDefinitions(
        BeamReleaseBuildProfile profile,
        IReadOnlyDictionary<string, Term> definitions
    ) => UseBuildDefinitions(profile with { RecordedDefinitions = definitions });

    private static BeamReleaseBuildProfile UseBuildDefinitions(BeamReleaseBuildProfile profile) =>
        profile with { PreprocessorDefinitions = profile.RecordedDefinitions };

    // lib/public_key/asn1/Makefile has equivalent .asn1 and .set.asn
    // pattern rules. The release installer drops the latter descriptors.
    internal static bool HasAsn1Input(string applicationRoot, string module)
    {
        string inputs = Path.Combine(applicationRoot, "asn1");

        return File.Exists(Path.Combine(inputs, module + ".asn1"))
            || File.Exists(Path.Combine(inputs, module + ".set.asn"))
            || typeof(OtpWindowsReleaseProfiles).Assembly.GetManifestResourceInfo(
                "OtpReleaseInputs.public_key." + module + ".set.asn"
            ) is not null;
    }

    internal static BeamReleaseBuildProfile PublicKeyAsn1(string module)
    {
        string directory = BuildRoot + "public_key/asn1";
        string source = "../src/" + module + ".erl";

        return new(
            BootstrapCompiler,
            directory + "/" + source,
            directory,
            [],
            [.. DocumentationWarnings, "nowarn_deprecated_catch"],
            RecordedSourceFile: source
        );
    }

    private static BeamReleaseBuildProfile CoreLibrary(string application, string module, string[] includes) =>
        Create(
            application,
            module,
            includes,
            [.. DocumentationWarnings, "warn_deprecated_catch", "warn_obsolete_bool_op"]
        );

    private static BeamReleaseBuildProfile SslLibrary(string module) =>
        WithBuildDefinitions(
            SecureTransportLibrary("ssl", module),
            new Dictionary<string, Term> { ["VSN"] = Term.String("11.7.7") }
        );

    private static BeamReleaseBuildProfile SecureTransportLibrary(string application, string module) =>
        Create(
            application,
            module,
            [BuildRoot + "kernel/src"],
            [.. DocumentationWarnings, "warn_unused_vars", "nowarn_deprecated_callback",
                "warn_obsolete_bool_op", "nowarn_deprecated_catch"]
        );

    private static BeamReleaseBuildProfile CompilerLibrary(string module) =>
        Create(
            "compiler",
            module,
            ["../../stdlib/include", "."],
            [.. DocumentationWarnings, "warn_deprecated_catch", "warn_obsolete_bool_op",
                .. module == "core_parse" ? Array.Empty<string>() : new[] { "inline" },
                "warn_unused_import", "warn_missing_spec"]
        );

    private static BeamReleaseBuildProfile Create(
        string application,
        string module,
        string[] includes,
        string[] warnings,
        string? version = null
    ) => CreateAt(
        BuildRoot + application + "/src",
        module,
        includes,
        warnings,
        version
    );

    private static BeamReleaseBuildProfile CreateAt(
        string workingDirectory,
        string module,
        string[] includes,
        string[] warnings,
        string? version = null
    ) => new(
        BootstrapCompiler,
        workingDirectory + "/" + module + ".erl",
        workingDirectory,
        ResolveIncludes(workingDirectory, includes),
        warnings,
        version
    );

    private static string[] ResolveIncludes(string directory, IEnumerable<string> includes) =>
        includes.Select(path => path.StartsWith('/') ? path : directory + "/" + path).ToArray();
}
