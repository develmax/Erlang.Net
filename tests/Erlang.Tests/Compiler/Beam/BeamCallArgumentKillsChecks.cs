using System.Collections;
using System.Numerics;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;
using static Erlang.Tests.BeamOpcodeEdgeBytes;

namespace Erlang.Tests;

internal static class BeamCallArgumentKillsChecks
{
    internal const string TestName = "compiler/beam/keeps-independent-x0-copy-after-dead-stack-slots";
    private const string Fixture = "beam_call_argument_kills_probe.erl";
    private const string WrongIndependentOrder = "An independent X0 copy was placed before a dead stack slot was cleared.";
    private const string WrongDependentOrder = "Clearing a stack slot moved before its last read.";

    private const string Source = """
        -module(beam_call_argument_kills_probe).
        -export([independent/1, dependent/1]).
        independent(Options) ->
            case lists:member(netload, Options) of
                true -> netload;
                false ->
                    case lists:member(load, Options) of
                        true -> load;
                        _ -> noload
                    end
            end.

        dependent(Options) ->
            case lists:member(netload, Options) of
                true -> netload;
                false ->
                    case lists:member(Options, [[portable], [debug]]) of
                        true -> selected;
                        _ -> noload
                    end
            end.
        """;

    private const string WrongResult = "Closed results and branch-specific lifetimes must govern projections, tail calls, and checked receives.";

