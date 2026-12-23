using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Erlang.Compiler;

internal static class ModuleRepresentation
{
    private const string E = "global::Erlang.Compiler.Expr.";
    private const string P = "global::Erlang.Pattern.";

    private static string Quote(string text) => JsonSerializer.Serialize(text);

    [ThreadStatic]
    private static ModuleArrayBuilders? builders;

    private static string Array<T>(IEnumerable<T> items, Func<T, string> emit, string type)
    {
        var values = items.Select(emit);

        return builders is null
            ? "new " + type + "[]{" + string.Join(',', values) + "}"
            : builders.Emit(type, values);
    }

    public static string TermCode(Term term) => term switch
    {
        Atom a => "global::Erlang.Term.A(" + Quote(a.Name) + ")",
        Integer i => "new global::Erlang.Integer(global::System.Numerics.BigInteger.Parse(" + Quote(i.ToString()) + ",global::System.Globalization.CultureInfo.InvariantCulture))",
        FloatTerm f => "new global::Erlang.FloatTerm(" + f.Value.ToString("R", CultureInfo.InvariantCulture) + "d)",
        Nil => "global::Erlang.Nil.Value",
        Cons c => ListLiteral(c),
        TupleTerm t => "new global::Erlang.TupleTerm(" + Array(t.Items, TermCode, "global::Erlang.Term") + ")",
        MapTerm m => "new global::Erlang.MapTerm(" + Array(
            m.Entries,
            f => "new global::System.Collections.Generic.KeyValuePair<global::Erlang.Term,global::Erlang.Term>(" + TermCode(f.Key) + "," + TermCode(f.Value) + ")",
            "global::System.Collections.Generic.KeyValuePair<global::Erlang.Term,global::Erlang.Term>"
        ) + ")",
        BitString bits => "new global::Erlang.BitString(new byte[]{" + string.Join(',', bits.ToArray()) + "}," + bits.BitLength + ")",
        _ => throw new NotSupportedException(CodeGenerationDiagnostics.UnsupportedLiteral(term.GetType().Name))
    };

    private static string ListLiteral(Cons c)
    {
        var items = new List<Term>();
        Term tail = c;
        while (tail is Cons cell)
        {
            items.Add(cell.Head);
            tail = cell.Tail;
        }

        return "global::Erlang.Cons.From(" + Array(items, TermCode, "global::Erlang.Term") + "," + TermCode(tail) + ")";
    }

