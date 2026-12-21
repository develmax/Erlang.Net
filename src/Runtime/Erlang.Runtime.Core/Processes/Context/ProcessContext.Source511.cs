namespace Erlang;

public sealed partial class ProcessContext
{
    internal SourceEvaluationTurn EnterSourceEvaluation511(bool functionBody)
        => CurrentOwned506 is { CanBorrow507: true } scope
            && scope.BindingKind507 is OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest
                ? new(scope, functionBody) : default;

    internal SourceStatementRoots? EnterSourceStatementRoots511()
        => CurrentOwned506 is { CanBorrow507: true, SourceEvaluationDepth511: 1, SourceFunctionBody511: true } scope
            && scope.BindingKind507 is OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest
                ? new(scope) : null;
}