    private static void VerifyResultLifetimes()
    {
        const string source = """
            -module(local_result).
            -export([lookup/0, extract/1, check/1, reduce/2, wait/2, request/1, from_list/1, paths/0, gather/2, inspect/3]).
            lookup() ->
                {yes,X}=probe:lookup(),
                case probe:get(key) of "" -> X; D -> X++"/"++D end.
            extract(Q) ->
                case probe:query(Q) of
                    {yes,{entry,_,Value,_}} -> {found,Value};
                    _ -> {missing,Q}
                end.
            paths() ->
                Extra=case probe:get(key) of {yes,[[H]]} -> [H]; _ -> [] end,
                case probe:read(["p"]++Extra++[probe:base()],"data") of
                    {yes,V,_} -> V; Err -> Err
                end.
            request(Arg) ->
                case probe:input() of {fail,E} -> exit({fail,E}); X -> further(X,Arg) end.
            further(X,A) -> {X,A}.
            check(X) when is_atom(X) ->
                case catch probe:run({key,X},message,{value,node()},limit) of
                    {done,yes} -> up;
                    _ -> probe:clear(X), down
                end.
            reduce([],_) -> [];
            reduce([X|Xs],S) ->
                case lists:member(X,S) of
                    true -> [X|reduce(Xs,S)];
                    false -> case check(X) of up -> [X]; down -> reduce(Xs,S) end
                end.
            wait(A,Seen) ->
                receive
                    {update,X} ->
                        case lists:member(X,Seen) of true -> wait(A,Seen); false -> wait([X|A],Seen) end
                after 15 -> done=probe:finish(no), A
                end.
            from_list(A) -> prefix(atom_to_list(A)).
            prefix([58|_]) -> [];
            prefix([]) -> [];
            prefix([H|T]) -> [H|prefix(T)].
            gather([],_) -> [];
            gather([H|T],Arg) ->
                case one(H,Arg) of missing -> gather(T,Arg); V -> [V|gather(T,Arg)] end.
            one(H,A) -> case probe:one(H,A) of yes -> [H]; _ -> missing end.
            inspect([],_,_) -> [];
            inspect([{K,_}|Rest],S,A) ->
                V=list_to_atom(K++"/"++probe:more(S)),
                probe:log(A,first,[V]),
                R=check(V),
                probe:log(A,last,[R]),
                case R of up -> [V|inspect(Rest,S,A)]; down -> inspect(Rest,S,A) end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "local_result.erl"));
        if (!Body("lookup").Any(item => Opcode(item) == Swap)
            || Body("extract").Any(item => Opcode(item) == GetTupleElement && (string)Property(Items(item, "Operands").Last(), "Kind") == "y")
            || Body("paths").Count(item => Opcode(item) == Return) != 2
            || Body("request").Any(item => Opcode(item) == PutTuple)
            || !Body("check").Any(item => Opcode(item) == AllocateHeap)
            || !Body("wait").Any(item => Opcode(item) == TrimFrame)
            || Body("reduce").Any(item => Opcode(item) == CaseEnd)
            || Body("inspect").Any(item => Opcode(item) == CaseEnd)
            || !Body("gather").Any(item => Opcode(item) == TrimFrame)
            || !Body("prefix").Any(item => Opcode(item) == GetList && Value(Items(item, "Operands").Last()) == 0))
        {
            throw new InvalidOperationException(WrongResult);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("-> up;", "-> other;", StringComparison.Ordinal), "local_result.erl"));
        if (!Body("reduce").Any(item => Opcode(item) == CaseEnd) || !Body("inspect").Any(item => Opcode(item) == CaseEnd))
        {
            throw new InvalidOperationException(WrongResult);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongBranch = "Branch live ranges must retain only the values needed by calls and exception paths.";

    private static void VerifyBranchLifetimes()
    {
        const string source = """
            -module(branch_lifetimes).
            -export([choice/1,build/1,read/2,run/3,probe/2,choose/1]).
            choice({b,yes}) -> [a,b];
            choice({b,_}) -> [a];
            choice({a,_}) -> [b].
            choose(X) ->
                case lists:member(X,choice(probe:data())) of
                    true -> case key(X) of none -> true; K ->
                        case probe:get(test,K) of {yes,on} -> true; _ -> false end end;
                    false -> false
                end.
            key(a) -> x; key(_) -> none.
            build([]) ->
                H=case probe:data() of {b,_} -> {q,a}; _ -> {q,b} end,
                A=item(a,choose(a)),
                B=item(b,choose(b)),
                C=item(c,choose(c)),
                {ok,{H,A++B++C}}.
            item(_,false) -> [];
            item(a,true) -> [a];
            item(b,true) -> [b];
            item(c,true) -> V=probe:data(), K=case V of {b,_} -> k; _ -> t end, [{[V],[K]}].
            read(M,K) ->
                case probe:get(cfg,K) of
                    {yes,V} -> case erlang:apply(M,valid,[K,V]) of
                        true -> V;
                        false -> S="bad", probe:warn(S,[M,K,V]), erlang:apply(M,fallback,[K])
                    end;
                    absent -> erlang:apply(M,fallback,[K])
                end.
            run(S,R,T) ->
                try probe:request(key(S),R,T)
                catch exit:{lost,C} ->
                    case probe:find(tag,1,probe:all()) of
                        {ok,_Info} -> case choose(S) of
                            true -> erlang:exit({lost,C});
                            false -> A="lost", probe:warn(A,[S,self()]), erlang:apply(S,dummy,[R])
                        end;
                        false -> B="missing", probe:warn(B,[S,self()]), erlang:apply(S,dummy,[R])
                    end
                end.
            probe(N,O) ->
                D=probe:home(app),
                P=probe:join([D,sub,N]),
                case probe:exists(P) of
                    true -> probe:use({tag,"a"++P++"b"},O);
                    false -> A=case probe:data() of {b,_} -> b; _ -> probe:get(key) end,
                        Q=probe:join([D,sub,A,N]),
                        probe:use({tag,"a"++Q++"b"},O)
                end.
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "branch_lifetimes.erl"));
        if (Body("choice").Any(item => Opcode(item) == Allocate)
            || Body("choose").Any(item => Opcode(item) == CaseEnd)
            || Body("build").Count(item => Opcode(item) == TrimFrame) != 2
            || !Body("item").Any(item => Opcode(item) == SelectValue)
            || Body("read").Count(item => Opcode(item) == CaseEnd) != 2
            || Body("read").Count(item => Opcode(item) == TailDynamicApply) != 2
            || Body("run").Count(item => Opcode(item) == TrimFrame) != 2
            || Body("probe").Count(item => Opcode(item) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongBranch);
        }

        var dynamicCalls = source.Replace("erlang:apply(M,valid,[K,V])", "M:valid(K,V)", StringComparison.Ordinal)
            .Replace("erlang:apply(M,fallback,[K])", "M:fallback(K)", StringComparison.Ordinal)
            .Replace("erlang:apply(S,dummy,[R])", "S:dummy(R)", StringComparison.Ordinal);
        code = Code(CodeGeneration.CompileBeamModule(dynamicCalls, "branch_lifetimes.erl"));
        if (Body("read").Count(item => Opcode(item) == TrimFrame) != 1
            || Body("run").Count(item => Opcode(item) == TrimFrame) != 2)
        {
            throw new InvalidOperationException(WrongBranch);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("choose(b)", "probe:unknown(b)", StringComparison.Ordinal), "branch_lifetimes.erl"));
        if (Body("item").Count(item => Opcode(item) == ExactEqualTest) < 2 && Body("item").Count(item => Opcode(item) == SelectValue) < 2)
        {
            throw new InvalidOperationException(WrongBranch);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongMessageLifetime = "Constructed sends and selective replies must preserve live references and drop consumed slots.";

    private static void VerifyMessageLifetimes()
    {
        const string source = """
            -module(message_lifetimes).
            -export([post/2,close/1,accept/3,connect/3,locate/2,open/1,init/1,consume/2,restore/0,step/2]).
            -record(holder,{items=[]}).
            -record(link,{owner,peer}).
            post(A,B) -> S=self(), probe:post({post,S,A,B}).
            close(P) -> P ! done, watch(P), receive {notify,_,worker,P,_} -> yes end.
            watch(P) -> erlang:monitor(process,P).
            save(K,V) -> put({cache,K},V).
            clear(K) -> erase({cache,K}).
            restore() -> clear(idx).
            fail(X) -> exit({bad,X}).
            accept(P,R,O) ->
                P ! {enter,self()}, save(idx,{result,R}), watch(O), watch(P), ready.
            connect([],_,_) -> fail(no);
            connect([{_,P}],R,O) ->
                P ! {join,self()}, save(idx,{result,R}), watch(O), {pending,watch(P)}.
            locate({N,A},B) -> probe:find(N,mod,fun_name,[{kind,type,A,B}]);
            locate(A,B) -> locate({node(),A},B).
            open(F) ->
                R=make_ref(),
                {yes,P}=T=probe:start({new,F,R,self()}),
                M=watch(P),
                receive
                    {done,R} -> T;
                    {notify,M,worker,_,E} -> {no,E}
                end.
            init({store,P,K,V}) ->
                watch(P), {key,X}=lists:keyfind(key,1,V),
                true=probe:install({a,b,X,K}), {yes,#holder{}};
            init({call,F,R,P}) -> {yes,#link{owner=P,peer=F(R,P)}}.
            consume({notify,_,worker,_,_}=T,_) -> fail(T);
            consume({add,P},As) -> As++[P];
            consume({take,P},[]=As) -> P ! {no,self()}, As;
            consume({take,P},[A|Rest]) -> P ! {yes,A}, Rest.
            step({notify,_,worker,_,_}=T,S) -> element(2,S) ! {broken,self(),T}, fail(T);
            step({ready,Q},#link{owner=P,peer={wait,M}}) ->
                watch(Q), erlang:demonitor(M,[flush]), Q ! {join,self()},
                P ! {result,_}=clear(idx), #link{owner=P,peer=Q};
            step({join,Q},#link{owner=P,peer=idle}) ->
                watch(Q), P ! {result,_}=clear(idx), #link{owner=P,peer=Q};
            step({data,B},#link{owner=P}=S) -> P ! {reply,self(),B}, S;
            step({finish,Q}=T,#link{owner=P,peer=Q}) when is_pid(Q) ->
                P ! {closed,self()}, fail(T);
            step(done=T,#link{peer=Q}) when is_pid(Q) -> Q ! {finish,self()}, fail(T);
            step(done=T,#link{}) -> fail(T).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "message_lifetimes.erl"));
        if (Body("post").Any(item => Opcode(item) == Allocate)
            || Body("save").Any(item => Opcode(item) == PutTuple)
            || Body("clear").Any(item => Opcode(item) == PutTuple)
            || Body("close").Count(item => Opcode(item) == GetTupleElement) != 2
            || Body("accept").Count(item => Opcode(item) == TrimFrame) != 3
            || Body("connect").Count(item => Opcode(item) == TrimFrame) != 3
            || Body("locate").Any(item => Opcode(item) == Allocate)
            || !Body("open").Any(item => Opcode(item) == SelectTupleArity)
            || Body("init").Count(item => Opcode(item) == TrimFrame) != 2
            || Body("consume").Count(item => Opcode(item) == AllocateHeap) != 2
            || Body("step").Count(item => Opcode(item) == Swap) != 2
            || Body("step").Count(item => Opcode(item) == TrimFrame) != 1)
        {
            throw new InvalidOperationException(WrongMessageLifetime);
        }

        code = Code(CodeGeneration.CompileBeamModule(
            source.Replace("save(idx,{result,R}), watch(O), watch(P)", "save(other,{result,R}), watch(O), watch(P)", StringComparison.Ordinal),
            "message_lifetimes.erl"
        ));
        if (!Body("save").Any(item => Opcode(item) == PutTuple))
        {
            throw new InvalidOperationException(WrongMessageLifetime);
        }

        object[] Body(string name)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    private const string WrongFold = "A checked record projection or protected list fold has the wrong frame or guard.";

    private static void VerifyCheckedFolds()
    {
        const string source = """
            -module(checked_folds).
            -export([assemble/3,field/1,extract/1,address/1,headers/4]).
            -record(info,{pair}).
            -record(req,{data,kind,handle,headers}).
            field(#req{data=#info{pair={_,X}}}) -> X.
            extract(#req{kind={test,_},handle=H}) ->
                case probe:get(H) of {yes,V} -> V; {no,missing} -> missing; _ -> unknown end;
            extract(_) -> unknown.
            address(#req{kind=K,handle=H}) when K == a; element(1,K) == a ->
                maybe {yes,{V,_}} ?= probe:get(H), probe:format(V) end;
            address(#req{kind=K,handle=H}) when K == b; element(1,K) == b ->
                maybe {yes,{V,_}} ?= probe:other(H), probe:format(V) end.
            assemble(S,R,L) -> probe:base(S,R) ++ probe:more(S,R#req.headers)
                ++ items(S,R,L) ++ probe:last(S,R).
            items(S,R,L) -> lists:flatmap(fun({K,V}) -> items(S,K,V,R) end,L).
            items(a,x,Q,_) -> [{x,Q}];
            items(b,x,Q,_) -> [{"X",Q}];
            items(a,y,Q,R) ->
                A=probe:get(R#req.handle,tag),
                {_,X,_}=probe:lookup(R#req.handle,Q,A),
                [{y,Q},{z,X}];
            items(b,y,Q,R) ->
                A=probe:get(R#req.handle,tag),
                {_,X,_}=probe:lookup(R#req.handle,Q,A),
                [{"Y",Q},{"Z",X}];
            items(a,w,Q,_) -> [{w,integer_to_list(erlang:iolist_size(Q))}];
            items(b,w,Q,_) -> [{"W",integer_to_list(erlang:iolist_size(Q))}];
            items(_,_,_,_) -> [].
            headers(a,[],A,B) -> [{other,B}|A];
            headers(_,[],A,_) -> A;
            headers(S,[{K,[V|_]=Vs}|T],A,B) when is_list(V) ->
                try convert(S,K,join(Vs)) of E -> headers(S,T,[E|A],B)
                catch _:_ -> headers(S,T,A,[{K,Vs}|B]) end;
            headers(S,[{K,V}|T],A,B) when is_list(V) ->
                try convert(S,K,V) of skip -> headers(S,T,A,B); E -> headers(S,T,[E|A],B)
                catch _:_ -> headers(S,T,A,[{K,V}|B]) end.
            convert(a,N,V) ->
                case probe:upper(N) of
                    "SKIP" -> skip;
                    M -> F=probe:map(M,"+","-",[one,two]), {"P"++F,V}
                end;
            convert(b,N,V) ->
                list_to_existing_atom(N),
                M=probe:map(N,"+","-",[one,two]),
                F=probe:lower(M),
                {list_to_atom("p"++F),V}.
            join([]) -> [];
            join([V]) -> V;
            join([V|T]) -> V++" / "++join(T).
            """;
        object code = Code(CodeGeneration.CompileBeamModule(source, "checked_folds.erl"));
        if (!Body("assemble", 3).Any(i => Opcode(i) == Swap)
            || Body("field", 1).Count(i => Opcode(i) == GetTupleElement) != 3
            || Body("extract", 1).Any(i => Opcode(i) == AllocateHeap)
            || Body("address", 1).Count(i => Opcode(i) == ExactNotEqualTest) != 2
            || Body("items", 3).Any(i => Opcode(i) == AllocateHeap)
            || Body("items", 4).Count(i => Opcode(i) == SelectValue) != 3
            || Body("headers", 4).Count(i => Opcode(i) == TryEnter) != 2
            || !Body("convert", 3).Any(i => Opcode(i) == TrimFrame)
            || Body("join", 1).Count(i => Opcode(i) == IsNil) != 1)
        {
            throw new InvalidOperationException(WrongFold);
        }

        code = Code(CodeGeneration.CompileBeamModule(source.Replace("-export([assemble", "-export([join/1,assemble", StringComparison.Ordinal), "checked_folds.erl"));
        if (Body("join", 1).Count(i => Opcode(i) == IsNil) < 2)
        {
            throw new InvalidOperationException(WrongFold);
        }

        object[] Body(string name, int arity)
        {
            var fn = Items(code, "Functions").Single(item => (string)Property(item, "Name") == name && Convert.ToInt32(Property(item, "Arity")) == arity);
            int first = (int)Property(fn, "FirstInstructionIndex");
            int end = (int)Property(fn, "EndInstructionIndex");

            return Items(code, "Instructions").Skip(first).Take(end - first).ToArray();
        }
    }

    internal static Task Run()
    {
        object code = Code(CodeGeneration.CompileBeamModule(Source, Fixture));
        string[] atoms = Items(Property(code, "Structure"), "Atoms").Cast<string>().ToArray();
        object[] instructions = Items(code, "Instructions").Where(instruction => Opcode(instruction) != Line).ToArray();

        var (independentFirst, independentSecond) = ReadSecondCallSetup("independent");
        if (Opcode(independentFirst) != InitYRegisters || Opcode(independentSecond) != Move
            || !CopiesToX0(independentSecond, "atom"))
        {
            throw new InvalidOperationException(WrongIndependentOrder);
        }

        var (dependentFirst, dependentSecond) = ReadSecondCallSetup("dependent");
        if (Opcode(dependentFirst) != Move || Opcode(dependentSecond) != InitYRegisters
            || !CopiesToX0(dependentFirst, "y")
            || !Items(dependentSecond, "Operands").Skip(1).Any(operand =>
                (string)Property(operand, "Kind") == "y"
                && Value(operand) == Value(Items(dependentFirst, "Operands").First())))
        {
            throw new InvalidOperationException(WrongDependentOrder);
        }

        CheckLiteralAfterListRootKill();
        VerifyResultLifetimes();
        VerifyBranchLifetimes();
        VerifyMessageLifetimes();
        VerifyCheckedFolds();

        return Task.CompletedTask;

        (object First, object Second) ReadSecondCallSetup(string name)
        {
            int start = Array.FindIndex(
                instructions,
                instruction => Opcode(instruction) == FunctionInfo
                && atoms[(int)Value(Items(instruction, "Operands").ElementAt(1))] == name
            );
            int first = Array.FindIndex(instructions, start + 1, instruction => Opcode(instruction) == ExternalCall);
            int second = Array.FindIndex(instructions, first + 1, instruction => Opcode(instruction) == ExternalCall);

            return (instructions[second - 2], instructions[second - 1]);
        }
    }

    private static void CheckLiteralAfterListRootKill()
    {
        var compiler = new BeamModuleCompiler("beam_list_argument_root_order");
        _ = Call(compiler, "Intern", "format");
        byte[] prefix =
        [
            .. Start(
                1,
                2,
                1,
                1
            ),
            Allocate, U(2), U(1),
            Move, X(0), Y(0),
            InitYRegisters, ExtendedListOperand, U(1), Y(1),
            TestHeap, U(2), U(0),
            PutList, Y(0), A(0), X(1)
        ];
        byte[] literal = [Move, A(2), X(0)];
        byte[] killsHead = [InitYRegisters, ExtendedListOperand, U(1), Y(0)];
        byte[] killsAnother = [InitYRegisters, ExtendedListOperand, U(1), Y(1)];
        byte[] suffix = [Line, U(0), ExternalCall, U(2), U(0), Return, EndCode];
        byte[] input = [.. prefix, .. literal, .. killsHead, .. suffix];
        byte[] expected = [.. prefix, .. killsHead, .. literal, .. suffix];
        byte[] unrelated = [.. prefix, .. literal, .. killsAnother, .. suffix];
        if (Rewrite(input) is not { } result || !result.SequenceEqual(expected)
            || Rewrite(unrelated) is not null)
        {
            throw new InvalidOperationException(WrongIndependentOrder);
        }

        byte[]? Rewrite(ReadOnlyMemory<byte> body) => (byte[]?)Call(
            compiler,
            "OrderCallArgumentAfterKills",
            body,
            3,
            true
        );
    }

    private static bool CopiesToX0(object instruction, string kind)
    {
        object[] operands = Items(instruction, "Operands").ToArray();

        return operands.Length == 2 && (string)Property(operands[0], "Kind") == kind
            && (string)Property(operands[1], "Kind") == "x" && Value(operands[1]) == BigInteger.Zero;
    }

    private static byte Opcode(object instruction) => (byte)Property(Property(instruction, "Definition"), "Opcode");

    private static IEnumerable<object> Items(object owner, string name) =>
        ((IEnumerable)Property(owner, name)).Cast<object>();

    private static BigInteger Value(object operand) => (BigInteger)Property(operand, "Value");
}
