namespace Erlang.Compiler;

public sealed partial class Parser
{
    internal static bool IsTypeDefinition(string name) => name is ModuleAttributeNames.Type or ModuleAttributeNames.Opaque or ModuleAttributeNames.Nominal;

    private Term ReadTypeDefinition(string name)
    {
        Term variables = ReadTypeFormArguments(() =>
        {
            Token token = Current;
            if (token.PreprocessorLine == 0 && !token.HasExplicitFileLocation)
            {
                int line = Array.BinarySearch(sourceLineStarts, token.Start);
                token = token with { PreprocessorLine = line >= 0 ? line + 1 : ~line };
            }
            Term annotation = SourceAnnotations.Annotation(token, source);

            return Term.Tuple(Term.A("var"), annotation, ReadTypeVariable());
        });
        Expect(NativeRecordTypeTokens.Annotation);
        Term body = ReadType();

        return Term.Tuple(Term.A(name), body, variables);
    }

    private Term ReadTypeForm(string attribute)
    {
        if (attribute is ModuleAttributeNames.ExportType or ModuleAttributeNames.OptionalCallbacks)
        {
            Expect(ErlangSyntaxTokens.OpenParenthesis);
            int offset = Current.Start;
            Term entries = AttributeLiteral.Normalize(Expression(), offset);
            Expect(ErlangSyntaxTokens.CloseParenthesis);

            return Cons.From(SourceCallBindingBuilder.ReadSignatures(entries, offset)
                .Select(entry => Term.Tuple(Term.A(entry.Name), Term.I(entry.Arity))));
        }

        bool parenthesized = Take(ErlangSyntaxTokens.OpenParenthesis);
        string name = Name();
        if (attribute is ModuleAttributeNames.Spec or ModuleAttributeNames.Callback)
        {
            if (Take(ErlangSyntaxTokens.ModuleQualifier))
            {
                if (attribute == ModuleAttributeNames.Callback || parsingModule is not null && name != parsingModule)
                {
                    throw Error(ParserDiagnostics.InvalidTypeFormQualifier);
                }

                name = Name();
            }

            var signatures = new List<Term>();
            do
            {
                Term parameters = ReadTypeFormArguments(ReadType);
                Expect(ErlangSyntaxTokens.FunctionArrow);
                Term result = ReadType();
                if (Take(ErlangKeywords.When))
                {
                    var constraints = new List<Term>();
                    do
                    {
                        constraints.Add(ReadTypeConstraint());
                    }
                    while (Take(ErlangSyntaxTokens.Comma));
                    signatures.Add(Term.Tuple(parameters, result, Cons.From(constraints)));
                }
                else
                {
                    signatures.Add(Term.Tuple(parameters, result));
                }
            }
            while (Take(ErlangSyntaxTokens.Semicolon));

            if (parenthesized)
            {
                Expect(ErlangSyntaxTokens.CloseParenthesis);
            }

            return Term.Tuple(Term.A(name), Cons.From(signatures));
        }

        Term definition = ReadTypeDefinition(name);
        if (parenthesized)
        {
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        }

        return definition;
    }

    private Term ReadTypeConstraint()
    {
        Term variable = ReadTypeVariable();
        Expect(NativeRecordTypeTokens.Annotation);

        return Term.Tuple(variable, ReadType());
    }

    private Term ReadTypeVariable()
    {
        if (Current.Kind != LexerTokenKinds.Variable)
        {
            throw Error(ParserDiagnostics.ExpectedToken(LexerTokenKinds.Variable, Current.Text));
        }

        return Term.A(tokens[position++].Text);
    }

    private Term ReadTypeFormArguments(Func<Term> read)
    {
        var arguments = new List<Term>();
        Expect(ErlangSyntaxTokens.OpenParenthesis);
        if (!Take(ErlangSyntaxTokens.CloseParenthesis))
        {
            do
            {
                arguments.Add(read());
            }
            while (Take(ErlangSyntaxTokens.Comma));
            Expect(ErlangSyntaxTokens.CloseParenthesis);
        }

        return Cons.From(arguments);
    }

    private Term ReadType()
    {
        var parser = new NativeRecordTypeParser(
            tokens,
            source,
            position,
            allowLocalTypes: true
        );
        Term type = parser.Parse();
        position = parser.Position;

        return type;
    }
}
