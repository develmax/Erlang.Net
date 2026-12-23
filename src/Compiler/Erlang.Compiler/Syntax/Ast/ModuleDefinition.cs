using System.Globalization;
using System.Numerics;
using System.Text;
using System.Security.Cryptography;

namespace Erlang.Compiler;

public sealed partial record ModuleDefinition(
    string Name,
    IReadOnlyList<(string Name, int Arity)> Exports,
    IReadOnlyList<FunctionDefinition> Functions,
    IReadOnlyList<ModuleAttribute>? Attributes = null
) : ISourceLocalFunctionResolver
{
    public IReadOnlyList<(string Name, int Arity)> DeclaredExports { get; } = Array.AsReadOnly(Exports.ToArray());
    public IReadOnlyList<FunctionDefinition> DeclaredFunctions { get; internal init; } = Array.AsReadOnly(Functions.ToArray());
    public IReadOnlyList<(string Name, int Arity)> Exports { get; init; } = PredefinedModuleFunctions.Exports(Exports);
    public IReadOnlyList<FunctionDefinition> Functions { get; init; } = PredefinedModuleFunctions.Add(Name, Functions);
    public IReadOnlyList<ModuleAttribute> Attributes { get; init; } = Array.AsReadOnly((Attributes ?? []).ToArray());

    public string? SourceFilePath { get; init; }
    public IReadOnlyList<string> ScannedAtomNames { get; init; } = Array.Empty<string>();

    public SourceCallBindings CallBindings { get; init; } = SourceCallBindings.Empty;

    internal IReadOnlyList<DocumentationSourceForm> Documentation { get; init; } = [];
    internal IReadOnlyList<ModuleAttribute> TypeForms { get; init; } = [];
    internal bool HasOtherCompileOptions { get; init; }
    internal bool DisableModuleOptimization { get; init; }
    internal bool DisableReceiveOptimization { get; init; }
    internal bool LegacyBeamTables { get; init; }
    internal bool AutomaticInlining { get; init; }
    internal bool AutomaticInliningDisabled { get; init; }
    internal int? AutomaticInlineSize { get; init; }
    public string? OnLoadFunction { get; init; }
    internal IReadOnlySet<(string Name, int Arity)> InlineTargets { get; init; } = new HashSet<(string, int)>();

    private IReadOnlyList<(string Name, int Arity)>? declaredNifs;
    public IReadOnlyList<(string Name, int Arity)>? DeclaredNifs
    {
        get => declaredNifs;
        init => declaredNifs = value is null ? null : Array.AsReadOnly(value.Distinct().ToArray());
    }

    private IReadOnlyList<NativeRecordDefinition> nativeRecords = Array.Empty<NativeRecordDefinition>();
    public IReadOnlyList<NativeRecordDefinition> NativeRecords
    {
        get => nativeRecords;
        init => nativeRecords = Array.AsReadOnly(value.ToArray());
    }

    public void Register(ModuleRegistry registry) => RegisterLiteralView819(registry, null);

    internal void RegisterLiteralView819(ModuleRegistry registry, PreparedSourceLiteralView? literalView)
    {
        if (OnLoadFunction is not null)
            throw new InvalidOperationException(CodeGenerationDiagnostics.OnLoadRequiresAsyncRegistration);
        PublishSource(registry, literalView);
    }

    public async Task<bool> LoadAsync(ProcessRuntime runtime)
    {
        var registry = runtime.Modules;
        if (OnLoadFunction is { } callback)
        {
            Otp.OtpModules.Register(registry);
            var descriptor = DescribeSource();

            return await registry.LoadSourceOnLoadAsync(
                runtime,
                new SourceOnLoadPlan(
                    Name,
                    this,
                    descriptor,
                    (context, image) => Execution.InvokeAsync(
                        this,
                        callback,
                        context,
                        [],
                        image
                    ),
                    (target, image) => PublishExports(target, image, descriptor)
                )
            );
        }

        PublishSource(registry, null);

        return true;
    }

    private void PublishSource(ModuleRegistry registry, PreparedSourceLiteralView? literalView)
    {
        using var source = registry.EnterSourceMutation();
        Otp.OtpModules.Register(registry);
        registry.ApplySourceCode(target =>
        {
            target.PublishModule(Name);
            var image = literalView is null ? target.CurrentCodeImage(Name)! : target.CreateSourceLiteralImage819(Name);
            PublishExports(target, image, DescribeSource());
            literalView?.BindImage819(target, image);
        });
    }

    public RuntimeModuleSelection SelectClr(IEnumerable<string>? dependencies = null)
    {
        if (OnLoadFunction is not null)
            throw new InvalidOperationException(CodeGenerationDiagnostics.OnLoadRequiresAsyncRegistration);

        return RuntimeModuleSelection.Clr(
            Name,
            dependencies ?? [],
            this,
            Exports,
            (registry, primitives) =>
            {
                registry.PublishModule(Name);
                PublishExports(
                    registry,
                    registry.CurrentCodeImage(Name)!,
                    DescribeSource(),
                    primitives
                );
            }
        );
    }

    private void PublishExports(
        ModuleRegistry target,
        ModuleCodeImage image,
        ModuleCodeDescriptor descriptor,
        IReadOnlyDictionary<(string, int), ErlangFunction>? primitives = null
    )
    {
        AtomNameRegistry.Observe(Name);
        foreach (string atom in ScannedAtomNames)
            AtomNameRegistry.Observe(atom);
        foreach (var function in Functions)
            AtomNameRegistry.Observe(function.Name);
        target.PublishModule(Name);
        foreach (var export in Exports)
        {
            if (primitives != null && primitives.TryGetValue(export, out var body))
            {
                target.RegisterSource(
                    Name,
                    export.Name,
                    export.Arity,
                    body,
                    this
                );
                continue;
            }
            target.RegisterCanonicalSource507(
                Name,
                export.Name,
                export.Arity,
                (c, a) => Execution.InvokeAsync(
                    this,
                    export.Name,
                    c,
                    a,
                    image
                ),
                this
            );
        }
        target.PublishModule(Name);
        target.PublishModuleCode(Name, descriptor);
    }

    private ModuleCodeDescriptor DescribeSource() =>
        new ModuleCodeDescriptor(
            Functions.Select(function => (function.Name, function.Arity)),
            Exports,
            new BitString(MD5.HashData(Encoding.UTF8.GetBytes(ModuleRepresentation.ModuleCode(this, string.Empty, false)))),
            ModuleCodeFingerprints.Compilation(typeof(ModuleDefinition)),
            Cons.From(Attributes.Select(attribute => Term.Tuple(Term.A(attribute.Name), ModuleCodeAttributes.Values(attribute.Value)))),
            this,
            NativeRecords
        )
        {
            DeclaredNifs = this.DeclaredNifs
        };
}
