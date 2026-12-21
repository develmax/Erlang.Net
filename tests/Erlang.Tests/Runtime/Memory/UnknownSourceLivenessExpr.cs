namespace Erlang.Tests;

// Future AST witness: suffix analysis must fall back without pruning bindings.
internal sealed record UnknownSourceLivenessExpr : Erlang.Compiler.Expr;
