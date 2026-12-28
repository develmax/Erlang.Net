// Modified: asynchronous CLR adaptation of erl_eval:try_clauses/10.
// Protect only the body, use incoming handler/after scopes and execute after
// outside both success and exception handlers. Stack terms use the existing
// logical subset; this is not a BEAM frame or Core lowering implementation.
namespace Erlang.Compiler;

internal static class TryExpressionExecution
{
    public static async ValueTask<Term> Evaluate(
        Expr.Try expression,
        ProcessContext context,
        Dictionary<string, Term> bindings,
        Func<Expr, Dictionary<string, Term>, ValueTask<Term>> evaluate,
        Func<Expr, Dictionary<string, Term>, ValueTask<Term>> evaluateTail,
        Func<Clause, Term, Dictionary<string, Term>, ValueTask<bool>> match
    )
    {
        var incoming = CompiledBindingScope.Copy(bindings);
        var bodyScope = CompiledBindingScope.Copy(incoming);
        var runtime = context.Runtime;
        bool runAfter = true;
        bool protectBody = expression.Catches.Count != 0 || expression.Clauses.Count != 0;
        if (expression.After is not null)
            context.AdjustCatchLevel(1);
        try
        {
            Term value;
            ErlangException? failure = null;
            if (protectBody)
                context.AdjustCatchLevel(1);
            try
            {
                value = await evaluate(expression.Body, bodyScope);
            }
            catch (ErlangException exception)
            {
                failure = exception;
                value = Term.Tuple(Term.A(exception.ExceptionClass), exception.Reason, exception.StackTraceTerm);
            }
            finally
            {
                if (protectBody)
                    context.AdjustCatchLevel(-1);
            }
            var clauses = failure is null ? expression.Clauses : expression.Catches;
            var parent = failure is null ? bodyScope : incoming;
            if (failure is null && clauses.Count == 0)
            {
                foreach (var binding in bodyScope)
                    bindings[binding.Key] = binding.Value;

                return value;
            }
            foreach (var clause in clauses)
            {
                var scope = CompiledBindingScope.Copy(parent);
                if (!await match(clause, value, scope))
                    continue;
                // Only the body is protected: without an after block the of/catch
                // clause bodies run in the try expression's own tail position.
                var result = await (expression.After is null ? evaluateTail : evaluate)(clause.Body, scope);
                foreach (var binding in scope)
                    bindings[binding.Key] = binding.Value;

                return result;
            }
            if (failure is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();

            throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.TryClause), value));
        }
        catch (ProcessHaltTransfer transfer) when (ReferenceEquals(transfer.Runtime, runtime))
        {
            runAfter = false;
            throw;
        }
        catch (ProcessHibernateTransfer)
        {
            runAfter = false;
            throw;
        }
        finally
        {
            if (expression.After is not null)
                context.AdjustCatchLevel(-1);
            if (runAfter && runtime.Lifecycle is not (RuntimeLifecycleState.Stopping or RuntimeLifecycleState.Stopped) && expression.After is not null)
                await evaluate(expression.After, CompiledBindingScope.Copy(incoming));
        }
    }
}