    private static string PatternCode(Pattern p) => p switch
    {
        NativeRecordPattern record => NativePatternCode(record),
        AliasPattern alias => "new global::Erlang.AliasPattern(" + PatternCode(alias.Left) + "," + PatternCode(alias.Right) + ")",
        Pattern.Any => "new " + P + "Any()",
        Pattern.Variable v => "new " + P + "Variable(" + Quote(v.Name) + ")",
        Pattern.Literal l => "new " + P + "Literal(" + TermCode(l.Value) + ")",
        Pattern.Tuple t => "new " + P + "Tuple(" + Array(t.Items, PatternCode, "global::Erlang.Pattern") + ")",
        Pattern.List l => "new " + P + "List(" + Array(l.Items, PatternCode, "global::Erlang.Pattern") + "," + (l.Tail is null ? "null" : PatternCode(l.Tail)) + ")",
        MapPattern m => "new global::Erlang.Compiler.MapPattern(" + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapPatternField(" + ExpressionCode(f.Key) + "," + PatternCode(f.Value) + ")",
            "global::Erlang.Compiler.MapPatternField"
        ) + ")",
        BitPattern bits => "new global::Erlang.Compiler.BitPattern(" + Array(
            bits.Segments,
            s => "new global::Erlang.Compiler.BitPatternSegment(" + PatternCode(s.Value) + "," + BitSegmentCode(s.Specification) + ")",
            "global::Erlang.Compiler.BitPatternSegment"
        ) + ")",
        _ => throw new NotSupportedException()
    };

    private static string ClauseCode(Clause c) => "new global::Erlang.Compiler.Clause(" + Array(c.Patterns, PatternCode, "global::Erlang.Pattern") + "," + Optional(c.Guard) + "," + ExpressionCode(c.Body) + ")";

    private static string Clauses(IReadOnlyList<Clause> clauses) => Array(clauses, ClauseCode, "global::Erlang.Compiler.Clause");

    private static string Expressions(IReadOnlyList<Expr> expressions) => Array(expressions, ExpressionCode, "global::Erlang.Compiler.Expr");

    private static string Optional(Expr? expression) => expression is null ? "null" : ExpressionCode(expression);

    private static string BitSegmentCode(BitSegment s) => "new global::Erlang.Compiler.BitSegment(" + ExpressionCode(s.Value) + "," + Optional(s.Size) + "," + Quote(s.Type) + "," + s.Unit + "," + Quote(s.Endian) + "," + (s.Signed ? "true" : "false") + "," + (s.IsStringLiteral ? "true" : "false") + ")";

    public static string ExpressionCode(Expr expression) => expression switch
    {
        NativeRecordExpression record => NativeExpressionCode(record),
        Expr.RecordConstruction record => ExpressionCode(RecordExpressions.Create(record)),
        Expr.RecordAccess record => "new " + E + "RecordAccess(" + ExpressionCode(record.Value) + "," + Quote(record.Name) + "," + record.Arity + "," + record.Index + ")",
        Expr.RecordUpdate record => "new " + E + "RecordUpdate(" + ExpressionCode(record.Value) + "," + Quote(record.Name) + "," + record.Arity + "," + Array(
            record.Fields,
            field => "new global::Erlang.Compiler.RecordUpdateField(" + field.Index + "," + ExpressionCode(field.Value) + ")",
            "global::Erlang.Compiler.RecordUpdateField"
        ) + ")",
        Expr.Literal l => "new " + E + "Literal(" + TermCode(l.Value) + ")",
        Expr.Variable v => "new " + E + "Variable(" + Quote(v.Name) + ")",
        Expr.Tuple t => "new " + E + "Tuple(" + Expressions(t.Items) + ")",
        Expr.List l => "new " + E + "List(" + Expressions(l.Items) + "," + Optional(l.Tail) + ")",
        Expr.ListComprehension c => "new " + E + "ListComprehension(" + Expressions(c.Items) + "," + Array(c.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")" + ComprehensionSourceCode.Initializer(c.Source),
        Expr.BinaryComprehension c => "new " + E + "BinaryComprehension(" + ExpressionCode(c.Body) + "," + Array(c.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        Expr.MapComprehension m => "new " + E + "MapComprehension(" + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapField(" + ExpressionCode(f.Key) + "," + ExpressionCode(f.Value) + ",false)",
            "global::Erlang.Compiler.MapField"
        ) + "," + Array(m.Qualifiers, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        Expr.Map m => "new " + E + "Map(" + Optional(m.Base) + "," + Array(
            m.Fields,
            f => "new global::Erlang.Compiler.MapField(" + ExpressionCode(f.Key) + "," + ExpressionCode(f.Value) + "," + (f.Exact ? "true" : "false") + ")",
            "global::Erlang.Compiler.MapField"
        ) + ")",
        Expr.Bits bits => "new " + E + "Bits(" + Array(bits.Segments, BitSegmentCode, "global::Erlang.Compiler.BitSegment") + "){SourceLine=" + bits.SourceLine + "}",
        Expr.Unary u => SourceOperatorCode.Unary(u, Quote(u.Operator), ExpressionCode(u.Operand)),
        Expr.Binary b => SourceOperatorCode.Binary(
            b,
            Quote(b.Operator),
            ExpressionCode(b.Left),
            ExpressionCode(b.Right)
        ),
        Expr.Call c when RecordPredicateSyntax.HasLiteralNonpositiveSize(c) => "new " + E + "Literal(" + TermCode(Term.A(ErlangBooleanAtoms.False)) + ")",
        Expr.Call c => SourceFunctionCode.Call(
            c,
            c.Module is null ? "null" : Quote(c.Module),
            Quote(c.Function),
            Expressions(c.Arguments)
        ),
        Expr.Apply a => SourceFunctionCode.Apply(a, ExpressionCode(a.Function), Expressions(a.Arguments)),
        Expr.Match m => "new " + E + "Match(" + PatternCode(m.Pattern) + "," + ExpressionCode(m.Value) + ")",
        Expr.MaybeMatch m => "new " + E + "MaybeMatch(" + PatternCode(m.Pattern) + "," + ExpressionCode(m.Value) + ")",
        Expr.Maybe conditional => "new " + E + "Maybe(" + Expressions(conditional.Items) + "," + Clauses(conditional.Clauses) + ")",
        Expr.Sequence s => "new " + E + "Sequence(" + Expressions(s.Items) + ")",
        Expr.Block block => "new " + E + "Block(" + ExpressionCode(block.Body) + ")",
        Expr.Catch caught => "new " + E + "Catch(" + ExpressionCode(caught.Operand) + ")",
        Expr.Try tried => "new " + E + "Try(" + ExpressionCode(tried.Body) + "," + Clauses(tried.Clauses) + "," + Clauses(tried.Catches) + "," + Optional(tried.After) + ")",
        Expr.GuardAlternatives s => "new " + E + "GuardAlternatives(" + Expressions(s.Items) + ")",
        Expr.Case c => "new " + E + "Case(" + ExpressionCode(c.Value) + "," + Clauses(c.Clauses) + ")",
        Expr.If i => "new " + E + "If(" + Clauses(i.Clauses) + ")",
        Expr.Receive r => "new " + E + "Receive(" + Clauses(r.Clauses) + "," + Optional(r.Timeout) + "," + Optional(r.After) + ")",
        Expr.Fun f => SourceFunctionCode.Anonymous(f, Clauses(f.Clauses)),
        Expr.FunctionReference f => "new " + E + "FunctionReference(" + Quote(f.Name) + "," + f.Arity.ToString(CultureInfo.InvariantCulture) + ")",
        _ => throw new NotSupportedException()
    };

    private static string ComprehensionQualifierCode(ComprehensionQualifier qualifier)
        => ComprehensionQualifierExpression(qualifier) + "{SourceLine=" + qualifier.SourceLine + "}";

    private static string ComprehensionQualifierExpression(ComprehensionQualifier qualifier) => qualifier switch
    {
        ComprehensionQualifier.Generator g => "new global::Erlang.Compiler.ComprehensionQualifier.Generator(" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.BinaryGenerator g => "new global::Erlang.Compiler.ComprehensionQualifier.BinaryGenerator((global::Erlang.Compiler.BitPattern)" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.MapGenerator g => "new global::Erlang.Compiler.ComprehensionQualifier.MapGenerator(" + PatternCode(g.Pattern) + "," + ExpressionCode(g.Source) + "," + (g.Strict ? "true" : "false") + ")",
        ComprehensionQualifier.Zip zip => "new global::Erlang.Compiler.ComprehensionQualifier.Zip(" + Array(zip.Generators, ComprehensionQualifierCode, "global::Erlang.Compiler.ComprehensionQualifier") + ")",
        ComprehensionQualifier.Filter f => "new global::Erlang.Compiler.ComprehensionQualifier.Filter(" + ExpressionCode(f.Expression) + ")",
        _ => throw new NotSupportedException()
    };

    internal static string ModuleCode(ModuleDefinition module, string sourcePath, bool includeAttributes = true)
    {
        var previous = builders;
        try
        {
            // The metadata fingerprint uses the original inline representation.
            builders = includeAttributes ? new ModuleArrayBuilders() : null;

            return EmitModule(module, sourcePath, includeAttributes);
        }
        finally
        {
            builders = previous;
        }
    }

    private static string EmitModule(ModuleDefinition module, string sourcePath, bool includeAttributes)
    {
        module = module with { SourceFilePath = sourcePath };
        string className = "ErlangModule_" + string.Concat(module.Name.Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c.ToString() : "_" + ((int)c).ToString("x4", CultureInfo.InvariantCulture)));

        string exports = Array(module.DeclaredExports, x => "(" + Quote(x.Name) + "," + x.Arity + ")", "(string Name,int Arity)");
        string functions = Array(
            module.DeclaredFunctions,
            f => "new global::Erlang.Compiler.FunctionDefinition(" + Quote(f.Name) + "," + f.Arity + "," + Clauses(f.Clauses) + ")",
            "global::Erlang.Compiler.FunctionDefinition"
        );

        return "// Generated from " + sourcePath.Replace("\n", " ") + "\n#nullable enable\nnamespace Erlang.Generated;\npublic static class " + className + "\n{\npublic static global::Erlang.Compiler.ModuleDefinition Definition {get;} = new(" + Quote(module.Name) + "," + exports + "," + functions + (includeAttributes && module.Attributes.Count != 0 ? "," + Array(
            module.Attributes,
            attribute => ModuleAttributeCodeNames.Constructor + Quote(attribute.Name) + "," + TermCode(attribute.Value) + ")",
            "global::Erlang.Compiler.ModuleAttribute"
        ) : string.Empty) + ")" + NativeModuleInitializer(module, includeAttributes) + ";\npublic static void Register(global::Erlang.ModuleRegistry registry)=>Definition.Register(registry);" + (includeAttributes ? GeneratedSourcePreparationCodeNames.Entry : string.Empty) + builders?.Methods + "\n}\n";
    }

    private static string NativeDefinitionCode(NativeRecordDefinition definition) => "new global::Erlang.NativeRecordDefinition(" + Quote(definition.Name) + "," + (definition.IsExported ? "true" : "false") + "," + Array(
        definition.Fields,
        field => "new global::System.Collections.Generic.KeyValuePair<global::Erlang.Atom,global::Erlang.Term?>(global::Erlang.Term.A(" + Quote(field.Key.Name) + ")," + (field.Value is null ? "null" : TermCode(field.Value)) + ")",
        "global::System.Collections.Generic.KeyValuePair<global::Erlang.Atom,global::Erlang.Term?>"
    ) + (definition.FieldTypes.Count == 0 ? string.Empty : "," + Array(
        definition.FieldTypes,
        field => "new global::Erlang.NativeRecordFieldType(global::Erlang.Term.A(" + Quote(field.Field.Name) + ")," + TermCode(field.Syntax) + "," + field.SourceOffset.ToString(CultureInfo.InvariantCulture) + ")",
        "global::Erlang.NativeRecordFieldType"
    )) + ")";

    private static string NativeModuleInitializer(ModuleDefinition module, bool includeLoadingMetadata)
    {
        var fields = new List<string>();
        if (includeLoadingMetadata && module.ScannedAtomNames.Count != 0)
            fields.Add(ModuleAtomCodeNames.Initializer + Array(module.ScannedAtomNames, Quote, ModuleAtomCodeNames.StringType));
        if (module.OnLoadFunction is { } callback)
            fields.Add("OnLoadFunction=" + Quote(callback));
        if (module.SourceFilePath is not null)
            fields.Add("SourceFilePath=" + Quote(module.SourceFilePath));
        if (module.NativeRecords.Count != 0)
            fields.Add("NativeRecords=" + Array(module.NativeRecords, NativeDefinitionCode, "global::Erlang.NativeRecordDefinition"));
        if (!module.CallBindings.IsEmpty)
            fields.Add(SourceCallBindingCode.Emit(module.CallBindings));
        if (module.DeclaredNifs is { } nifs)
            fields.Add(NifDeclarationCodeNames.Initializer + string.Join(',', nifs.Select(value => "(" + Quote(value.Name) + "," + value.Arity + ")")) + "}");

        return fields.Count == 0 ? string.Empty : "{" + string.Join(',', fields) + "}";
    }

    private static string NativeExpressionCode(NativeRecordExpression expression) => "new global::Erlang.Compiler.NativeRecordExpression(global::Erlang.Compiler.NativeRecordOperation." + expression.Operation + "," + Quote(expression.Module) + "," + (expression.Name is null ? "null" : Quote(expression.Name)) + "," + Quote(expression.Caller) + "," + (expression.External ? "true" : "false") + "," + Optional(expression.Value) + "," + Array(
        expression.Fields,
        field => "new global::Erlang.Compiler.RecordField(" + Quote(field.Name) + "," + ExpressionCode(field.Value) + ")",
        "global::Erlang.Compiler.RecordField"
    ) + ")" + (expression.Declaration is null ? string.Empty : "{Declaration=" + NativeDefinitionCode(expression.Declaration) + "}");

    private static string NativePatternCode(NativeRecordPattern pattern) => "new global::Erlang.Compiler.NativeRecordPattern(" + Quote(pattern.Module) + "," + (pattern.Name is null ? "null" : Quote(pattern.Name)) + "," + Quote(pattern.Caller) + "," + (pattern.External ? "true" : "false") + "," + Array(
        pattern.Fields,
        field => "new global::Erlang.Compiler.NativeRecordPatternField(" + Quote(field.Name) + "," + PatternCode(field.Value) + ")",
        "global::Erlang.Compiler.NativeRecordPatternField"
    ) + ")";
}
