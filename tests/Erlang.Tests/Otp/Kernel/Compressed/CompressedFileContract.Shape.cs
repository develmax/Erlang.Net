using static Erlang.Tests.CompressedFileNames;

namespace Erlang.Tests;

internal sealed partial class CompressedFileContract
{
    private const string FunInfo = "fun_info";
    private const string FunMfa = "fun_info_mfa";
    private const string Env = "env";
    private const string Index = "index";
    private const string Choose = "choose_state";
    private const string Decoding = "inflate";
    private const string Encoding = "deflate";
    private const string Flush = "flush";
    private const string Reset = "reset";
    private const string Local = "local";

    private static async ValueTask<Term> Shape(ProcessContext caller, MapTerm data)
    {
        var vm = caller.Runtime;
        var funs = new List<Term>();
        bool reader = data.TryGet(Term.A(BufferKey), out var buffer);
        var used = reader ? await vm.Modules.Call(
            caller,
            PrimBuffer,
            Size,
            buffer!
        ) : Term.A(None);
        string[] keys = reader ? [Choose, Decoding, Reset] : [Encoding, Flush];
        foreach (string key in keys)
        {
            var function = (FunctionTerm)data.Get(Term.A(key));
            var env = (TupleTerm)await vm.Modules.Call(
                caller,
                Runtime,
                FunInfo,
                function,
                Term.A(Env)
            );
            var index = (TupleTerm)await vm.Modules.Call(
                caller,
                Runtime,
                FunInfo,
                function,
                Term.A(Index)
            );
            var mfa = await vm.Modules.Call(
                caller,
                Runtime,
                FunMfa,
                function
            );
            var captures = Cons.From(Cons.Items(env.Items[1]).Select(item => Boolean(item is ReferenceTerm)));
            Term result = Term.A(Local);
            if (key != Choose)
            {
                try
                {
                    result = await function.Invoke(caller, key is Encoding or Decoding ? [new BitString([])] : []);
                }
                catch (ErlangException error)
                {
                    result = Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
                }
            }
            funs.Add(Term.Tuple(
                Term.A(key),
                mfa,
                index.Items[1],
                captures,
                result
            ));
        }

        return Term.Tuple(
            Boolean(data.Get(Term.A(Owner)).Equals(caller.Self)),
            Boolean(data.Get(Term.A(CompressedFileNames.Monitor)) is ReferenceTerm),
            data.Get(Term.A(Position)),
            Cons.From(data.Entries.Select(item => item.Key).Order()),
            used,
            Cons.From(funs)
        );
    }

    private static async ValueTask<Term> Direct(ProcessContext caller, Term cases)
    {
        var output = new List<Term>();
        foreach (TupleTerm row in Cons.Items(cases))
        {
            if (row.Items[0] is not TupleTerm { Items: [Atom { Name: Module or Deflate or Inflate } module, Atom name, var arguments] })
                throw new InvalidDataException(Failure);
            Term result;
            try
            {
                result = await caller.Runtime.Modules.Call(
                    caller,
                    module.Name,
                    name.Name,
                    Cons.Items(arguments).ToArray()
                );
            }
            catch (ErlangException error)
            {
                result = Term.Tuple(Term.A(ExceptionTag), Term.A(error.ExceptionClass), error.Reason);
            }
            output.Add(Term.Tuple(row.Items[0], result));
        }
        Require(output.Count == DirectCases);

        return Cons.From(output);
    }
}
