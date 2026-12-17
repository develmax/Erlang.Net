using System.Globalization;
using System.Numerics;
using System.Text;

namespace Erlang.Compiler;

public abstract record Expr
{
    public sealed record RecordConstruction(RecordDefinition Definition, IReadOnlyList<RecordField> Fields, Expr? Wildcard) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record RecordTest(Expr Value, string Name, int Arity) : Expr;
    public sealed record RecordAccess(
        Expr Value,
        string Name,
        int Arity,
        int Index
    ) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record RecordUpdate(
        Expr Value,
        string Name,
        int Arity,
        IReadOnlyList<RecordUpdateField> Fields
    ) : Expr
    {
        internal int FailureSourceLine { get; init; }
        internal string? FailureSourceFile { get; init; }
    }
    public sealed record Literal(Term Value) : Expr
    {
        internal bool IsCharacterLiteral { get; init; }
        internal bool IsEmptyStringLiteral { get; init; }
    }
    public sealed record Variable(string Name) : Expr;
    public sealed record Tuple(IReadOnlyList<Expr> Items) : Expr;
    public sealed record List(IReadOnlyList<Expr> Items, Expr? Tail = null) : Expr;
    public sealed record ListComprehension(IReadOnlyList<Expr> Items, IReadOnlyList<ComprehensionQualifier> Qualifiers) : Expr
    {
        public ComprehensionSource? Source { get; init; }
        internal int PreprocessorLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record BinaryComprehension(Expr Body, IReadOnlyList<ComprehensionQualifier> Qualifiers) : Expr;
    public sealed record MapComprehension(IReadOnlyList<MapField> Fields, IReadOnlyList<ComprehensionQualifier> Qualifiers) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Map(Expr? Base, IReadOnlyList<MapField> Fields) : Expr
    {
        internal int FailureSourceLine { get; init; }
        internal string? FailureSourceFile { get; init; }
    }
    public sealed record Bits(IReadOnlyList<BitSegment> Segments) : Expr
    {
        public int SourceLine { get; init; }
        internal int PreprocessorLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Call(string? Module, string Function, IReadOnlyList<Expr> Arguments) : Expr
    {
        public int SourceLine { get; init; }
        internal bool HasExplicitEmptySourceLocation { get; init; }
        internal string? PreprocessorFile { get; init; }
        internal bool DynamicRemote { get; init; }
        internal bool IsCoreMapDefault { get; init; }
        internal bool IsListGeneratorSourceFailure { get; init; }
        public bool CanDiscardBifContinuation { get; internal set; }

        public Call(
            string? module,
            string function,
            IReadOnlyList<Expr> arguments,
            bool canDiscardBifContinuation
        )
            : this(module, function, arguments)
        {
            CanDiscardBifContinuation = canDiscardBifContinuation;
        }
    }
    public sealed record Apply(Expr Function, IReadOnlyList<Expr> Arguments) : Expr
    {
        public int SourceLine { get; init; }
        public bool CanDiscardContinuation { get; internal set; }

        public Apply(Expr function, IReadOnlyList<Expr> arguments, bool canDiscardContinuation) : this(function, arguments)
        {
            CanDiscardContinuation = canDiscardContinuation;
        }
    }
    public sealed record Unary(string Operator, Expr Operand) : Expr
    {
        public int SourceLine { get; init; }
    }
    public sealed record Binary(string Operator, Expr Left, Expr Right) : Expr
    {
        public int SourceLine { get; init; }
        internal int PreprocessorLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Match(Pattern Pattern, Expr Value) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record MaybeMatch(Pattern Pattern, Expr Value) : Expr;
    public sealed record Maybe(IReadOnlyList<Expr> Items, IReadOnlyList<Clause> Clauses) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Sequence(IReadOnlyList<Expr> Items) : Expr;
    public sealed record Block(Expr Body) : Expr;
    public sealed record Catch(Expr Operand) : Expr;
    public sealed record Try(
        Expr Body,
        IReadOnlyList<Clause> Clauses,
        IReadOnlyList<Clause> Catches,
        Expr? After
    ) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Case(Expr Value, IReadOnlyList<Clause> Clauses) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record If(IReadOnlyList<Clause> Clauses) : Expr
    {
        internal int SourceLine { get; init; }
        internal string? PreprocessorFile { get; init; }
    }
    public sealed record Receive(IReadOnlyList<Clause> Clauses, Expr? Timeout, Expr? After) : Expr;
    public sealed record Fun(IReadOnlyList<Clause> Clauses) : Expr
    {
        public int? CoreOrdinal { get; internal set; }
        public string? SelfName { get; init; }
        internal int DeclarationLine { get; init; }
        internal string? DeclarationFile { get; init; }

        public Fun(IReadOnlyList<Clause> clauses, int coreOrdinal) : this(clauses)
        {
            CoreOrdinal = coreOrdinal;
        }
    }
    public sealed record FunctionReference(string Name, int Arity) : Expr;
    public sealed record GuardAlternatives(IReadOnlyList<Expr> Items) : Expr;
}
